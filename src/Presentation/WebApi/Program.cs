using Application;
using Application.Instance.Services;
using Application.MarkingCalendar.Services;
using Authentication;
using Configuration;
using CouchDb;
using Sqlite;
using Dadata;
using Domain.Configuration;
using Domain.Database;
using Logger;
using Messages.Extensions;
using Domain.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Scalar.AspNetCore;
using Shared.Installer;
using TrueApiIntegration;
using EtrnOfd;
using EtrnSaby;
using VetisApi;
using WebApi.Workers;

var settingsLoadResult = await ParametersLoader.LoadFromAppFolder();
Parameters appSettings = new();

if (settingsLoadResult.IsSuccess)
    appSettings = settingsLoadResult.Value;

if (args.Contains("--help"))
{
    Console.WriteLine("Использование:");
    Console.WriteLine("--service - запуск в режиме службы (рабочий режим под host)");
    Console.WriteLine("--install - установка службы (через fmu-api-central.exe)");
    Console.WriteLine("--uninstall - удаление службы");
    return;
}

if (HostProcessLauncher.IsHostCommand(args))
    Environment.Exit(HostProcessLauncher.Run(args));

if (args.Length > 0 && !args.Contains("--service"))
    return;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls($"http://+:{appSettings.ServerSettings.ApiIpPort}");

builder.Services.AddMemoryCache();
builder.Services.AddJwtAuthentication();

builder.Services.AddConfigurationServices();

builder.Services.AddConfigureLogger(appSettings.LoggerSettings);
builder.Services.AddCouchDb(appSettings.DatabaseConnection);
builder.Services.AddGisMtMarks();
builder.Services.AddApplicationServices();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentVisibility, WebApi.Authorization.HttpCurrentVisibility>();
builder.Services.AddHttpClient(MarkingCalendarService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});
builder.Services.AddTrueApiIntegration();
builder.Services.AddVetisApi();
builder.Services.AddDadata();
builder.Services.AddEtrnSaby();
builder.Services.AddEtrnOfd();
builder.Services.AddBotService(appSettings.BotSettings);

builder.Services.AddControllers();
builder.Services.AddScoped<WebApi.Filters.LegacyAgentApiFilter>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Domain.Authentication.AgentAuthClaims.Policy, policy =>
        policy.RequireAuthenticatedUser()
            .RequireClaim(Domain.Authentication.AgentAuthClaims.Type, Domain.Authentication.AgentAuthClaims.Agent));

    var usersOnly = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(context => Domain.Authentication.UserAuthPolicy.IsUser(context.User))
        .Build();
    options.DefaultPolicy = usersOnly;
    options.FallbackPolicy = usersOnly;
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in TrustedProxies.Resolve(appSettings.ServerSettings.TrustedProxies))
        options.KnownProxies.Add(proxy);
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthRateLimit.Login, context => PerClientWindow(context, AuthRateLimit.LoginPerMinute));
    options.AddPolicy(CheckerDistributionLimits.RateLimitPolicy, context => PerClientWindow(context, AuthRateLimit.LoginPerMinute));
    options.AddPolicy(AuthRateLimit.Refresh, context => PerClientWindow(context, AuthRateLimit.RefreshPerMinute));
    options.AddPolicy(AuthRateLimit.ChangePassword, context => PerClientWindow(context, AuthRateLimit.ChangePasswordPerMinute));
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddHostedService<AfterStartWorker>();
builder.Services.AddHostedService<LegacyAgentApiDisableWorker>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowWebApp",
        policy => policy
            .WithOrigins(CorsOrigins.Resolve(appSettings.ServerSettings.CorsOrigins))
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Content-Disposition"));
});

builder.Services.Configure<KestrelServerOptions>(options =>
{
    options.Limits.MaxRequestBodySize = DatabaseDumpLimits.MaxImportBytes;
    options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(10);
    options.Limits.RequestHeadersTimeout = TimeSpan.FromMinutes(10);
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseCors("AllowWebApp");
app.UseRateLimiter();

app.UseSwagger();
app.UseSwagger(options =>
{
    options.RouteTemplate = "/openapi/{documentName}.json";
});
app.MapScalarApiReference();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await app.RunAsync();

static RateLimitPartition<string> PerClientWindow(HttpContext context, int permitLimit)
    => RateLimitPartition.GetFixedWindowLimiter(
        AuthRateLimit.PartitionKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
