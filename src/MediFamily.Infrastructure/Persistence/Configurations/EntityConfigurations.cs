using MediFamily.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediFamily.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.FullName).IsRequired().HasMaxLength(100);
        builder.Property(u => u.Email).IsRequired().HasMaxLength(150);
        builder.Property(u => u.PasswordHash).IsRequired();
        builder.Property(u => u.PreferredLanguage).HasMaxLength(10).HasDefaultValue("en");
    }
}

public class FamilyGroupConfiguration : IEntityTypeConfiguration<FamilyGroup>
{
    public void Configure(EntityTypeBuilder<FamilyGroup> builder)
    {
        builder.Property(g => g.Name).IsRequired().HasMaxLength(100);
        builder.Property(g => g.InviteCode).IsRequired().HasMaxLength(20);
    }
}

public class FamilyMemberConfiguration : IEntityTypeConfiguration<FamilyMember>
{
    public void Configure(EntityTypeBuilder<FamilyMember> builder)
    {
        builder.Property(m => m.DisplayName).IsRequired().HasMaxLength(100);
        builder.Property(m => m.Relationship).IsRequired().HasMaxLength(50);
        builder.Property(m => m.BloodType).HasMaxLength(10);
    }
}

public class MedicationConfiguration : IEntityTypeConfiguration<Medication>
{
    public void Configure(EntityTypeBuilder<Medication> builder)
    {
        builder.Property(m => m.Name).IsRequired().HasMaxLength(150);
        builder.Property(m => m.DosageStrength).IsRequired().HasMaxLength(50);
    }
}

public class DoseLogConfiguration : IEntityTypeConfiguration<DoseLog>
{
    public void Configure(EntityTypeBuilder<DoseLog> builder)
    {
        builder.Property(d => d.ScheduledTime).IsRequired();
    }
}

public class MedicalAppointmentConfiguration : IEntityTypeConfiguration<MedicalAppointment>
{
    public void Configure(EntityTypeBuilder<MedicalAppointment> builder)
    {
        builder.Property(a => a.DoctorName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Specialty).IsRequired().HasMaxLength(100);
        builder.Property(a => a.ClinicOrHospitalName).IsRequired().HasMaxLength(150);
    }
}

public class HealthRecordConfiguration : IEntityTypeConfiguration<HealthRecord>
{
    public void Configure(EntityTypeBuilder<HealthRecord> builder)
    {
        builder.Property(r => r.Title).IsRequired().HasMaxLength(150);
        builder.Property(r => r.FileUrl).IsRequired();
    }
}
