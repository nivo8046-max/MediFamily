using MediFamily.Application.Common.Models;
using MediFamily.Application.Features.Family;
using MediFamily.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediFamily.API.Controllers;

[Authorize]
public class FamilyGroupsController : BaseApiController
{
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<FamilyGroupDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetFamilyGroup(Guid id)
    {
        var result = await Mediator.Send(new GetFamilyGroupQuery(id));
        return HandleResult(result);
    }

    [HttpPost("join")]
    [ProducesResponseType(typeof(ApiResponse<FamilyMemberDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> JoinFamilyGroup([FromBody] JoinFamilyGroupCommand command)
    {
        var result = await Mediator.Send(command);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/invite-code")]
    [ProducesResponseType(typeof(ApiResponse<InviteCodeDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RegenerateInviteCode(Guid id)
    {
        var result = await Mediator.Send(new RegenerateInviteCodeCommand(id));
        return HandleResult(result);
    }
}

[Authorize]
public class FamilyMembersController : BaseApiController
{
    [HttpGet("group/{familyGroupId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<List<FamilyMemberDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMembersByGroup(Guid familyGroupId)
    {
        var result = await Mediator.Send(new GetFamilyMembersQuery(familyGroupId));
        return HandleResult(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<FamilyMemberDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AddMember([FromBody] AddFamilyMemberCommand command)
    {
        var result = await Mediator.Send(command);
        return HandleResult(result);
    }

    public record UpdateRoleRequest(FamilyRole Role);

    [HttpPut("{id:guid}/role")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMemberRole(Guid id, [FromBody] UpdateRoleRequest request)
    {
        var result = await Mediator.Send(new UpdateMemberRoleCommand(id, request.Role));
        return HandleResult(result);
    }
}
