using System.Reflection;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Domain.Common;
using MediFamily.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext, IApplicationDbContext
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IDateTimeProvider _dateTimeProvider;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        ICurrentUserService currentUserService,
        IDateTimeProvider dateTimeProvider) : base(options)
    {
        _currentUserService = currentUserService;
        _dateTimeProvider = dateTimeProvider;
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<FamilyGroup> FamilyGroups => Set<FamilyGroup>();
    public DbSet<FamilyMember> FamilyMembers => Set<FamilyMember>();
    public DbSet<Medication> Medications => Set<Medication>();
    public DbSet<MedicationSchedule> MedicationSchedules => Set<MedicationSchedule>();
    public DbSet<DoseLog> DoseLogs => Set<DoseLog>();
    public DbSet<MedicalAppointment> MedicalAppointments => Set<MedicalAppointment>();
    public DbSet<HealthRecord> HealthRecords => Set<HealthRecord>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<BaseAuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = _dateTimeProvider.UtcNow;
                    entry.Entity.CreatedBy ??= _currentUserService.UserEmail ?? "System";
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = _dateTimeProvider.UtcNow;
                    entry.Entity.UpdatedBy = _currentUserService.UserEmail ?? "System";
                    break;
            }
        }

        return await base.SaveChangesAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Global query filter for soft delete
        builder.Entity<FamilyGroup>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<FamilyMember>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Medication>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<MedicationSchedule>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<DoseLog>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<MedicalAppointment>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<HealthRecord>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<NotificationLog>().HasQueryFilter(e => !e.IsDeleted);

        // Indexes for performance
        builder.Entity<User>().HasIndex(u => u.Email).IsUnique();
        builder.Entity<FamilyGroup>().HasIndex(g => g.InviteCode);
        builder.Entity<DoseLog>().HasIndex(d => new { d.FamilyMemberId, d.ScheduledTime, d.Status });
        builder.Entity<Medication>().HasIndex(m => new { m.FamilyMemberId, m.IsActive });
        builder.Entity<NotificationLog>().HasIndex(n => new { n.UserId, n.IsRead });
    }
}
