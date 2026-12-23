using FluentValidation;
using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Auth;

// DTOs
public record AuthResponseDto(
    Guid UserId,
    string FullName,
    string Email,
    string PreferredLanguage,
    string AccessToken,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    Guid DefaultFamilyGroupId,
    Guid DefaultFamilyMemberId
);

public record UserProfileDto(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    string PreferredLanguage,
    string? AvatarUrl,
    List<FamilyMemberSummaryDto> Profiles
);

public record FamilyMemberSummaryDto(
    Guid MemberId,
    Guid FamilyGroupId,
    string FamilyGroupName,
    string DisplayName,
    string Relationship,
    FamilyRole Role,
    string? AvatarUrl
);

// COMMAND: Register
public record RegisterCommand(
    string FullName,
    string Email,
    string Password,
    string? PhoneNumber,
    string? PreferredLanguage,
    string? FamilyGroupName
) : IRequest<ApiResponse<AuthResponseDto>>;

public class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(v => v.FullName).NotEmpty().MaximumLength(100);
        RuleFor(v => v.Email).NotEmpty().EmailAddress().MaximumLength(150);
        RuleFor(v => v.Password).NotEmpty().MinimumLength(6);
    }
}

public class RegisterCommandHandler : IRequestHandler<RegisterCommand, ApiResponse<AuthResponseDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly IJwtTokenGenerator _tokenGenerator;

    public RegisterCommandHandler(IApplicationDbContext context, IJwtTokenGenerator tokenGenerator)
    {
        _context = context;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<ApiResponse<AuthResponseDto>> Handle(RegisterCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await _context.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);
        if (exists)
        {
            return ApiResponse<AuthResponseDto>.Fail("A user with this email address already exists.");
        }

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            PhoneNumber = request.PhoneNumber,
            PreferredLanguage = request.PreferredLanguage ?? "en",
            CreatedAt = DateTime.UtcNow
        };

        // Create default family group
        var groupName = string.IsNullOrWhiteSpace(request.FamilyGroupName)
            ? $"{user.FullName}'s Family"
            : request.FamilyGroupName.Trim();

        var familyGroup = new FamilyGroup
        {
            Name = groupName,
            Description = "Main family circle for managing medications and appointments"
        };
        familyGroup.GenerateNewInviteCode();

        // Create user's self profile in the family group
        var selfMember = new FamilyMember
        {
            FamilyGroup = familyGroup,
            User = user,
            DisplayName = user.FullName,
            Relationship = "Self",
            Role = FamilyRole.Admin,
            CreatedAt = DateTime.UtcNow
        };

        familyGroup.Members.Add(selfMember);

        // Generate tokens
        var refreshToken = _tokenGenerator.GenerateRefreshToken(user.Id);
        user.RefreshTokens.Add(refreshToken);

        _context.Users.Add(user);
        _context.FamilyGroups.Add(familyGroup);
        _context.FamilyMembers.Add(selfMember);

        await _context.SaveChangesAsync(cancellationToken);

        var accessToken = _tokenGenerator.GenerateAccessToken(user, new[] { selfMember.Role.ToString() });

        var response = new AuthResponseDto(
            user.Id,
            user.FullName,
            user.Email,
            user.PreferredLanguage,
            accessToken,
            refreshToken.Token,
            refreshToken.ExpiresAt,
            familyGroup.Id,
            selfMember.Id
        );

        return ApiResponse<AuthResponseDto>.Ok(response, "Registration successful.");
    }
}

// COMMAND: Login
public record LoginCommand(string Email, string Password) : IRequest<ApiResponse<AuthResponseDto>>;

public class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(v => v.Email).NotEmpty().EmailAddress();
        RuleFor(v => v.Password).NotEmpty();
    }
}

public class LoginCommandHandler : IRequestHandler<LoginCommand, ApiResponse<AuthResponseDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly IJwtTokenGenerator _tokenGenerator;

    public LoginCommandHandler(IApplicationDbContext context, IJwtTokenGenerator tokenGenerator)
    {
        _context = context;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<ApiResponse<AuthResponseDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return ApiResponse<AuthResponseDto>.Fail("Invalid email or password.");
        }

        var profiles = await _context.FamilyMembers
            .AsNoTracking()
            .Where(p => p.UserId == user.Id)
            .ToListAsync(cancellationToken);

        var roles = profiles.Select(p => p.Role.ToString()).Distinct().ToList();
        if (!roles.Any()) roles.Add(FamilyRole.Member.ToString());

        var accessToken = _tokenGenerator.GenerateAccessToken(user, roles);
        var refreshToken = _tokenGenerator.GenerateRefreshToken(user.Id);

        _context.RefreshTokens.Add(refreshToken);
        await _context.SaveChangesAsync(cancellationToken);

        var primaryProfile = profiles.FirstOrDefault();
        var groupId = primaryProfile?.FamilyGroupId ?? Guid.Empty;
        var memberId = primaryProfile?.Id ?? Guid.Empty;

        var response = new AuthResponseDto(
            user.Id,
            user.FullName,
            user.Email,
            user.PreferredLanguage,
            accessToken,
            refreshToken.Token,
            refreshToken.ExpiresAt,
            groupId,
            memberId
        );

        return ApiResponse<AuthResponseDto>.Ok(response, "Login successful.");
    }
}

// COMMAND: Refresh Token
public record RefreshTokenCommand(string AccessToken, string RefreshToken) : IRequest<ApiResponse<AuthResponseDto>>;

public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, ApiResponse<AuthResponseDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly IJwtTokenGenerator _tokenGenerator;

    public RefreshTokenCommandHandler(IApplicationDbContext context, IJwtTokenGenerator tokenGenerator)
    {
        _context = context;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<ApiResponse<AuthResponseDto>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var tokenRecord = await _context.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken, cancellationToken);

        if (tokenRecord == null || !tokenRecord.IsActive)
        {
            return ApiResponse<AuthResponseDto>.Fail("Invalid or expired refresh token.");
        }

        var user = tokenRecord.User;
        tokenRecord.IsRevoked = true;
        tokenRecord.RevokedAt = DateTime.UtcNow;

        var newRefreshToken = _tokenGenerator.GenerateRefreshToken(user.Id);
        tokenRecord.ReplacedByToken = newRefreshToken.Token;
        _context.RefreshTokens.Add(newRefreshToken);

        var profiles = await _context.FamilyMembers
            .AsNoTracking()
            .Where(p => p.UserId == user.Id)
            .ToListAsync(cancellationToken);

        var roles = profiles.Select(p => p.Role.ToString()).Distinct().ToList();
        var newAccessToken = _tokenGenerator.GenerateAccessToken(user, roles);

        await _context.SaveChangesAsync(cancellationToken);

        var primaryProfile = profiles.FirstOrDefault();

        var response = new AuthResponseDto(
            user.Id,
            user.FullName,
            user.Email,
            user.PreferredLanguage,
            newAccessToken,
            newRefreshToken.Token,
            newRefreshToken.ExpiresAt,
            primaryProfile?.FamilyGroupId ?? Guid.Empty,
            primaryProfile?.Id ?? Guid.Empty
        );

        return ApiResponse<AuthResponseDto>.Ok(response, "Token refreshed successfully.");
    }
}

// COMMAND: Update FCM Device Token
public record UpdateFcmTokenCommand(string FcmDeviceToken) : IRequest<ApiResponse<bool>>;

public class UpdateFcmTokenCommandHandler : IRequestHandler<UpdateFcmTokenCommand, ApiResponse<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public UpdateFcmTokenCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<bool>> Handle(UpdateFcmTokenCommand request, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == null)
            throw new ForbiddenAccessException();

        var user = await _context.Users.FindAsync(new object[] { _currentUser.UserId.Value }, cancellationToken);
        if (user == null)
            throw new NotFoundException(nameof(User), _currentUser.UserId.Value);

        user.FcmDeviceToken = request.FcmDeviceToken;
        user.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);
        return ApiResponse<bool>.Ok(true, "FCM token updated successfully.");
    }
}

// QUERY: Get Current User
public record GetCurrentUserQuery : IRequest<ApiResponse<UserProfileDto>>;

public class GetCurrentUserQueryHandler : IRequestHandler<GetCurrentUserQuery, ApiResponse<UserProfileDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public GetCurrentUserQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<UserProfileDto>> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == null)
            throw new ForbiddenAccessException();

        var user = await _context.Users
            .Include(u => u.FamilyProfiles)
                .ThenInclude(p => p.FamilyGroup)
            .FirstOrDefaultAsync(u => u.Id == _currentUser.UserId.Value, cancellationToken);

        if (user == null)
            throw new NotFoundException(nameof(User), _currentUser.UserId.Value);

        var profileSummaries = user.FamilyProfiles.Select(p => new FamilyMemberSummaryDto(
            p.Id,
            p.FamilyGroupId,
            p.FamilyGroup.Name,
            p.DisplayName,
            p.Relationship,
            p.Role,
            p.AvatarUrl
        )).ToList();

        var dto = new UserProfileDto(
            user.Id,
            user.FullName,
            user.Email,
            user.PhoneNumber,
            user.PreferredLanguage,
            user.AvatarUrl,
            profileSummaries
        );

        return ApiResponse<UserProfileDto>.Ok(dto);
    }
}
