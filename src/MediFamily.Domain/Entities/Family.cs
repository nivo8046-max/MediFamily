using MediFamily.Domain.Common;
using MediFamily.Domain.Enums;

namespace MediFamily.Domain.Entities;

public class FamilyGroup : BaseAuditableEntity, IAggregateRoot
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string InviteCode { get; set; } = string.Empty;
    public DateTime? InviteCodeExpiresAt { get; set; }

    public ICollection<FamilyMember> Members { get; set; } = new List<FamilyMember>();

    public void GenerateNewInviteCode(int validityDays = 7)
    {
        InviteCode = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        InviteCodeExpiresAt = DateTime.UtcNow.AddDays(validityDays);
    }
}

public class FamilyMember : BaseAuditableEntity, IAggregateRoot
{
    public Guid FamilyGroupId { get; set; }
    public FamilyGroup FamilyGroup { get; set; } = null!;

    public Guid? UserId { get; set; }
    public User? User { get; set; }

    public string DisplayName { get; set; } = string.Empty;
    public string Relationship { get; set; } = string.Empty; // e.g. "Father", "Mother", "Self", "Daughter"
    public DateTime? DateOfBirth { get; set; }
    public string? BloodType { get; set; }
    public string? Allergies { get; set; }
    public string? MedicalConditions { get; set; }
    public string? AvatarUrl { get; set; }
    public FamilyRole Role { get; set; } = FamilyRole.Member;
    public bool IsEmergencyContact { get; set; } = false;

    public ICollection<Medication> Medications { get; set; } = new List<Medication>();
    public ICollection<DoseLog> DoseLogs { get; set; } = new List<DoseLog>();
    public ICollection<MedicalAppointment> Appointments { get; set; } = new List<MedicalAppointment>();
    public ICollection<HealthRecord> HealthRecords { get; set; } = new List<HealthRecord>();
}
