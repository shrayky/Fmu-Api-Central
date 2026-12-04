using Domain.Authentication;
using Domain.Bot;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.InstanceGroup.Dto;
using Domain.Entitys.InstanceGroup.Interfaces;
using Domain.Entitys.SettingsSchema.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;

namespace WebApi.Controllers;

[ApiController]
[Route("/api/[controller]")]
[Authorize]
[RequireVisibleGroup]
public class InstanceGroupController : ControllerBase
{
    private readonly IInstanceGroupManagerService _manager;

    public InstanceGroupController(IInstanceGroupManagerService manager)
    {
        _manager = manager;
    }

    [HttpGet]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await _manager.List(page, pageSize));

    [HttpGet("links/all")]
    public async Task<IActionResult> ListAllLinks()
        => Ok(await _manager.AllLinks());

    [HttpPost]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> Post([FromBody] InstanceGroupView data)
    {
        var createResult = await _manager.Create(data);
        return createResult.IsSuccess ? Ok() : BadRequest(createResult.Error);
    }

    [HttpPut]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> Put([FromBody] InstanceGroupView data)
    {
        var updateResult = await _manager.Update(data);
        return updateResult.IsSuccess ? Ok() : BadRequest(updateResult.Error);
    }

    [HttpDelete("{id}")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> Delete(string id)
    {
        var deleteResult = await _manager.Delete(id);
        return deleteResult.IsSuccess ? Ok() : BadRequest(deleteResult.Error);
    }

    [HttpPost("force-update")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> ForceUpdate([FromBody] GroupForceUpdateRequest request)
    {
        var result = await _manager.AssignForcedUpdate(request.GroupIds, request.UpdateId);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("export-settings")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> ExportSettings([FromBody] GroupSettingsExportRequest request)
    {
        var result = await _manager.ExportSettings(request.GroupIds);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpGet("{id}/checker-settings")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> CheckerSettings(string id)
    {
        var result = await _manager.HasCheckerSettings(id);
        return result.IsSuccess ? Ok(new { hasSettings = result.Value }) : BadRequest(result.Error);
    }

    [HttpPost("{id}/checker-settings")]
    [RequireMenu(AppMenu.InstanceGroups)]
    [RequestSizeLimit(CheckerSettingsAttachment.RequestBytes)]
    public async Task<IActionResult> UploadCheckerSettings(string id, IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(CheckerSettingsAttachment.InvalidJsonMessage);

        if (file.Length > CheckerSettingsAttachment.MaxBytes)
            return BadRequest(CheckerSettingsAttachment.TooLargeMessage);

        using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        var result = await _manager.SaveCheckerSettings(id, memory.ToArray());
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }

    [HttpDelete("{id}/checker-settings")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> DeleteCheckerSettings(string id)
    {
        var result = await _manager.DeleteCheckerSettings(id);
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }

    [HttpPost("test-channel")]
    [RequireMenu(AppMenu.InstanceGroups)]
    public async Task<IActionResult> TestChannel([FromBody] AlertChannel channel)
    {
        var result = await _manager.TestChannel(channel);
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }
}
