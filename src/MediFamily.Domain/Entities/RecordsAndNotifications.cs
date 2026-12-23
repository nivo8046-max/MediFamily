using MediFamily.Domain.Common;
using MediFamily.Domain.Enums;

namespace MediFamily.Domain.Entities;

public class MedicalAppointment : BaseAuditableEntity, IAggregateRoot
{
    public Guid FamilyMemberId { get; set; }
    public FamilyMember FamilyMember { get; set; } = null!;

    public string DoctorName { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public string ClinicOrHospitalName { get; set; } = string.Empty;
    public string? LocationAddress { get; set; }
    public DateTime AppointmentDateTime { get; set; }
    public string? Notes { get; set; }
    public int ReminderMinutesBefore { get; set; } = 120; // 2 hours before by default
    public bool IsCompleted { get; set; } = false;
    public bool ReminderSent { get; set; } = false;
}

public class HealthRecord : BaseAuditableEntity, IAggregateRoot
{
    public Guid FamilyMemberId { get; set; }
    public FamilyMember FamilyMember { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public HealthRecordType Type { get; set; } = HealthRecordType.MedicalReport;
    public DateTime RecordDate { get; set; } = DateTime.UtcNow;
    public string FileUrl { get; set; } = string.Empty;
    public string StorageFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
    public long FileSizeBytes { get; set; }
    public string? DoctorOrFacility { get; set; }
    public string? Tags { get; set; } // Comma-separated tags
    public string? Notes { get; set; }
}

public class NotificationLog : BaseAuditableEntity, IAggregateRoot
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? FamilyMemberId { get; set; }
    public FamilyMember? FamilyMember { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public NotificationType Type { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; } = false;
    public string? MetadataJson { get; set; }
}
