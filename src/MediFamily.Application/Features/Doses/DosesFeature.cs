using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Doses;

// DTOs
public record DoseLogDto(
    Guid Id,
    Guid MedicationId,
    string MedicationName,
    string DosageStrength,
    MedicationForm MedicationForm,
    MealInstruction MealInstruction,
    string? SpecialInstructions,
    Guid FamilyMemberId,
    string MemberDisplayName,
    DateTime ScheduledTime,
    DoseStatus Status,
    DateTime? TakenAt,
    Guid? ConfirmedByUserId,
    string? ConfirmedByUserName,
    string? Notes,
    int RemainingStock,
    bool IsLowStock
);

// QUERY: Get Today's Doses
public record GetTodayDosesQuery(
    Guid? FamilyMemberId,
    Guid? FamilyGroupId,
    DateTime? TargetDate
) : IRequest<ApiResponse<List<DoseLogDto>>>;

public class GetTodayDosesQueryHandler : IRequestHandler<GetTodayDosesQuery, ApiResponse<List<DoseLogDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetTodayDosesQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<DoseLogDto>>> Handle(GetTodayDosesQuery request, CancellationToken cancellationToken)
    {
        var targetDate = (request.TargetDate ?? DateTime.UtcNow).Date;
        var startOfDay = targetDate;
        var endOfDay = targetDate.AddDays(1).AddTicks(-1);

        var query = _context.DoseLogs
            .Include(d => d.Medication)
            .Include(d => d.FamilyMember)
            .Where(d => !d.IsDeleted && d.ScheduledTime >= startOfDay && d.ScheduledTime <= endOfDay);

        if (request.FamilyMemberId.HasValue)
        {
            query = query.Where(d => d.FamilyMemberId == request.FamilyMemberId.Value);
        }
        else if (request.FamilyGroupId.HasValue)
        {
            query = query.Where(d => d.FamilyMember.FamilyGroupId == request.FamilyGroupId.Value);
        }

        var doses = await query
            .OrderBy(d => d.ScheduledTime)
            .ToListAsync(cancellationToken);

        // Fetch user names who confirmed doses
        var confirmedUserIds = doses.Where(d => d.ConfirmedByUserId.HasValue).Select(d => d.ConfirmedByUserId!.Value).Distinct().ToList();
        var userDict = await _context.Users
            .Where(u => confirmedUserIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var dtos = doses.Select(d => new DoseLogDto(
            d.Id,
            d.MedicationId,
            d.Medication.Name,
            d.Medication.DosageStrength,
            d.Medication.Form,
            d.Medication.MealInstruction,
            d.Medication.SpecialInstructions,
            d.FamilyMemberId,
            d.FamilyMember.DisplayName,
            d.ScheduledTime,
            d.Status,
            d.TakenAt,
            d.ConfirmedByUserId,
            d.ConfirmedByUserId.HasValue && userDict.TryGetValue(d.ConfirmedByUserId.Value, out var userName) ? userName : null,
            d.Notes,
            d.Medication.CurrentStock,
            d.Medication.IsLowStock
        )).ToList();

        return ApiResponse<List<DoseLogDto>>.Ok(dtos);
    }
}

// COMMAND: Confirm Dose (Inventory Deduction & Low Stock Alert)
public record ConfirmDoseCommand(
    Guid DoseId,
    Guid? ConfirmedByUserId,
    DateTime? TakenAt
) : IRequest<ApiResponse<DoseLogDto>>;

public class ConfirmDoseCommandHandler : IRequestHandler<ConfirmDoseCommand, ApiResponse<DoseLogDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IPushNotificationService _pushNotification;

    public ConfirmDoseCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUser,
        IPushNotificationService pushNotification)
    {
        _context = context;
        _currentUser = currentUser;
        _pushNotification = pushNotification;
    }

    public async Task<ApiResponse<DoseLogDto>> Handle(ConfirmDoseCommand request, CancellationToken cancellationToken)
    {
        var dose = await _context.DoseLogs
            .Include(d => d.Medication)
            .Include(d => d.FamilyMember)
                .ThenInclude(m => m.FamilyGroup)
                    .ThenInclude(g => g.Members.Where(gm => gm.Role == FamilyRole.Admin || gm.Role == FamilyRole.Caregiver))
                        .ThenInclude(gm => gm.User)
            .FirstOrDefaultAsync(d => d.Id == request.DoseId && !d.IsDeleted, cancellationToken);

        if (dose == null)
            throw new NotFoundException(nameof(DoseLog), request.DoseId);

        if (dose.Status == DoseStatus.Taken)
        {
            return ApiResponse<DoseLogDto>.Fail("This dose has already been confirmed as taken.");
        }

        var confirmedUserId = request.ConfirmedByUserId ?? _currentUser.UserId ?? Guid.Empty;
        var takenAt = request.TakenAt ?? DateTime.UtcNow;

        // Atomically deduct inventory
        dose.Medication.DeductStock(1);
        dose.MarkAsTaken(confirmedUserId, takenAt);

        // Check if low stock threshold is reached or breached
        if (dose.Medication.IsLowStock)
        {
            // Notify caregivers and admins
            var caregivers = dose.FamilyMember.FamilyGroup.Members
                .Where(m => m.User != null && !string.IsNullOrEmpty(m.User.FcmDeviceToken))
                .Select(m => m.User!)
                .ToList();

            var alertTitle = $"Low Stock Alert: {dose.Medication.Name}";
            var alertBody = $"{dose.Medication.Name} for {dose.FamilyMember.DisplayName} has only {dose.Medication.CurrentStock} units remaining. Please refill soon.";

            foreach (var user in caregivers)
            {
                var notification = new NotificationLog
                {
                    UserId = user.Id,
                    FamilyMemberId = dose.FamilyMemberId,
                    Title = alertTitle,
                    Body = alertBody,
                    Type = NotificationType.LowStock,
                    SentAt = DateTime.UtcNow
                };
                _context.NotificationLogs.Add(notification);

                if (!string.IsNullOrEmpty(user.FcmDeviceToken))
                {
                    await _pushNotification.SendPushNotificationAsync(
                        user.FcmDeviceToken,
                        alertTitle,
                        alertBody,
                        new Dictionary<string, string>
                        {
                            { "type", "LowStock" },
                            { "medicationId", dose.MedicationId.ToString() }
                        },
                        cancellationToken);
                }
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        string? confirmedUserName = null;
        if (confirmedUserId != Guid.Empty)
        {
            var user = await _context.Users.FindAsync(new object[] { confirmedUserId }, cancellationToken);
            confirmedUserName = user?.FullName;
        }

        var dto = new DoseLogDto(
            dose.Id,
            dose.MedicationId,
            dose.Medication.Name,
            dose.Medication.DosageStrength,
            dose.Medication.Form,
            dose.Medication.MealInstruction,
            dose.Medication.SpecialInstructions,
            dose.FamilyMemberId,
            dose.FamilyMember.DisplayName,
            dose.ScheduledTime,
            dose.Status,
            dose.TakenAt,
            dose.ConfirmedByUserId,
            confirmedUserName,
            dose.Notes,
            dose.Medication.CurrentStock,
            dose.Medication.IsLowStock
        );

        return ApiResponse<DoseLogDto>.Ok(dto, "Dose confirmed taken. Stock updated.");
    }
}

// COMMAND: Skip Dose
public record SkipDoseCommand(Guid DoseId, string? Reason) : IRequest<ApiResponse<DoseLogDto>>;

public class SkipDoseCommandHandler : IRequestHandler<SkipDoseCommand, ApiResponse<DoseLogDto>>
{
    private readonly IApplicationDbContext _context;

    public SkipDoseCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<DoseLogDto>> Handle(SkipDoseCommand request, CancellationToken cancellationToken)
    {
        var dose = await _context.DoseLogs
            .Include(d => d.Medication)
            .Include(d => d.FamilyMember)
            .FirstOrDefaultAsync(d => d.Id == request.DoseId && !d.IsDeleted, cancellationToken);

        if (dose == null)
            throw new NotFoundException(nameof(DoseLog), request.DoseId);

        dose.MarkAsSkipped(request.Reason);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new DoseLogDto(
            dose.Id,
            dose.MedicationId,
            dose.Medication.Name,
            dose.Medication.DosageStrength,
            dose.Medication.Form,
            dose.Medication.MealInstruction,
            dose.Medication.SpecialInstructions,
            dose.FamilyMemberId,
            dose.FamilyMember.DisplayName,
            dose.ScheduledTime,
            dose.Status,
            dose.TakenAt,
            dose.ConfirmedByUserId,
            null,
            dose.Notes,
            dose.Medication.CurrentStock,
            dose.Medication.IsLowStock
        );

        return ApiResponse<DoseLogDto>.Ok(dto, "Dose marked as skipped.");
    }
}

// COMMAND: Generate Daily Doses
public record GenerateDailyDosesCommand(DateTime? TargetDate) : IRequest<int>;

public class GenerateDailyDosesCommandHandler : IRequestHandler<GenerateDailyDosesCommand, int>
{
    private readonly IApplicationDbContext _context;

    public GenerateDailyDosesCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<int> Handle(GenerateDailyDosesCommand request, CancellationToken cancellationToken)
    {
        var targetDate = (request.TargetDate ?? DateTime.UtcNow).Date;
        var startOfDay = targetDate;
        var endOfDay = targetDate.AddDays(1).AddTicks(-1);

        var activeSchedules = await _context.MedicationSchedules
            .Include(s => s.Medication)
                .ThenInclude(m => m.FamilyMember)
            .Where(s => s.IsActive && !s.IsDeleted && s.Medication.IsActive && !s.Medication.IsDeleted)
            .Where(s => s.StartDate <= endOfDay && (!s.EndDate.HasValue || s.EndDate.Value >= startOfDay))
            .ToListAsync(cancellationToken);

        var dayOfWeek = targetDate.DayOfWeek.ToString();
        var generatedCount = 0;

        foreach (var schedule in activeSchedules)
        {
            // Check frequency filter
            if (schedule.Frequency == ScheduleFrequency.SpecificDays)
            {
                if (string.IsNullOrEmpty(schedule.SpecificDaysOfWeek) ||
                    !schedule.SpecificDaysOfWeek.Contains(dayOfWeek, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            var times = schedule.ScheduledTimes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var timeStr in times)
            {
                if (TimeSpan.TryParse(timeStr, out var timeOfDay))
                {
                    var scheduledDateTime = targetDate.Add(timeOfDay);

                    // Check if already created
                    var exists = await _context.DoseLogs.AnyAsync(
                        d => d.MedicationId == schedule.MedicationId &&
                             d.FamilyMemberId == schedule.Medication.FamilyMemberId &&
                             d.ScheduledTime == scheduledDateTime &&
                             !d.IsDeleted,
                        cancellationToken);

                    if (!exists)
                    {
                        var doseLog = new DoseLog
                        {
                            MedicationId = schedule.MedicationId,
                            FamilyMemberId = schedule.Medication.FamilyMemberId,
                            ScheduledTime = scheduledDateTime,
                            Status = DoseStatus.Pending,
                            CreatedAt = DateTime.UtcNow
                        };
                        _context.DoseLogs.Add(doseLog);
                        generatedCount++;
                    }
                }
            }
        }

        if (generatedCount > 0)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        return generatedCount;
    }
}
