using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Notifications;

public record NotificationLogDto(
    Guid Id,
    Guid UserId,
    Guid? FamilyMemberId,
    string? MemberDisplayName,
    string Title,
    string Body,
    NotificationType Type,
    DateTime SentAt,
    bool IsRead,
    string? MetadataJson
);

// QUERY: Get Notifications
public record GetNotificationLogsQuery(
    bool? UnreadOnly = false,
    int Limit = 50
) : IRequest<ApiResponse<List<NotificationLogDto>>>;

public class GetNotificationLogsQueryHandler : IRequestHandler<GetNotificationLogsQuery, ApiResponse<List<NotificationLogDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public GetNotificationLogsQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<ApiResponse<List<NotificationLogDto>>> Handle(GetNotificationLogsQuery request, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == null)
            throw new ForbiddenAccessException();

        var query = _context.NotificationLogs
            .Include(n => n.FamilyMember)
            .Where(n => n.UserId == _currentUser.UserId.Value && !n.IsDeleted);

        if (request.UnreadOnly == true)
        {
            query = query.Where(n => !n.IsRead);
        }

        var list = await query
            .OrderByDescending(n => n.SentAt)
            .Take(request.Limit)
            .ToListAsync(cancellationToken);

        var dtos = list.Select(n => new NotificationLogDto(
            n.Id,
            n.UserId,
            n.FamilyMemberId,
            n.FamilyMember?.DisplayName,
            n.Title,
            n.Body,
            n.Type,
            n.SentAt,
            n.IsRead,
            n.MetadataJson
        )).ToList();

        return ApiResponse<List<NotificationLogDto>>.Ok(dtos);
    }
}

// COMMAND: Mark Notification As Read
public record MarkNotificationAsReadCommand(Guid NotificationId) : IRequest<ApiResponse<bool>>;

public class MarkNotificationAsReadCommandHandler : IRequestHandler<MarkNotificationAsReadCommand, ApiResponse<bool>>
{
    private readonly IApplicationDbContext _context;

    public MarkNotificationAsReadCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<bool>> Handle(MarkNotificationAsReadCommand request, CancellationToken cancellationToken)
    {
        var notif = await _context.NotificationLogs.FindAsync(new object[] { request.NotificationId }, cancellationToken);
        if (notif == null || notif.IsDeleted)
            throw new NotFoundException(nameof(NotificationLog), request.NotificationId);

        notif.IsRead = true;
        notif.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);
        return ApiResponse<bool>.Ok(true, "Marked as read.");
    }
}
