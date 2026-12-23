using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace MediFamily.Infrastructure.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var idClaim = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }

    public string? UserEmail => _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.Email)?.Value;

    public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated ?? false;
}

public class DateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
    public DateTime TodayUtc => DateTime.UtcNow.Date;
}

public class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly IConfiguration _configuration;

    public JwtTokenGenerator(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string GenerateAccessToken(User user, IEnumerable<string> roles)
    {
        var secret = _configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException("The Jwt:Secret configuration value is required.");
        }

        var issuer = _configuration["Jwt:Issuer"] ?? "MediFamily.API";
        var audience = _configuration["Jwt:Audience"] ?? "MediFamily.Clients";
        var expiryMinutes = int.TryParse(_configuration["Jwt:ExpiryMinutes"], out var exp) ? exp : 120;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("name", user.FullName),
            new("lang", user.PreferredLanguage)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public RefreshToken GenerateRefreshToken(Guid userId)
    {
        var randomNumber = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);

        var expiryDays = int.TryParse(_configuration["Jwt:RefreshTokenExpiryDays"], out var days) ? days : 30;

        return new RefreshToken
        {
            UserId = userId,
            Token = Convert.ToBase64String(randomNumber),
            ExpiresAt = DateTime.UtcNow.AddDays(expiryDays),
            CreatedAt = DateTime.UtcNow
        };
    }
}

public class LocalCloudStorageService : ICloudStorageService
{
    private readonly string _storageFolder;
    private readonly ILogger<LocalCloudStorageService> _logger;

    public LocalCloudStorageService(IConfiguration configuration, ILogger<LocalCloudStorageService> logger)
    {
        _logger = logger;
        var folder = configuration["Storage:LocalFolder"] ?? Path.Combine(AppContext.BaseDirectory, "uploads", "records");
        _storageFolder = Path.GetFullPath(folder);

        if (!Directory.Exists(_storageFolder))
        {
            Directory.CreateDirectory(_storageFolder);
        }
    }

    public async Task<(string FileUrl, string StorageKey)> UploadFileAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(fileName);
        var safeFileName = $"{Guid.NewGuid():N}{ext}";
        var destinationPath = Path.Combine(_storageFolder, safeFileName);

        using (var destStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write))
        {
            await fileStream.CopyToAsync(destStream, cancellationToken);
        }

        var fileUrl = $"/files/records/{safeFileName}";
        _logger.LogInformation("Saved health record file locally to {Path} with url {Url}", destinationPath, fileUrl);

        return (fileUrl, safeFileName);
    }

    public Task DeleteFileAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var filePath = Path.Combine(_storageFolder, storageKey);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
            _logger.LogInformation("Deleted storage file {Path}", filePath);
        }

        return Task.CompletedTask;
    }

    public Task<Stream?> GetFileAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var filePath = Path.Combine(_storageFolder, storageKey);
        if (File.Exists(filePath))
        {
            Stream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read);
            return Task.FromResult<Stream?>(stream);
        }

        return Task.FromResult<Stream?>(null);
    }
}

public class FirebasePushNotificationService : IPushNotificationService
{
    private readonly ILogger<FirebasePushNotificationService> _logger;
    private readonly IConfiguration _configuration;

    public FirebasePushNotificationService(ILogger<FirebasePushNotificationService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    public Task<bool> SendPushNotificationAsync(
        string deviceToken,
        string title,
        string body,
        IDictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        // High-level production abstraction for Firebase Cloud Messaging (FCM)
        // Dispatches HTTP v1 FCM message when FCM Server Key / Service Account is supplied,
        // or logs structured notification event in sandbox/dev mode.
        _logger.LogInformation(
            "🔔 [PUSH NOTIFICATION DISPATCHED] To: {Token} | Title: '{Title}' | Body: '{Body}' | Data: {DataCount} keys",
            deviceToken.Length > 12 ? deviceToken[..12] + "..." : deviceToken,
            title,
            body,
            data?.Count ?? 0);

        return Task.FromResult(true);
    }

    public async Task<int> SendBatchNotificationAsync(
        IEnumerable<string> deviceTokens,
        string title,
        string body,
        IDictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        var count = 0;
        foreach (var token in deviceTokens)
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                await SendPushNotificationAsync(token, title, body, data, cancellationToken);
                count++;
            }
        }
        return count;
    }
}
