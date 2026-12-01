// Ignore Spelling: App

using Application.Configuration.Interfaces;
using Domain.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Authorization;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace WebApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ConfigurationController : ControllerBase
    {
        private readonly IConfigurationApplicationService _configurationService;

        public ConfigurationController(IConfigurationApplicationService parametersService)
        {
            _configurationService = parametersService;
        }

        [HttpGet]
        public async Task<IActionResult> AppConfiguration()
        {
            var jsonConfig = await _configurationService.Current();
            return Content(jsonConfig, "application/json");
        }

        [HttpPost]
        public async Task<IActionResult> AppConfigurationUpload([FromBody] JsonDocument request)
        {
            var content = request.RootElement.GetProperty("Content").GetRawText();
            var updated = await _configurationService.Update(content, UserRole.From(User));
            if (updated.IsFailure)
                return updated.Error == RoleAccess.Denied
                    ? StatusCode(StatusCodes.Status403Forbidden)
                    : BadRequest(updated.Error);

            return Content(content, "application/json");
        }

        [HttpGet("export")]
        [RequireMenu(AppMenu.Service)]
        public async Task<IActionResult> ExportPortable(CancellationToken cancellationToken)
        {
            var result = await _configurationService.ExportPortable(cancellationToken);
            if (result.IsFailure)
                return BadRequest(result.Error);

            var file = result.Value;
            var bytes = Encoding.UTF8.GetBytes(file.Json);
            return File(bytes, file.ContentType, file.FileName);
        }

        [HttpPost("import")]
        [RequireMenu(AppMenu.Service)]
        public async Task<IActionResult> ImportPortable(IFormFile file, CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Не выбран файл настроек");

            var result = await _configurationService.ImportPortable(file, cancellationToken);
            return result.IsSuccess ? Ok() : BadRequest(result.Error);
        }

        [HttpGet("about")]
        [AllowAnonymous]
        public IActionResult About() => Ok(_configurationService.AppInformation());

        /// <summary>
        /// Локальное время сервера: рабочий день автогашения считается по нему, а не по часам браузера.
        /// </summary>
        [HttpGet("time")]
        public IActionResult Time() =>
            Ok(new { local = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) });
    }
}
