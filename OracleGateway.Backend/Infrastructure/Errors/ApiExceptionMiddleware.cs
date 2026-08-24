using System.Text.Json;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Responses;

namespace OracleGateway.Backend.Infrastructure.Errors;

public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, OracleExceptionMapper mapper)
    {
        try { await next(context); }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var correlationId = context.Items["CorrelationId"] as string ?? context.TraceIdentifier;
            var error = mapper.Map(exception, exception is OperationCanceledException, context.RequestAborted.IsCancellationRequested);
            var status = mapper.StatusCode(exception);
            if (status >= 500) logger.LogError(exception, "Oracle gateway failure. CorrelationId={CorrelationId}", correlationId);
            else logger.LogWarning("Oracle gateway request rejected. Type={Type} Code={Code} CorrelationId={CorrelationId}", error.Type, error.Code, correlationId);
            context.Response.Clear(); context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers["X-Correlation-Id"] = correlationId;
            await context.Response.WriteAsJsonAsync(new OracleErrorResponse(false, correlationId, error),
                new JsonSerializerOptions(JsonSerializerDefaults.Web), CancellationToken.None);
        }
    }
}
