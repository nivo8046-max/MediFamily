using MediFamily.Application.Common.Models;
using MediFamily.Application.Features.Doses;
using MediFamily.Application.Features.Medications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediFamily.API.Controllers;

[Authorize]
[Route("api/[controller]")]
public class MedicationsController : BaseApiController
{
    [HttpGet("member/{familyMemberId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<List<MedicationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByMember(Guid familyMemberId)
    {
        var result = await Mediator.Send(new GetMedicationsByMemberQuery(familyMemberId));
        return HandleResult(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<MedicationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateMedication([FromBody] CreateMedicationCommand command)
    {
        var result = await Mediator.Send(command);
        return HandleResult(result);
    }

    public record AdjustStockRequest(int AdjustmentQuantity);

    [HttpPost("{id:guid}/adjust-stock")]
    [ProducesResponseType(typeof(ApiResponse<MedicationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AdjustStock(Guid id, [FromBody] AdjustStockRequest request)
    {
        var result = await Mediator.Send(new AdjustStockCommand(id, request.AdjustmentQuantity));
        return HandleResult(result);
    }

    [HttpGet("group/{familyGroupId:guid}/low-stock")]
    [ProducesResponseType(typeof(ApiResponse<List<LowStockAlertDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLowStockAlerts(Guid familyGroupId)
    {
        var result = await Mediator.Send(new GetLowStockAlertsQuery(familyGroupId));
        return HandleResult(result);
    }
}

[Authorize]
[Route("api/[controller]")]
public class DosesController : BaseApiController
{
    /// <summary>
    /// Gets today's doses for a specific family member or the entire family group.
    /// </summary>
    [HttpGet("today")]
    [ProducesResponseType(typeof(ApiResponse<List<DoseLogDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTodayDoses(
        [FromQuery] Guid? memberId,
        [FromQuery] Guid? groupId,
        [FromQuery] DateTime? date)
    {
        var result = await Mediator.Send(new GetTodayDosesQuery(memberId, groupId, date));
        return HandleResult(result);
    }

    /// <summary>
    /// Confirms a dose has been taken.
    /// Atomically decrements medication stock and triggers low-stock alerts if threshold is reached.
    /// </summary>
    [HttpPost("{id:guid}/confirm")]
    [ProducesResponseType(typeof(ApiResponse<DoseLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmDose(Guid id)
    {
        var result = await Mediator.Send(new ConfirmDoseCommand(id, null, DateTime.UtcNow));
        return HandleResult(result);
    }

    public record SkipDoseRequest(string? Reason);

    /// <summary>
    /// Marks a dose as skipped with an optional reason.
    /// </summary>
    [HttpPost("{id:guid}/skip")]
    [ProducesResponseType(typeof(ApiResponse<DoseLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SkipDose(Guid id, [FromBody] SkipDoseRequest? request)
    {
        var result = await Mediator.Send(new SkipDoseCommand(id, request?.Reason));
        return HandleResult(result);
    }

    /// <summary>
    /// Triggers generation of daily doses from active schedules.
    /// </summary>
    [HttpPost("generate-daily")]
    [ProducesResponseType(typeof(ApiResponse<int>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GenerateDailyDoses([FromQuery] DateTime? date)
    {
        var count = await Mediator.Send(new GenerateDailyDosesCommand(date));
        return Ok(ApiResponse<int>.Ok(count, $"Generated {count} doses."));
    }
}
