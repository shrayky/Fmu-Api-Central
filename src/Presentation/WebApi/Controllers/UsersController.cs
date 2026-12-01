using Domain.Authentication;
using Domain.Entitys.Users.Dto;
using Domain.Entitys.Users.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;

namespace WebApi.Controllers;

[ApiController]
[Route("/api/[controller]")]
[Authorize]
[RequireMenu(AppMenu.Users)]
public class UsersController : ControllerBase
{
    private readonly IUsersManagerService _manager;

    public UsersController(IUsersManagerService manager)
    {
        _manager = manager;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await _manager.List(page, pageSize));

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] UserView data)
    {
        var createResult = await _manager.Create(data);
        return createResult.IsSuccess ? Ok() : BadRequest(createResult.Error);
    }

    [HttpPut]
    public async Task<IActionResult> Put([FromBody] UserView data)
    {
        var updateResult = await _manager.Update(data);
        return updateResult.IsSuccess ? Ok() : BadRequest(updateResult.Error);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var deleteResult = await _manager.Delete(id);
        return deleteResult.IsSuccess ? Ok() : BadRequest(deleteResult.Error);
    }

    [HttpPost("{id}/password")]
    public async Task<IActionResult> ChangePassword(string id, [FromBody] ChangeUserPasswordRequest data)
    {
        var result = await _manager.ChangePassword(id, data.Password);
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }
}
