using System.Text.Json;
using Application.Instance.Interfaces;
using Application.Instance.Services;
using Domain.Entitys.Instance.Dto;
using Domain.Entitys.Instance.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;
using Microsoft.AspNetCore.RateLimiting;

namespace WebApi.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class FmuApiInstanceController : ControllerBase
{
    private readonly IInstanceManagerService  _managerService;
    private readonly ICheckerDistributionService _checkerDistribution;

    public FmuApiInstanceController(
        IInstanceManagerService managerService,
        ICheckerDistributionService checkerDistribution)
    {
        _managerService = managerService;
        _checkerDistribution = checkerDistribution;
    }
    
    [HttpPut]
    [RequireInstanceChange]
    public async Task<IActionResult> Put([FromBody] JsonDocument packet)
    {
        var informationPacket = packet.RootElement.GetRawText();

        var updateResult = await _managerService.UpdateFmuApiInstanceInformation(informationPacket);
        
        return updateResult.IsSuccess ? Ok(updateResult.Value) : BadRequest(updateResult.Error);
    }

    [HttpPost]
    [RequireInstanceChange]
    public async Task<IActionResult> Post([FromBody] InstanceMonitoringInformation packet)
    {
        var createResult = await _managerService.CreateNew(packet);
        
        return createResult ? Ok() : BadRequest();
    }

    [HttpDelete("{token}")]
    [RequireInstanceChange]
    public async Task<IActionResult> Delete(string token)
    {
        var deleteResult = await _managerService.Delete(token);

        return deleteResult.IsSuccess ? Ok() : BadRequest(deleteResult.Error);
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery, Bind(Prefix = "")] InstanceListFilter? filter = null)
    {
        if (filter == null)
            filter = new InstanceListFilter();

        var result = await _managerService.InstancesList(page, pageSize, filter);

        return Ok(result);
    }

    [HttpPost("force-update")]
    [RequireInstanceChange]
    public async Task<IActionResult> ForceUpdate([FromBody] ForceUpdateRequest request)
    {
        var result = await _managerService.AssignForcedUpdate(request.Tokens, request.UpdateId);

        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Назначает выбранным инстансам группу. Пустой groupId снимает группу.
    /// </summary>
    [HttpPost("assign-group")]
    [RequireInstanceChange]
    public async Task<IActionResult> AssignGroup([FromBody] GroupAssignRequest request)
    {
        var result = await _managerService.AssignGroup(request.Tokens, request.GroupId);

        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Без JWT: команду выполняют на кассе, сессии администратора там нет.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(CheckerDistributionLimits.RateLimitPolicy)]
    [HttpGet("{token}/checker-distribution")]
    public async Task<IActionResult> DownloadCheckerDistribution(string token)
    {
        var result = await _checkerDistribution.Build(token);

        if (result.IsFailure)
            return Plain(result.Error, CheckerDistributionLimits.FailureStatusCode(result.Error));

        var download = result.Value;
        return new FileStreamResult(download.Content, download.ContentType)
        {
            FileDownloadName = download.FileName
        };
    }

    [HttpGet("{token}/checker-install-command")]
    [RequireInstanceChange]
    public async Task<IActionResult> InstallCommand(string token)
    {
        var result = await _checkerDistribution.InstallCommand(token);

        return result.IsSuccess ? Ok(new { command = result.Value }) : Plain(result.Error, StatusCodes.Status400BadRequest);
    }

    private ContentResult Plain(string error, int statusCode) => new()
    {
        StatusCode = statusCode,
        Content = error,
        ContentType = "text/plain; charset=utf-8"
    };
}