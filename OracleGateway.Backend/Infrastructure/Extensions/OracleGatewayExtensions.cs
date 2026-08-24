using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.External;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Features.ExecucaoOracle.Providers;
using OracleGateway.Backend.Features.ExecucaoOracle.Services;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Validators;
using OracleGateway.Backend.Infrastructure.Authorization;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using OracleGateway.Backend.Infrastructure.Metrics;

namespace OracleGateway.Backend.Infrastructure.Extensions;

public static class OracleGatewayExtensions
{
    public static IServiceCollection AddOracleGateway(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OracleGatewayOptions>().Bind(configuration.GetSection(OracleGatewayOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OracleAuthorizationOptions>().Bind(configuration.GetSection("OracleAuthorization")).ValidateOnStart();
        services.AddSingleton<IOracleConnectionRegistry, OracleConnectionRegistry>();
        services.AddSingleton<IOracleAuthorizationService, OracleAuthorizationService>();
        services.AddSingleton<OracleGatewayMetrics>(); services.AddSingleton<OracleExceptionMapper>();
        services.AddSingleton<OracleConcurrencyLimiter>(); services.AddSingleton<IOracleConnectionFactory, OracleConnectionFactory>();
        services.AddSingleton<IOracleParameterFactory, OracleParameterFactory>(); services.AddSingleton<IOracleTypeMapper, OracleTypeMapper>();
        services.AddSingleton<OracleCommandBuilder>(); services.AddSingleton<OracleRequestValidator>();
        services.AddScoped<IOracleExecutionService, OracleExecutionService>(); services.AddScoped<IOracleQueryStreamingService, OracleQueryStreamingService>();
        return services;
    }
    public static IEndpointRouteBuilder MapOracleGatewayHealthChecks(this IEndpointRouteBuilder endpoints) => endpoints;
}

public sealed class RequestBodyLimitMiddleware(RequestDelegate next, IOptions<OracleGatewayOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/internal/oracle", StringComparison.OrdinalIgnoreCase))
        {
            var limit = options.Value.MaxRequestBodyBytes;
            if (context.Request.ContentLength > limit) throw new GatewayException("ValidationError", "REQUEST_BODY_TOO_LARGE", "The request body exceeded the configured limit.", 413);
            var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
        }
        await next(context);
    }
}
