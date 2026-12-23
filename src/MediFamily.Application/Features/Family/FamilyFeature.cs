using FluentValidation;
using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Family;

// DTOs
public record FamilyMemberDto(
    Guid Id,
    Guid FamilyGroupId,
    Guid? UserId,
    string DisplayName,
    string Relationship,
    DateTime? DateOfBirth,
    string? BloodType,
    string? Allergies,
    string? MedicalConditions,
    string? AvatarUrl,
    FamilyRole Role,
    bool IsEmergencyContact,
    int ActiveMedicationsCount,
    bool IsLinkedToAppUser
);

public record FamilyGroupDto(
    Guid Id,
    string Name,
    string? Description,
    string InviteCode,
    DateTime? InviteCodeExpiresAt,
    List<FamilyMemberDto> Members
);

public record InviteCodeDto(
    string InviteCode,
    DateTime? ExpiresAt,
    string GroupName
);

// QUERY: Get Family Group
public record GetFamilyGroupQuery(Guid FamilyGroupId) : IRequest<ApiResponse<FamilyGroupDto>>;

public class GetFamilyGroupQueryHandler : IRequestHandler<GetFamilyGroupQuery, ApiResponse<FamilyGroupDto>>
{
    private readonly IApplicationDbContext _context;

    public GetFamilyGroupQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<FamilyGroupDto>> Handle(GetFamilyGroupQuery request, CancellationToken cancellationToken)
    {
        var group = await _context.FamilyGroups
            .Include(g => g.Members.Where(m => !m.IsDeleted))
                .ThenInclude(m => m.Medications.Where(med => med.IsActive && !med.IsDeleted))
            .FirstOrDefaultAsync(g => g.Id == request.FamilyGroupId && !g.IsDeleted, cancellationToken);

        if (group == null)
            throw new NotFoundException(nameof(FamilyGroup), request.FamilyGroupId);

        var memberDtos = group.Members.Select(m => new FamilyMemberDto(
            m.Id,
            m.FamilyGroupId,
            m.UserId,
            m.DisplayName,
            m.Relationship,
            m.DateOfBirth,
            m.BloodType,
            m.Allergies,
            m.MedicalConditions,
            m.AvatarUrl,
            m.Role,
            m.IsEmergencyContact,
            m.Medications.Count,
            m.UserId.HasValue
        )).ToList();

        var groupDto = new FamilyGroupDto(
            group.Id,
            group.Name,
            group.Description,
            group.InviteCode,
            group.InviteCodeExpiresAt,
            memberDtos
        );

        return ApiResponse<FamilyGroupDto>.Ok(groupDto);
    }
}

// QUERY: Get Family Members
public record GetFamilyMembersQuery(Guid FamilyGroupId) : IRequest<ApiResponse<List<FamilyMemberDto>>>;

public class GetFamilyMembersQueryHandler : IRequestHandler<GetFamilyMembersQuery, ApiResponse<List<FamilyMemberDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetFamilyMembersQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<FamilyMemberDto>>> Handle(GetFamilyMembersQuery request, CancellationToken cancellationToken)
    {
        var members = await _context.FamilyMembers
            .Where(m => m.FamilyGroupId == request.FamilyGroupId && !m.IsDeleted)
            .Include(m => m.Medications.Where(med => med.IsActive && !med.IsDeleted))
            .ToListAsync(cancellationToken);

        var dtos = members.Select(m => new FamilyMemberDto(
            m.Id,
            m.FamilyGroupId,
            m.UserId,
            m.DisplayName,
            m.Relationship,
            m.DateOfBirth,
            m.BloodType,
            m.Allergies,
            m.MedicalConditions,
            m.AvatarUrl,
            m.Role,
            m.IsEmergencyContact,
            m.Medications.Count,
            m.UserId.HasValue
        )).ToList();

        return ApiResponse<List<FamilyMemberDto>>.Ok(dtos);
    }
}

// COMMAND: Join Family Group by Invite Code
public record JoinFamilyGroupCommand(
    string InviteCode,
    string Relationship,
    string? DisplayName
) : IRequest<ApiResponse<FamilyMemberDto>>;

public class JoinFamilyGroupCommandHandler : IRequestHandler<JoinFamilyGroupCommand, ApiResponse<FamilyMemberDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public JoinFamilyGroupCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<FamilyMemberDto>> Handle(JoinFamilyGroupCommand request, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == null)
            throw new ForbiddenAccessException();

        var code = request.InviteCode.Trim().ToUpperInvariant();
        var group = await _context.FamilyGroups
            .Include(g => g.Members)
            .FirstOrDefaultAsync(g => g.InviteCode == code && !g.IsDeleted, cancellationToken);

        if (group == null)
        {
            return ApiResponse<FamilyMemberDto>.Fail("Invalid invite code. Please check with your family administrator.");
        }

        if (group.InviteCodeExpiresAt.HasValue && group.InviteCodeExpiresAt.Value < DateTime.UtcNow)
        {
            return ApiResponse<FamilyMemberDto>.Fail("This invite code has expired. Please request a new one from your family administrator.");
        }

        var user = await _context.Users.FindAsync(new object[] { _currentUser.UserId.Value }, cancellationToken);
        if (user == null)
            throw new NotFoundException(nameof(User), _currentUser.UserId.Value);

        // Check if user is already a member of this family
        var existing = group.Members.FirstOrDefault(m => m.UserId == user.Id && !m.IsDeleted);
        if (existing != null)
        {
            return ApiResponse<FamilyMemberDto>.Fail("You are already a member of this family circle.");
        }

        var member = new FamilyMember
        {
            FamilyGroupId = group.Id,
            UserId = user.Id,
            DisplayName = !string.IsNullOrWhiteSpace(request.DisplayName) ? request.DisplayName.Trim() : user.FullName,
            Relationship = request.Relationship.Trim(),
            Role = FamilyRole.Caregiver, // Joining users typically act as Caregiver companions
            CreatedAt = DateTime.UtcNow
        };

        _context.FamilyMembers.Add(member);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new FamilyMemberDto(
            member.Id,
            member.FamilyGroupId,
            member.UserId,
            member.DisplayName,
            member.Relationship,
            member.DateOfBirth,
            member.BloodType,
            member.Allergies,
            member.MedicalConditions,
            member.AvatarUrl,
            member.Role,
            member.IsEmergencyContact,
            0,
            true
        );

        return ApiResponse<FamilyMemberDto>.Ok(dto, $"Successfully joined {group.Name}!");
    }
}

// COMMAND: Add Family Member (Dependent profile or companion)
public record AddFamilyMemberCommand(
    Guid FamilyGroupId,
    string DisplayName,
    string Relationship,
    DateTime? DateOfBirth,
    string? BloodType,
    string? Allergies,
    string? MedicalConditions,
    FamilyRole Role,
    bool IsEmergencyContact
) : IRequest<ApiResponse<FamilyMemberDto>>;

public class AddFamilyMemberCommandHandler : IRequestHandler<AddFamilyMemberCommand, ApiResponse<FamilyMemberDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public AddFamilyMemberCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<FamilyMemberDto>> Handle(AddFamilyMemberCommand request, CancellationToken cancellationToken)
    {
        var group = await _context.FamilyGroups.FindAsync(new object[] { request.FamilyGroupId }, cancellationToken);
        if (group == null || group.IsDeleted)
            throw new NotFoundException(nameof(FamilyGroup), request.FamilyGroupId);

        var member = new FamilyMember
        {
            FamilyGroupId = group.Id,
            DisplayName = request.DisplayName.Trim(),
            Relationship = request.Relationship.Trim(),
            DateOfBirth = request.DateOfBirth,
            BloodType = request.BloodType,
            Allergies = request.Allergies,
            MedicalConditions = request.MedicalConditions,
            Role = request.Role,
            IsEmergencyContact = request.IsEmergencyContact,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = _currentUser.UserEmail
        };

        _context.FamilyMembers.Add(member);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new FamilyMemberDto(
            member.Id,
            member.FamilyGroupId,
            member.UserId,
            member.DisplayName,
            member.Relationship,
            member.DateOfBirth,
            member.BloodType,
            member.Allergies,
            member.MedicalConditions,
            member.AvatarUrl,
            member.Role,
            member.IsEmergencyContact,
            0,
            false
        );

        return ApiResponse<FamilyMemberDto>.Ok(dto, "Family member added successfully.");
    }
}

// COMMAND: Update Member Role
public record UpdateMemberRoleCommand(Guid MemberId, FamilyRole NewRole) : IRequest<ApiResponse<bool>>;

public class UpdateMemberRoleCommandHandler : IRequestHandler<UpdateMemberRoleCommand, ApiResponse<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public UpdateMemberRoleCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<bool>> Handle(UpdateMemberRoleCommand request, CancellationToken cancellationToken)
    {
        var member = await _context.FamilyMembers.FindAsync(new object[] { request.MemberId }, cancellationToken);
        if (member == null || member.IsDeleted)
            throw new NotFoundException(nameof(FamilyMember), request.MemberId);

        // RBAC check: verify requester has Admin role in this group
        if (_currentUser.UserId.HasValue)
        {
            var requester = await _context.FamilyMembers.FirstOrDefaultAsync(
                m => m.FamilyGroupId == member.FamilyGroupId && m.UserId == _currentUser.UserId.Value && !m.IsDeleted,
                cancellationToken);

            if (requester == null || requester.Role != FamilyRole.Admin)
            {
                throw new ForbiddenAccessException("Only family group Administrators can modify member roles.");
            }
        }

        member.Role = request.NewRole;
        member.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);
        return ApiResponse<bool>.Ok(true, "Role updated successfully.");
    }
}

// COMMAND: Regenerate Invite Code
public record RegenerateInviteCodeCommand(Guid FamilyGroupId) : IRequest<ApiResponse<InviteCodeDto>>;

public class RegenerateInviteCodeCommandHandler : IRequestHandler<RegenerateInviteCodeCommand, ApiResponse<InviteCodeDto>>
{
    private readonly IApplicationDbContext _context;

    public RegenerateInviteCodeCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<InviteCodeDto>> Handle(RegenerateInviteCodeCommand request, CancellationToken cancellationToken)
    {
        var group = await _context.FamilyGroups.FindAsync(new object[] { request.FamilyGroupId }, cancellationToken);
        if (group == null || group.IsDeleted)
            throw new NotFoundException(nameof(FamilyGroup), request.FamilyGroupId);

        group.GenerateNewInviteCode();
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new InviteCodeDto(group.InviteCode, group.InviteCodeExpiresAt, group.Name);
        return ApiResponse<InviteCodeDto>.Ok(dto, "New invite code generated.");
    }
}
