using MediFamily.Application.Common.Models;
using MediFamily.Application.Features.Analytics;
using MediFamily.Application.Features.Appointments;
using MediFamily.Application.Features.HealthRecords;
using MediFamily.Application.Features.Notifications;
using MediFamily.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediFamily.API.Controllers;

[Authorize]
[Route("api/[controller]")]
public class AppointmentsController : BaseApiController
{
    [HttpGet("upcoming")]
    [ProducesResponseType(typeof(ApiResponse<List<AppointmentDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUpcoming([FromQuery] Guid? memberId, [FromQuery] Guid? groupId)
    {
        var result = await Mediator.Send(new GetUpcomingAppointmentsQuery(memberId, groupId));
        return HandleResult(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<AppointmentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateAppointmentCommand command)
    {
        var result = await Mediator.Send(command);
        return HandleResult(result);
    }

    [HttpPut("{id:guid}/complete")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Complete(Guid id)
    {
        var result = await Mediator.Send(new CompleteAppointmentCommand(id));
        return HandleResult(result);
    }
}

[Authorize]
[Route("api/[controller]")]
public class HealthRecordsController : BaseApiController
{
    [HttpGet("member/{familyMemberId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<List<HealthRecordDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByMember(
        Guid familyMemberId,
        [FromQuery] HealthRecordType? type,
        [FromQuery] string? search)
    {
        var result = await Mediator.Send(new GetHealthRecordsByMemberQuery(familyMemberId, type, search));
        return HandleResult(result);
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ApiResponse<HealthRecordDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UploadRecord(
        [FromForm] Guid familyMemberId,
        [FromForm] string title,
        [FromForm] HealthRecordType type,
        [FromForm] DateTime recordDate,
        [FromForm] string? doctorOrFacility,
        [FromForm] string? tags,
        [FromForm] string? notes,
        IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(ApiResponse<HealthRecordDto>.Fail("No file provided for upload."));
        }

        using var stream = file.OpenReadStream();
        var command = new UploadHealthRecordCommand(
            familyMemberId,
            title,
            type,
            recordDate,
            doctorOrFacility,
            tags,
            notes,
            stream,
            file.FileName,
            file.ContentType,
            file.Length
        );

        var result = await Mediator.Send(command);
        return HandleResult(result);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id)
    {
        var result = await Mediator.Send(new DeleteHealthRecordCommand(id));
        return HandleResult(result);
    }
}

[Authorize]
[Route("api/[controller]")]
public class AnalyticsController : BaseApiController
{
    /// <summary>
    /// Returns daily and weekly adherence percentages, missed vs taken counts, and structured data
    /// ready for charts and doctor PDF report generation.
    /// </summary>
    [HttpGet("members/{id:guid}/adherence")]
    [ProducesResponseType(typeof(ApiResponse<AdherenceAnalyticsReportDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdherenceAnalytics(Guid id, [FromQuery] string range = "7d")
    {
        var result = await Mediator.Send(new GetAdherenceAnalyticsQuery(id, range));
        return HandleResult(result);
    }
}

[Authorize]
[Route("api/[controller]")]
public class NotificationsController : BaseApiController
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<NotificationLogDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNotifications([FromQuery] bool? unreadOnly, [FromQuery] int limit = 50)
    {
        var result = await Mediator.Send(new GetNotificationLogsQuery(unreadOnly, limit));
        return HandleResult(result);
    }

    [HttpPut("{id:guid}/read")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAsRead(Guid id)
    {
        var result = await Mediator.Send(new MarkNotificationAsReadCommand(id));
        return HandleResult(result);
    }
}
