using Application.Logs.Interfaces;
using Domain.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;

namespace WebApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [RequireMenu(AppMenu.Logs)]
    public class LogsController : ControllerBase
    {
        private readonly ILogInfoService _logInfoService;

        public LogsController(ILogInfoService logInfoService)
        {
            _logInfoService = logInfoService;
        }

        [HttpGet("{logFileName}")]
        public async Task<IActionResult> LogsPacket(string logFileName)
        {
            return Ok(await _logInfoService.Packet(logFileName));
        }
    }
}
