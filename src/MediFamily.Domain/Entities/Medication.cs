using MediFamily.Domain.Common;
using MediFamily.Domain.Enums;
using MediFamily.Domain.Exceptions;

namespace MediFamily.Domain.Entities;

public class Medication : BaseAuditableEntity, IAggregateRoot
{
    public Guid FamilyMemberId { get; set; }
    public FamilyMember FamilyMember { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? GenericName { get; set; }
    public string DosageStrength { get; set; } = string.Empty; // e.g. "500mg", "10ml"
    public MedicationForm Form { get; set; } = MedicationForm.Pill;
    public MealInstruction MealInstruction { get; set; } = MealInstruction.None;
    public string? SpecialInstructions { get; set; }
    
    public int CurrentStock { get; set; }
    public int LowStockThreshold { get; set; } = 5;
    public DateTime? ExpirationDate { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<MedicationSchedule> Schedules { get; set; } = new List<MedicationSchedule>();
    public ICollection<DoseLog> DoseLogs { get; set; } = new List<DoseLog>();

    public bool IsLowStock => CurrentStock <= LowStockThreshold;

    public void DeductStock(int quantity = 1)
    {
        if (CurrentStock < quantity)
        {
            throw new InsufficientStockException(Id, CurrentStock);
        }

        CurrentStock -= quantity;
    }

    public void ReplenishStock(int quantity)
    {
        if (quantity > 0)
        {
            CurrentStock += quantity;
        }
    }
}

public class MedicationSchedule : BaseAuditableEntity
{
    public Guid MedicationId { get; set; }
    public Medication Medication { get; set; } = null!;

    public ScheduleFrequency Frequency { get; set; } = ScheduleFrequency.Daily;
    public string? SpecificDaysOfWeek { get; set; } // e.g. "Monday,Wednesday,Friday"
    public string ScheduledTimes { get; set; } = "08:00"; // Comma-separated times "08:00,14:00,20:00"
    public int DoseQuantity { get; set; } = 1;
    public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;
    public DateTime? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class DoseLog : BaseAuditableEntity, IAggregateRoot
{
    public Guid MedicationId { get; set; }
    public Medication Medication { get; set; } = null!;

    public Guid FamilyMemberId { get; set; }
    public FamilyMember FamilyMember { get; set; } = null!;

    public DateTime ScheduledTime { get; set; }
    public DoseStatus Status { get; set; } = DoseStatus.Pending;
    public DateTime? TakenAt { get; set; }
    public Guid? ConfirmedByUserId { get; set; }
    public string? Notes { get; set; }
    public bool EscalationNotified { get; set; } = false;

    public void MarkAsTaken(Guid confirmedByUserId, DateTime takenAt)
    {
        Status = DoseStatus.Taken;
        ConfirmedByUserId = confirmedByUserId;
        TakenAt = takenAt;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkAsMissed()
    {
        Status = DoseStatus.Missed;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkAsSkipped(string? reason = null)
    {
        Status = DoseStatus.Skipped;
        Notes = reason ?? Notes;
        UpdatedAt = DateTime.UtcNow;
    }
}
