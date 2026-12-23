using MediFamily.Application.Common.Interfaces;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediFamily.Infrastructure.BackgroundJobs;

/// <summary>
/// Recurring background worker that checks for Pending doses past their grace period (e.g. 30 minutes).
/// Marks them as Missed and dispatches urgent push notifications via FCM to all linked Caregivers in the family group.
/// </summary>
public class DoseEscalationBackgroundWorker : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DoseEscalationBackgroundWorker> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(1);
    private readonly int _gracePeriodMinutes = 30;

    public DoseEscalationBackgroundWorker(
        IServiceProvider serviceProvider,
        ILogger<DoseEscalationBackgroundWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Dose Escalation Background Worker started. Grace period: {GracePeriod} mins.", _gracePeriodMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingDosesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while executing Dose Escalation Background Worker.");
            }

            await Task.Delay(_checkInterval, stoppingToken);
        }
    }

    private async Task ProcessPendingDosesAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var pushService = scope.ServiceProvider.GetRequiredService<IPushNotificationService>();

        var cutoffTime = DateTime.UtcNow.AddMinutes(-_gracePeriodMinutes);

        // Find Pending doses past grace period where escalation hasn't been sent yet
        var overdueDoses = await context.DoseLogs
            .Include(d => d.Medication)
            .Include(d => d.FamilyMember)
                .ThenInclude(m => m.FamilyGroup)
                    .ThenInclude(g => g.Members.Where(gm => gm.Role == FamilyRole.Admin || gm.Role == FamilyRole.Caregiver))
                        .ThenInclude(gm => gm.User)
            .Where(d => d.Status == DoseStatus.Pending &&
                        d.ScheduledTime <= cutoffTime &&
                        !d.EscalationNotified &&
                        !d.IsDeleted)
            .ToListAsync(stoppingToken);

        if (overdueDoses.Count == 0)
        {
            return;
        }

        _logger.LogWarning("Found {Count} overdue doses exceeding grace period. Initiating caregiver escalation...", overdueDoses.Count);

        foreach (var dose in overdueDoses)
        {
            // 1. Mark status as Missed
            dose.MarkAsMissed();
            dose.EscalationNotified = true;

            var patientName = dose.FamilyMember.DisplayName;
            var medName = $"{dose.Medication.Name} ({dose.Medication.DosageStrength})";
            var scheduledTimeStr = dose.ScheduledTime.ToString("hh:mm tt");

            var alertTitle = $"⚠️ Urgent: Missed Dose Escalation - {patientName}";
            var alertBody = $"{patientName} has missed their scheduled dose of {medName} (scheduled at {scheduledTimeStr}). Please check in on them.";

            // 2. Dispatch urgent push notification to all linked Caregivers & Admins
            var caregivers = dose.FamilyMember.FamilyGroup.Members
                .Where(m => m.User != null)
                .Select(m => m.User!)
                .DistinctBy(u => u.Id)
                .ToList();

            foreach (var caregiver in caregivers)
            {
                var notification = new NotificationLog
                {
                    UserId = caregiver.Id,
                    FamilyMemberId = dose.FamilyMemberId,
                    Title = alertTitle,
                    Body = alertBody,
                    Type = NotificationType.CaregiverEscalation,
                    SentAt = DateTime.UtcNow,
                    MetadataJson = $"{{\"doseId\":\"{dose.Id}\",\"medicationId\":\"{dose.MedicationId}\",\"patient\":\"{patientName}\"}}"
                };

                context.NotificationLogs.Add(notification);

                if (!string.IsNullOrEmpty(caregiver.FcmDeviceToken))
                {
                    await pushService.SendPushNotificationAsync(
                        caregiver.FcmDeviceToken,
                        alertTitle,
                        alertBody,
                        new Dictionary<string, string>
                        {
                            { "type", "CaregiverEscalation" },
                            { "doseId", dose.Id.ToString() },
                            { "memberId", dose.FamilyMemberId.ToString() }
                        },
                        stoppingToken);
                }
            }
        }

        await context.SaveChangesAsync(stoppingToken);
        _logger.LogInformation("Successfully escalated {Count} missed doses to caregivers.", overdueDoses.Count);
    }
}

/// <summary>
/// Daily background worker to auto-generate today's doses from active schedules.
/// </summary>
public class DailyDoseGenerationWorker : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DailyDoseGenerationWorker> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromHours(1);

    public DailyDoseGenerationWorker(
        IServiceProvider serviceProvider,
        ILogger<DailyDoseGenerationWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var mediatr = scope.ServiceProvider.GetRequiredService<MediatR.IMediator>();
                var generated = await mediatr.Send(new Application.Features.Doses.GenerateDailyDosesCommand(DateTime.UtcNow), stoppingToken);
                if (generated > 0)
                {
                    _logger.LogInformation("Daily Dose Generation Worker generated {Count} doses for today.", generated);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in Daily Dose Generation Worker.");
            }

            await Task.Delay(_checkInterval, stoppingToken);
        }
    }
}
