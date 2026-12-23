using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediFamily.Infrastructure.Persistence;

public static class ApplicationDbContextSeed
{
    public static async Task SeedSampleDataAsync(ApplicationDbContext context, ILogger logger)
    {
        if (await context.Users.AnyAsync())
        {
            return; // Already seeded
        }

        logger.LogInformation("Seeding initial MediFamily sample data...");

        var caregiverUser = new User
        {
            FullName = "Sarah Jenkins",
            Email = "caregiver@medifamily.app",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
            PhoneNumber = "+1 (555) 234-5678",
            PreferredLanguage = "en",
            CreatedAt = DateTime.UtcNow
        };

        var familyGroup = new FamilyGroup
        {
            Name = "Jenkins Family Care Circle",
            Description = "Care circle for Grandpa George, Emma, and Sarah",
            CreatedAt = DateTime.UtcNow
        };
        familyGroup.GenerateNewInviteCode();

        // 1. Sarah (Caregiver / Admin)
        var memberSarah = new FamilyMember
        {
            FamilyGroup = familyGroup,
            User = caregiverUser,
            DisplayName = "Sarah Jenkins",
            Relationship = "Self",
            Role = FamilyRole.Admin,
            IsEmergencyContact = true,
            CreatedAt = DateTime.UtcNow
        };

        // 2. Grandpa George (Dependent patient, 78 yo)
        var memberGeorge = new FamilyMember
        {
            FamilyGroup = familyGroup,
            DisplayName = "Grandpa George",
            Relationship = "Father",
            DateOfBirth = DateTime.UtcNow.AddYears(-78).AddMonths(-4),
            BloodType = "O+",
            Allergies = "Penicillin, Sulfa drugs",
            MedicalConditions = "Type 2 Diabetes, Hypertension, Mild Osteoarthritis",
            Role = FamilyRole.Member,
            IsEmergencyContact = false,
            CreatedAt = DateTime.UtcNow
        };

        // 3. Emma (Daughter, 10 yo)
        var memberEmma = new FamilyMember
        {
            FamilyGroup = familyGroup,
            DisplayName = "Emma Jenkins",
            Relationship = "Daughter",
            DateOfBirth = DateTime.UtcNow.AddYears(-10).AddMonths(-2),
            BloodType = "A+",
            Allergies = "Peanuts",
            MedicalConditions = "Mild Asthma",
            Role = FamilyRole.Member,
            IsEmergencyContact = false,
            CreatedAt = DateTime.UtcNow
        };

        familyGroup.Members.Add(memberSarah);
        familyGroup.Members.Add(memberGeorge);
        familyGroup.Members.Add(memberEmma);

        // Medications for Grandpa George
        var medMetformin = new Medication
        {
            FamilyMember = memberGeorge,
            Name = "Metformin",
            GenericName = "Glucophage",
            DosageStrength = "500 mg",
            Form = MedicationForm.Pill,
            MealInstruction = MealInstruction.WithMeal,
            SpecialInstructions = "Take with morning and evening meal to reduce stomach upset",
            CurrentStock = 42,
            LowStockThreshold = 10,
            ExpirationDate = DateTime.UtcNow.AddMonths(8),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var schedMetformin = new MedicationSchedule
        {
            Medication = medMetformin,
            Frequency = ScheduleFrequency.Daily,
            ScheduledTimes = "08:00,20:00",
            DoseQuantity = 1,
            StartDate = DateTime.UtcNow.Date.AddDays(-30),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        medMetformin.Schedules.Add(schedMetformin);

        var medLisinopril = new Medication
        {
            FamilyMember = memberGeorge,
            Name = "Lisinopril",
            GenericName = "Zestril",
            DosageStrength = "10 mg",
            Form = MedicationForm.Pill,
            MealInstruction = MealInstruction.BeforeMeal,
            SpecialInstructions = "Take daily before breakfast with a full glass of water",
            CurrentStock = 3, // LOW STOCK TRIGGER
            LowStockThreshold = 7,
            ExpirationDate = DateTime.UtcNow.AddMonths(11),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var schedLisinopril = new MedicationSchedule
        {
            Medication = medLisinopril,
            Frequency = ScheduleFrequency.Daily,
            ScheduledTimes = "09:00",
            DoseQuantity = 1,
            StartDate = DateTime.UtcNow.Date.AddDays(-30),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        medLisinopril.Schedules.Add(schedLisinopril);

        var medAtorvastatin = new Medication
        {
            FamilyMember = memberGeorge,
            Name = "Atorvastatin",
            GenericName = "Lipitor",
            DosageStrength = "20 mg",
            Form = MedicationForm.Pill,
            MealInstruction = MealInstruction.AfterMeal,
            SpecialInstructions = "Take at bedtime",
            CurrentStock = 24,
            LowStockThreshold = 6,
            ExpirationDate = DateTime.UtcNow.AddMonths(14),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var schedAtorvastatin = new MedicationSchedule
        {
            Medication = medAtorvastatin,
            Frequency = ScheduleFrequency.Daily,
            ScheduledTimes = "21:00",
            DoseQuantity = 1,
            StartDate = DateTime.UtcNow.Date.AddDays(-30),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        medAtorvastatin.Schedules.Add(schedAtorvastatin);

        // Medication for Emma
        var medInhaler = new Medication
        {
            FamilyMember = memberEmma,
            Name = "Albuterol Inhaler",
            GenericName = "ProAir HFA",
            DosageStrength = "90 mcg",
            Form = MedicationForm.Inhaler,
            MealInstruction = MealInstruction.None,
            SpecialInstructions = "2 puffs 15 minutes before sports activity or as needed for wheezing",
            CurrentStock = 1,
            LowStockThreshold = 1,
            ExpirationDate = DateTime.UtcNow.AddMonths(6),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        var schedInhaler = new MedicationSchedule
        {
            Medication = medInhaler,
            Frequency = ScheduleFrequency.Daily,
            ScheduledTimes = "08:00",
            DoseQuantity = 1,
            StartDate = DateTime.UtcNow.Date.AddDays(-14),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        medInhaler.Schedules.Add(schedInhaler);

        // Doses for Today
        var today = DateTime.UtcNow.Date;

        // Morning Metformin (Taken)
        var dose1 = new DoseLog
        {
            Medication = medMetformin,
            FamilyMember = memberGeorge,
            ScheduledTime = today.AddHours(8),
            Status = DoseStatus.Taken,
            TakenAt = today.AddHours(8).AddMinutes(12),
            ConfirmedByUserId = caregiverUser.Id,
            CreatedAt = DateTime.UtcNow
        };

        // Morning Lisinopril (Pending)
        var dose2 = new DoseLog
        {
            Medication = medLisinopril,
            FamilyMember = memberGeorge,
            ScheduledTime = today.AddHours(9),
            Status = DoseStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        // Evening Metformin (Pending)
        var dose3 = new DoseLog
        {
            Medication = medMetformin,
            FamilyMember = memberGeorge,
            ScheduledTime = today.AddHours(20),
            Status = DoseStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        // Night Atorvastatin (Pending)
        var dose4 = new DoseLog
        {
            Medication = medAtorvastatin,
            FamilyMember = memberGeorge,
            ScheduledTime = today.AddHours(21),
            Status = DoseStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        // Seed some historical doses for the past 6 days for analytics
        for (var d = 6; d >= 1; d--)
        {
            var pastDate = today.AddDays(-d);
            context.DoseLogs.AddRange(
                new DoseLog
                {
                    Medication = medMetformin,
                    FamilyMember = memberGeorge,
                    ScheduledTime = pastDate.AddHours(8),
                    Status = DoseStatus.Taken,
                    TakenAt = pastDate.AddHours(8).AddMinutes(15),
                    ConfirmedByUserId = caregiverUser.Id,
                    CreatedAt = pastDate
                },
                new DoseLog
                {
                    Medication = medLisinopril,
                    FamilyMember = memberGeorge,
                    ScheduledTime = pastDate.AddHours(9),
                    Status = d == 2 ? DoseStatus.Missed : DoseStatus.Taken,
                    TakenAt = d == 2 ? null : pastDate.AddHours(9).AddMinutes(5),
                    ConfirmedByUserId = d == 2 ? null : caregiverUser.Id,
                    CreatedAt = pastDate
                },
                new DoseLog
                {
                    Medication = medMetformin,
                    FamilyMember = memberGeorge,
                    ScheduledTime = pastDate.AddHours(20),
                    Status = DoseStatus.Taken,
                    TakenAt = pastDate.AddHours(20).AddMinutes(20),
                    ConfirmedByUserId = caregiverUser.Id,
                    CreatedAt = pastDate
                },
                new DoseLog
                {
                    Medication = medAtorvastatin,
                    FamilyMember = memberGeorge,
                    ScheduledTime = pastDate.AddHours(21),
                    Status = DoseStatus.Taken,
                    TakenAt = pastDate.AddHours(21).AddMinutes(10),
                    ConfirmedByUserId = caregiverUser.Id,
                    CreatedAt = pastDate
                }
            );
        }

        // Upcoming Medical Appointment
        var appointment = new MedicalAppointment
        {
            FamilyMember = memberGeorge,
            DoctorName = "Dr. Robert Miller",
            Specialty = "Cardiology",
            ClinicOrHospitalName = "Memorial Health Heart Center",
            LocationAddress = "742 Evergreen Medical Blvd, Suite 300",
            AppointmentDateTime = DateTime.UtcNow.AddDays(3).Date.AddHours(10).AddMinutes(30),
            Notes = "Quarterly blood pressure check & 12-lead ECG review",
            ReminderMinutesBefore = 120,
            CreatedAt = DateTime.UtcNow
        };

        // Health Records
        var record1 = new HealthRecord
        {
            FamilyMember = memberGeorge,
            Title = "Comprehensive Metabolic Panel & HbA1c",
            Type = HealthRecordType.LabResult,
            RecordDate = DateTime.UtcNow.AddDays(-15),
            FileUrl = "/files/records/sample-hba1c-report.pdf",
            StorageFileName = "sample-hba1c-report.pdf",
            ContentType = "application/pdf",
            FileSizeBytes = 245000,
            DoctorOrFacility = "Quest Diagnostics Central Lab",
            Tags = "Diabetes, Blood Sugar, Fasting, Lab",
            Notes = "HbA1c steady at 6.8%. Kidney function tests within normal range.",
            CreatedAt = DateTime.UtcNow.AddDays(-15)
        };

        var record2 = new HealthRecord
        {
            FamilyMember = memberGeorge,
            Title = "Prescription Refill - Metformin & Lisinopril",
            Type = HealthRecordType.Prescription,
            RecordDate = DateTime.UtcNow.AddDays(-30),
            FileUrl = "/files/records/sample-prescription.pdf",
            StorageFileName = "sample-prescription.pdf",
            ContentType = "application/pdf",
            FileSizeBytes = 180000,
            DoctorOrFacility = "Dr. Miller Cardiology Clinic",
            Tags = "Prescription, Refill, 90-day",
            Notes = "Authorized for 3 refills at CVS Pharmacy.",
            CreatedAt = DateTime.UtcNow.AddDays(-30)
        };

        // Notification Log
        var notification1 = new NotificationLog
        {
            User = caregiverUser,
            FamilyMember = memberGeorge,
            Title = "Low Stock Alert: Lisinopril",
            Body = "Grandpa George has only 3 pills of Lisinopril remaining (threshold: 7). Please order a refill.",
            Type = NotificationType.LowStock,
            SentAt = DateTime.UtcNow.AddHours(-1),
            IsRead = false
        };

        context.Users.Add(caregiverUser);
        context.FamilyGroups.Add(familyGroup);
        context.Medications.AddRange(medMetformin, medLisinopril, medAtorvastatin, medInhaler);
        context.DoseLogs.AddRange(dose1, dose2, dose3, dose4);
        context.MedicalAppointments.Add(appointment);
        context.HealthRecords.AddRange(record1, record2);
        context.NotificationLogs.Add(notification1);

        await context.SaveChangesAsync();
        logger.LogInformation("MediFamily sample data seeded successfully.");
    }
}
