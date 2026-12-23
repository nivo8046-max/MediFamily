using FluentValidation;
using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Medications;

// DTOs
public record MedicationScheduleDto(
    Guid Id,
    Guid MedicationId,
    ScheduleFrequency Frequency,
    string? SpecificDaysOfWeek,
    string ScheduledTimes,
    int DoseQuantity,
    DateTime StartDate,
    DateTime? EndDate,
    bool IsActive
);

public record MedicationDto(
    Guid Id,
    Guid FamilyMemberId,
    string MemberDisplayName,
    string Name,
    string? GenericName,
    string DosageStrength,
    MedicationForm Form,
    MealInstruction MealInstruction,
    string? SpecialInstructions,
    int CurrentStock,
    int LowStockThreshold,
    bool IsLowStock,
    DateTime? ExpirationDate,
    bool IsActive,
    List<MedicationScheduleDto> Schedules
);

public record LowStockAlertDto(
    Guid MedicationId,
    string MedicationName,
    string DosageStrength,
    Guid FamilyMemberId,
    string MemberDisplayName,
    int CurrentStock,
    int LowStockThreshold
);

// COMMAND: Create Medication
public record CreateMedicationCommand(
    Guid FamilyMemberId,
    string Name,
    string? GenericName,
    string DosageStrength,
    MedicationForm Form,
    MealInstruction MealInstruction,
    string? SpecialInstructions,
    int CurrentStock,
    int LowStockThreshold,
    DateTime? ExpirationDate,
    ScheduleFrequency ScheduleFrequency,
    string? SpecificDaysOfWeek,
    string ScheduledTimes, // e.g. "08:00,20:00"
    int DoseQuantity
) : IRequest<ApiResponse<MedicationDto>>;

public class CreateMedicationCommandValidator : AbstractValidator<CreateMedicationCommand>
{
    public CreateMedicationCommandValidator()
    {
        RuleFor(v => v.FamilyMemberId).NotEmpty();
        RuleFor(v => v.Name).NotEmpty().MaximumLength(150);
        RuleFor(v => v.DosageStrength).NotEmpty().MaximumLength(50);
        RuleFor(v => v.CurrentStock).GreaterThanOrEqualTo(0);
        RuleFor(v => v.LowStockThreshold).GreaterThanOrEqualTo(0);
        RuleFor(v => v.ScheduledTimes).NotEmpty();
    }
}

public class CreateMedicationCommandHandler : IRequestHandler<CreateMedicationCommand, ApiResponse<MedicationDto>>
{
    private readonly IApplicationDbContext _context;

    public CreateMedicationCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<MedicationDto>> Handle(CreateMedicationCommand request, CancellationToken cancellationToken)
    {
        var member = await _context.FamilyMembers.FindAsync(new object[] { request.FamilyMemberId }, cancellationToken);
        if (member == null || member.IsDeleted)
            throw new NotFoundException(nameof(FamilyMember), request.FamilyMemberId);

        var medication = new Medication
        {
            FamilyMemberId = member.Id,
            Name = request.Name.Trim(),
            GenericName = request.GenericName?.Trim(),
            DosageStrength = request.DosageStrength.Trim(),
            Form = request.Form,
            MealInstruction = request.MealInstruction,
            SpecialInstructions = request.SpecialInstructions,
            CurrentStock = request.CurrentStock,
            LowStockThreshold = request.LowStockThreshold,
            ExpirationDate = request.ExpirationDate,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var schedule = new MedicationSchedule
        {
            Medication = medication,
            Frequency = request.ScheduleFrequency,
            SpecificDaysOfWeek = request.SpecificDaysOfWeek,
            ScheduledTimes = request.ScheduledTimes,
            DoseQuantity = request.DoseQuantity > 0 ? request.DoseQuantity : 1,
            StartDate = DateTime.UtcNow.Date,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        medication.Schedules.Add(schedule);

        _context.Medications.Add(medication);
        _context.MedicationSchedules.Add(schedule);

        // Pre-generate today's pending dose logs for this new medication
        var times = request.ScheduledTimes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var today = DateTime.UtcNow.Date;
        foreach (var timeStr in times)
        {
            if (TimeSpan.TryParse(timeStr, out var timeOfDay))
            {
                var doseLog = new DoseLog
                {
                    Medication = medication,
                    FamilyMember = member,
                    ScheduledTime = today.Add(timeOfDay),
                    Status = DoseStatus.Pending,
                    CreatedAt = DateTime.UtcNow
                };
                medication.DoseLogs.Add(doseLog);
                _context.DoseLogs.Add(doseLog);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        var dto = new MedicationDto(
            medication.Id,
            member.Id,
            member.DisplayName,
            medication.Name,
            medication.GenericName,
            medication.DosageStrength,
            medication.Form,
            medication.MealInstruction,
            medication.SpecialInstructions,
            medication.CurrentStock,
            medication.LowStockThreshold,
            medication.IsLowStock,
            medication.ExpirationDate,
            medication.IsActive,
            medication.Schedules.Select(s => new MedicationScheduleDto(
                s.Id,
                s.MedicationId,
                s.Frequency,
                s.SpecificDaysOfWeek,
                s.ScheduledTimes,
                s.DoseQuantity,
                s.StartDate,
                s.EndDate,
                s.IsActive
            )).ToList()
        );

        return ApiResponse<MedicationDto>.Ok(dto, "Medication created and schedule initialized.");
    }
}

// QUERY: Get Medications By Member
public record GetMedicationsByMemberQuery(Guid FamilyMemberId) : IRequest<ApiResponse<List<MedicationDto>>>;

public class GetMedicationsByMemberQueryHandler : IRequestHandler<GetMedicationsByMemberQuery, ApiResponse<List<MedicationDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetMedicationsByMemberQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<MedicationDto>>> Handle(GetMedicationsByMemberQuery request, CancellationToken cancellationToken)
    {
        var meds = await _context.Medications
            .Include(m => m.FamilyMember)
            .Include(m => m.Schedules.Where(s => s.IsActive && !s.IsDeleted))
            .Where(m => m.FamilyMemberId == request.FamilyMemberId && !m.IsDeleted)
            .OrderBy(m => m.Name)
            .ToListAsync(cancellationToken);

        var dtos = meds.Select(m => new MedicationDto(
            m.Id,
            m.FamilyMemberId,
            m.FamilyMember.DisplayName,
            m.Name,
            m.GenericName,
            m.DosageStrength,
            m.Form,
            m.MealInstruction,
            m.SpecialInstructions,
            m.CurrentStock,
            m.LowStockThreshold,
            m.IsLowStock,
            m.ExpirationDate,
            m.IsActive,
            m.Schedules.Select(s => new MedicationScheduleDto(
                s.Id,
                s.MedicationId,
                s.Frequency,
                s.SpecificDaysOfWeek,
                s.ScheduledTimes,
                s.DoseQuantity,
                s.StartDate,
                s.EndDate,
                s.IsActive
            )).ToList()
        )).ToList();

        return ApiResponse<List<MedicationDto>>.Ok(dtos);
    }
}

// COMMAND: Adjust Stock (Refill or Correction)
public record AdjustStockCommand(Guid MedicationId, int AdjustmentQuantity) : IRequest<ApiResponse<MedicationDto>>;

public class AdjustStockCommandHandler : IRequestHandler<AdjustStockCommand, ApiResponse<MedicationDto>>
{
    private readonly IApplicationDbContext _context;

    public AdjustStockCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<MedicationDto>> Handle(AdjustStockCommand request, CancellationToken cancellationToken)
    {
        var med = await _context.Medications
            .Include(m => m.FamilyMember)
            .Include(m => m.Schedules)
            .FirstOrDefaultAsync(m => m.Id == request.MedicationId && !m.IsDeleted, cancellationToken);

        if (med == null)
            throw new NotFoundException(nameof(Medication), request.MedicationId);

        med.CurrentStock = Math.Max(0, med.CurrentStock + request.AdjustmentQuantity);
        med.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        var dto = new MedicationDto(
            med.Id,
            med.FamilyMemberId,
            med.FamilyMember.DisplayName,
            med.Name,
            med.GenericName,
            med.DosageStrength,
            med.Form,
            med.MealInstruction,
            med.SpecialInstructions,
            med.CurrentStock,
            med.LowStockThreshold,
            med.IsLowStock,
            med.ExpirationDate,
            med.IsActive,
            med.Schedules.Select(s => new MedicationScheduleDto(
                s.Id,
                s.MedicationId,
                s.Frequency,
                s.SpecificDaysOfWeek,
                s.ScheduledTimes,
                s.DoseQuantity,
                s.StartDate,
                s.EndDate,
                s.IsActive
            )).ToList()
        );

        return ApiResponse<MedicationDto>.Ok(dto, "Stock updated successfully.");
    }
}

// QUERY: Get Low Stock Alerts
public record GetLowStockAlertsQuery(Guid FamilyGroupId) : IRequest<ApiResponse<List<LowStockAlertDto>>>;

public class GetLowStockAlertsQueryHandler : IRequestHandler<GetLowStockAlertsQuery, ApiResponse<List<LowStockAlertDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetLowStockAlertsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<LowStockAlertDto>>> Handle(GetLowStockAlertsQuery request, CancellationToken cancellationToken)
    {
        var alerts = await _context.Medications
            .Include(m => m.FamilyMember)
            .Where(m => m.FamilyMember.FamilyGroupId == request.FamilyGroupId &&
                        !m.IsDeleted &&
                        m.IsActive &&
                        m.CurrentStock <= m.LowStockThreshold)
            .Select(m => new LowStockAlertDto(
                m.Id,
                m.Name,
                m.DosageStrength,
                m.FamilyMemberId,
                m.FamilyMember.DisplayName,
                m.CurrentStock,
                m.LowStockThreshold
            ))
            .ToListAsync(cancellationToken);

        return ApiResponse<List<LowStockAlertDto>>.Ok(alerts);
    }
}
