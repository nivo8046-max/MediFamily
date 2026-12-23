using MediFamily.Domain.Common;

namespace MediFamily.Domain.Entities;

public class User : BaseAuditableEntity, IAggregateRoot
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? FcmDeviceToken { get; set; }
    public string PreferredLanguage { get; set; } = "en"; // "en" or "ar"
    public string? AvatarUrl { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<FamilyMember> FamilyProfiles { get; set; } = new List<FamilyMember>();
    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
}

public class RefreshToken : BaseAuditableEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByToken { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsActive => !IsRevoked && !IsExpired;
}
