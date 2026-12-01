using DataAnalysis.Application;
using DataAnalysis.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DataAnalysis.Api.Controllers;

/// <summary>User and role management (Admin only). Role changes apply to new tokens; existing tokens keep the old role until they expire.</summary>
[ApiController]
[Route("api/users")]
[Authorize(Roles = "Admin")]
public class UsersController(UserService users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<UserDto>>> List(CancellationToken ct) =>
        Ok(await users.ListAsync(ct));

    [HttpPut("{id:guid}/role")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserDto>> ChangeRole(Guid id, ChangeRoleRequest request, CancellationToken ct) =>
        Ok(await users.ChangeRoleAsync(id, request.Role, ct));
}
