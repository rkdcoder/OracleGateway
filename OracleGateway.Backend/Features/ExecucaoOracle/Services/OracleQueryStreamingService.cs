using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using OracleGateway.Backend.Infrastructure.Metrics;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Services;

public sealed class OracleQueryStreamingService(
    IOracleConnectionFactory connectionFactory, IOracleTypeMapper typeMapper,
    OracleCommandBuilder commands, OracleConcurrencyLimiter limiter,
    IOptions<OracleGatewayOptions> options, OracleExceptionMapper exceptionMapper,
    OracleGatewayMetrics metrics) : IOracleQueryStreamingService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private readonly OracleGatewayOptions _options = options.Value;

    public async Task StreamAsync(HttpContext context, OracleQueryRequest request, string correlationId, CancellationToken cancellationToken)
    {
        var db = request.Database.Trim().ToUpperInvariant(); const string operation = "query";
        var sw = Stopwatch.StartNew(); var state = new StreamState(); long rows = 0;
        await using var lease = await limiter.AcquireAsync(db, cancellationToken);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(_options.MaxExecutionTimeSeconds));
        using var connection = connectionFactory.Create(db);
        try
        {
            await connection.OpenAsync(deadline.Token);
            connection.ModuleName = "OracleGateway"; connection.ActionName = operation;
            connection.ClientId = correlationId.Length <= 64 ? correlationId : correlationId[..64];
            using var command = commands.Text(connection, request.Sql, request.Parameters,
                request.TimeoutSeconds ?? _options.DefaultCommandTimeoutSeconds);
            using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SequentialAccess, deadline.Token);

            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/x-ndjson; charset=utf-8";
            context.Response.Headers["X-Oracle-Gateway-Protocol"] = "1";
            context.Response.Headers["X-Correlation-Id"] = correlationId;
            await WriteAsync(context, new { kind = "schema", version = 1, columns = typeMapper.GetSchema(reader) }, state, false, deadline.Token);

            while (await reader.ReadAsync(deadline.Token))
            {
                if (rows >= _options.MaxResponseRows) throw Limit("ROW_LIMIT_EXCEEDED", "The query exceeded the row limit.");
                var values = new object?[reader.FieldCount];
                for (var i = 0; i < values.Length; i++) values[i] = typeMapper.ReadValue(reader, i);
                var line = JsonSerializer.SerializeToUtf8Bytes(new { kind = "row", values }, JsonOptions);
                if (line.Length + 1 > _options.MaxRowBytes) throw Limit("ROW_SIZE_LIMIT_EXCEEDED", "A row exceeded the size limit.");
                await WriteBytesAsync(context, line, state, false, deadline.Token); rows++;
            }

            await WriteAsync(context, new { kind = "complete", rowsReturned = rows, elapsedMilliseconds = sw.ElapsedMilliseconds }, state, false, deadline.Token);
            metrics.Completed(db, operation, sw.Elapsed.TotalMilliseconds, rowsReturned: rows, responseBytes: state.Bytes);
        }
        catch (Exception ex) when (context.Response.HasStarted)
        {
            metrics.Failed(db, operation, ex);
            if (!context.RequestAborted.IsCancellationRequested)
            {
                var error = exceptionMapper.Map(ex, deadline.IsCancellationRequested, context.RequestAborted.IsCancellationRequested);
                try { await WriteAsync(context, new { kind = "error", correlationId, error }, state, true, CancellationToken.None); }
                catch { context.Abort(); }
            }
        }
        catch (Exception ex)
        {
            metrics.Failed(db, operation, ex); throw;
        }
    }

    private async Task WriteAsync(HttpContext context, object value, StreamState state, bool terminalError, CancellationToken token)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        await WriteBytesAsync(context, payload, state, terminalError, token);
    }

    private async Task WriteBytesAsync(HttpContext context, byte[] payload, StreamState state, bool terminalError, CancellationToken token)
    {
        var projected = state.Bytes + payload.Length + 1L;
        if (!terminalError && projected > _options.MaxResponseBytes)
            throw Limit("RESPONSE_SIZE_LIMIT_EXCEEDED", "The response exceeded the size limit.");
        await context.Response.Body.WriteAsync(payload, token);
        await context.Response.Body.WriteAsync("\n"u8.ToArray(), token);
        await context.Response.Body.FlushAsync(token); state.Bytes = projected;
    }

    private sealed class StreamState { public long Bytes { get; set; } }
    private static GatewayException Limit(string code, string message) => new("ResponseLimitExceeded", code, message, 413);
}
