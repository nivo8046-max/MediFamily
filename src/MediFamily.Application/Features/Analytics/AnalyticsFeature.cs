using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Analytics;

// DTOs
public record DailyAdherenceDto(
    string Date, // YYYY-MM-DD
    string DayOfWeek, // Mon, Tue, etc.
    int TotalScheduled,
    int Taken,
    int Missed,
    int Skipped,
    double AdherencePercentage
);

public record MedicationAdherenceBreakdownDto(
    Guid MedicationId,
    string MedicationName,
    string DosageStrength,
    int TotalScheduled,
    int Taken,
    int Missed,
    int Skipped,
    double AdherencePercentage
);

public record AdherenceAnalyticsReportDto(
    Guid MemberId,
    string MemberDisplayName,
    string Range,
    DateTime StartDate,
    DateTime EndDate,
    int TotalDoses,
    int TakenCount,
    int MissedCount,
    int SkippedCount,
    int PendingCount,
    double OverallAdherencePercentage,
    int CurrentStreakDays,
    string HealthStatusMessage,
    List<DailyAdherenceDto> DailyBreakdown,
    List<MedicationAdherenceBreakdownDto> MedicationBreakdown
);

// QUERY: Get Adherence Analytics
public record GetAdherenceAnalyticsQuery(
    Guid MemberId,
    string Range = "7d" // "7d" or "30d"
) : IRequest<ApiResponse<AdherenceAnalyticsReportDto>>;

public class GetAdherenceAnalyticsQueryHandler : IRequestHandler<GetAdherenceAnalyticsQuery, ApiResponse<AdherenceAnalyticsReportDto>>
{
    private readonly IApplicationDbContext _context;

    public GetAdherenceAnalyticsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<AdherenceAnalyticsReportDto>> Handle(GetAdherenceAnalyticsQuery request, CancellationToken cancellationToken)
    {
        var member = await _context.FamilyMembers.FindAsync(new object[] { request.MemberId }, cancellationToken);
        if (member == null || member.IsDeleted)
            throw new NotFoundException(nameof(FamilyMember), request.MemberId);

        var days = request.Range.ToLowerInvariant() == "30d" ? 30 : 7;
        var now = DateTime.UtcNow;
        var startDate = now.Date.AddDays(-(days - 1));
        var endDate = now.Date.AddDays(1).AddTicks(-1);

        var doses = await _context.DoseLogs
            .Include(d => d.Medication)
            .Where(d => d.FamilyMemberId == request.MemberId &&
                        !d.IsDeleted &&
                        d.ScheduledTime >= startDate &&
                        d.ScheduledTime <= endDate)
            .OrderBy(d => d.ScheduledTime)
            .ToListAsync(cancellationToken);

        var totalDoses = doses.Count;
        var takenCount = doses.Count(d => d.Status == DoseStatus.Taken);
        var missedCount = doses.Count(d => d.Status == DoseStatus.Missed);
        var skippedCount = doses.Count(d => d.Status == DoseStatus.Skipped);
        var pendingCount = doses.Count(d => d.Status == DoseStatus.Pending);

        // Overall adherence calculation (excluding pending future doses)
        var evaluatedDoses = takenCount + missedCount;
        var overallAdherence = evaluatedDoses > 0
            ? Math.Round(((double)takenCount / evaluatedDoses) * 100.0, 1)
            : 100.0;

        // Daily breakdown
        var dailyList = new List<DailyAdherenceDto>();
        var streak = 0;
        var streakBroken = false;

        // Iterate backwards from yesterday/today for streak
        for (var i = 0; i < days; i++)
        {
            var date = startDate.AddDays(i);
            var nextDate = date.AddDays(1);

            var dayDoses = doses.Where(d => d.ScheduledTime >= date && d.ScheduledTime < nextDate).ToList();
            var dayTaken = dayDoses.Count(d => d.Status == DoseStatus.Taken);
            var dayMissed = dayDoses.Count(d => d.Status == DoseStatus.Missed);
            var daySkipped = dayDoses.Count(d => d.Status == DoseStatus.Skipped);
            var dayTotal = dayDoses.Count;

            var dayEvaluated = dayTaken + dayMissed;
            var dayRate = dayEvaluated > 0
                ? Math.Round(((double)dayTaken / dayEvaluated) * 100.0, 1)
                : (dayTotal > 0 ? 0.0 : 100.0);

            dailyList.Add(new DailyAdherenceDto(
                date.ToString("yyyy-MM-dd"),
                date.ToString("ddd"),
                dayTotal,
                dayTaken,
                dayMissed,
                daySkipped,
                dayRate
            ));
        }

        // Calculate streak from most recent days
        for (var i = dailyList.Count - 1; i >= 0; i--)
        {
            var day = dailyList[i];
            if (day.TotalScheduled > 0)
            {
                if (day.Missed == 0 && day.Taken > 0)
                {
                    if (!streakBroken) streak++;
                }
                else if (day.Missed > 0)
                {
                    streakBroken = true;
                }
            }
        }

        // Medication breakdown
        var medicationGroups = doses
            .GroupBy(d => new { d.MedicationId, d.Medication.Name, d.Medication.DosageStrength })
            .Select(g =>
            {
                var medTaken = g.Count(d => d.Status == DoseStatus.Taken);
                var medMissed = g.Count(d => d.Status == DoseStatus.Missed);
                var medSkipped = g.Count(d => d.Status == DoseStatus.Skipped);
                var medTotal = g.Count();
                var medEval = medTaken + medMissed;
                var medRate = medEval > 0 ? Math.Round(((double)medTaken / medEval) * 100.0, 1) : 100.0;

                return new MedicationAdherenceBreakdownDto(
                    g.Key.MedicationId,
                    g.Key.Name,
                    g.Key.DosageStrength,
                    medTotal,
                    medTaken,
                    medMissed,
                    medSkipped,
                    medRate
                );
            })
            .ToList();

        // Message
        string message = overallAdherence switch
        {
            >= 90 => $"Excellent adherence ({overallAdherence}%)! Great job staying on top of scheduled medications.",
            >= 75 => $"Good adherence ({overallAdherence}%). A few doses were missed; keep up the positive routine.",
            _ => $"Adherence alert ({overallAdherence}%). Multiple doses were missed. Caregiver attention recommended."
        };

        var report = new AdherenceAnalyticsReportDto(
            member.Id,
            member.DisplayName,
            request.Range,
            startDate,
            endDate,
            totalDoses,
            takenCount,
            missedCount,
            skippedCount,
            pendingCount,
            overallAdherence,
            streak,
            message,
            dailyList,
            medicationGroups
        );

        return ApiResponse<AdherenceAnalyticsReportDto>.Ok(report);
    }
}
