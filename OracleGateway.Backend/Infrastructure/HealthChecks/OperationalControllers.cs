using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Metrics;

namespace OracleGateway.Backend.Infrastructure.HealthChecks;

[ApiController]
public sealed class OperationalControllers(IOracleConnectionRegistry registry, OracleGatewayMetrics metrics) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("health/live")]
    public IActionResult Live() => Ok(new { status = "Healthy" });

    [AllowAnonymous]
    [HttpGet("health/ready")]
    public IActionResult Ready() => registry.GetEnabledNames().Count > 0
        ? Ok(new { status = "Healthy" })
        : StatusCode(503, new { status = "Unhealthy", reason = "No enabled Oracle connection is configured." });

    [Authorize(AuthenticationSchemes = "ApiKey")]
    [HttpGet("health/details")]
    public IActionResult Details() => Ok(new
    {
        status = registry.GetEnabledNames().Count > 0 ? "Healthy" : "Unhealthy",
        configuredOracleDatabases = registry.GetEnabledNames().Count,
        utcNow = DateTimeOffset.UtcNow
    });

    [Authorize(AuthenticationSchemes = "ApiKey")]
    [HttpGet("internal/metrics")]
    public ContentResult Metrics() => Content(metrics.RenderPrometheus(), "text/plain; version=0.0.4; charset=utf-8");
}
