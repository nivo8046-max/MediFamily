using MediFamily.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<FamilyGroup> FamilyGroups { get; }
    DbSet<FamilyMember> FamilyMembers { get; }
    DbSet<Medication> Medications { get; }
    DbSet<MedicationSchedule> MedicationSchedules { get; }
    DbSet<DoseLog> DoseLogs { get; }
    DbSet<MedicalAppointment> MedicalAppointments { get; }
    DbSet<HealthRecord> HealthRecords { get; }
    DbSet<NotificationLog> NotificationLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? UserEmail { get; }
    bool IsAuthenticated { get; }
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateTime TodayUtc { get; }
}

public interface IJwtTokenGenerator
{
    string GenerateAccessToken(User user, IEnumerable<string> roles);
    RefreshToken GenerateRefreshToken(Guid userId);
}

public interface ICloudStorageService
{
    Task<(string FileUrl, string StorageKey)> UploadFileAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default);

    Task DeleteFileAsync(string storageKey, CancellationToken cancellationToken = default);
    Task<Stream?> GetFileAsync(string storageKey, CancellationToken cancellationToken = default);
}

public interface IPushNotificationService
{
    Task<bool> SendPushNotificationAsync(
        string deviceToken,
        string title,
        string body,
        IDictionary<string, string>? data = null,
        CancellationToken cancellationToken = default);

    Task<int> SendBatchNotificationAsync(
        IEnumerable<string> deviceTokens,
        string title,
        string body,
        IDictionary<string, string>? data = null,
        CancellationToken cancellationToken = default);
}
