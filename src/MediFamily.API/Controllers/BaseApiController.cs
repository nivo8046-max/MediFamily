using MediatR;
using MediFamily.Application.Common.Models;
using Microsoft.AspNetCore.Mvc;

namespace MediFamily.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public abstract class BaseApiController : ControllerBase
{
    private ISender? _mediator;
    protected ISender Mediator => _mediator ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    protected IActionResult HandleResult<T>(ApiResponse<T> result)
    {
        if (result == null)
            return NotFound(ApiResponse<T>.Fail("Resource not found"));

        if (result.Success)
            return Ok(result);

        return BadRequest(result);
    }
}
