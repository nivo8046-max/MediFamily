namespace MediFamily.Domain.Enums;

public enum FamilyRole
{
    Admin = 1,
    Caregiver = 2,
    Member = 3,
    ReadOnly = 4
}

public enum MedicationForm
{
    Pill = 1,
    Capsule = 2,
    Syrup = 3,
    Injection = 4,
    Drops = 5,
    Inhaler = 6,
    Topical = 7,
    Other = 8
}

public enum MealInstruction
{
    None = 0,
    BeforeMeal = 1,
    WithMeal = 2,
    AfterMeal = 3,
    EmptyStomach = 4
}

public enum ScheduleFrequency
{
    Daily = 1,
    SpecificDays = 2,
    IntervalHours = 3,
    AsNeeded = 4
}

public enum DoseStatus
{
    Pending = 1,
    Taken = 2,
    Missed = 3,
    Skipped = 4
}

public enum HealthRecordType
{
    Prescription = 1,
    LabResult = 2,
    Radiology = 3,
    MedicalReport = 4,
    Other = 5
}

public enum NotificationType
{
    DoseReminder = 1,
    CaregiverEscalation = 2,
    LowStock = 3,
    ExpiringMedication = 4,
    UpcomingAppointment = 5
}
