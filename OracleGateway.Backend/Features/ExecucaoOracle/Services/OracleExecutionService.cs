using System.Data;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Responses;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using OracleGateway.Backend.Infrastructure.Metrics;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Services;

public sealed class OracleExecutionService(
    IOracleConnectionFactory connectionFactory, IOracleParameterFactory parameterFactory,
    IOracleTypeMapper typeMapper, OracleCommandBuilder commands, OracleConcurrencyLimiter limiter,
    IOptions<OracleGatewayOptions> options, OracleGatewayMetrics metrics) : IOracleExecutionService
{
    private readonly OracleGatewayOptions _options = options.Value;

    public async Task<OracleExecuteResponse> ExecuteAsync(OracleExecuteRequest request, string correlationId, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew(); var db = Normalize(request.Database); const string operation = "execute";
        await using var lease = await limiter.AcquireAsync(db, cancellationToken);
        using var deadline = Deadline(cancellationToken);
        using var connection = connectionFactory.Create(db);
        try
        {
            await connection.OpenAsync(deadline.Token);
            SetSession(connection, correlationId, operation);
            using var transaction = connection.BeginTransaction();
            using var command = commands.Text(connection, request.Sql, request.Parameters, Timeout(request.TimeoutSeconds), transaction);
            try
            {
                var rows = await command.ExecuteNonQueryAsync(deadline.Token);
                transaction.Commit();
                var response = new OracleExecuteResponse(true, correlationId,
                    new OracleExecutionMetadataDto(sw.ElapsedMilliseconds, rows), parameterFactory.ReadOutputs(command.Parameters));
                metrics.Completed(db, operation, sw.Elapsed.TotalMilliseconds, rowsAffected: rows); return response;
            }
            catch { try { transaction.Rollback(); } catch { } throw; }
        }
        catch (Exception ex) { metrics.Failed(db, operation, ex); throw; }
    }

    public async Task<OracleScalarResponse> ScalarAsync(OracleScalarRequest request, string correlationId, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew(); var db = Normalize(request.Database); const string operation = "scalar";
        await using var lease = await limiter.AcquireAsync(db, cancellationToken);
        using var deadline = Deadline(cancellationToken);
        using var connection = connectionFactory.Create(db);
        try
        {
            await connection.OpenAsync(deadline.Token); SetSession(connection, correlationId, operation);
            using var command = commands.Text(connection, request.Sql, request.Parameters, Timeout(request.TimeoutSeconds));
            var value = await command.ExecuteScalarAsync(deadline.Token);
            value = typeMapper.NormalizeValue(value, "Scalar", _options.MaxClobSizeBytes, _options.MaxBlobSizeBytes);
            var result = new OracleScalarResponse(true, correlationId, value,
                new OracleExecutionMetadataDto(sw.ElapsedMilliseconds), parameterFactory.ReadOutputs(command.Parameters));
            metrics.Completed(db, operation, sw.Elapsed.TotalMilliseconds); return result;
        }
        catch (Exception ex) { metrics.Failed(db, operation, ex); throw; }
    }

    public async Task<OracleProcedureResponse> ProcedureAsync(
        OracleProcedureRequest request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var database = Normalize(request.Database);
        const string operation = "procedure";

        await using var lease = await limiter.AcquireAsync(
            database,
            cancellationToken);

        using var deadline = Deadline(cancellationToken);
        using var connection = connectionFactory.Create(database);

        try
        {
            await connection.OpenAsync(deadline.Token);

            SetSession(connection, correlationId, operation);

            using var transaction = connection.BeginTransaction();

            try
            {
                using var command = commands.Procedure(
                    connection,
                    request.Procedure,
                    request.Parameters,
                    Timeout(request.TimeoutSeconds),
                    transaction);

                await command.ExecuteNonQueryAsync(deadline.Token);

                OracleResultSetDto? resultSet = null;

                var cursors = command.Parameters
                    .Cast<OracleParameter>()
                    .Where(parameter =>
                        parameter.OracleDbType == OracleDbType.RefCursor &&
                        parameter.Value is OracleRefCursor)
                    .ToArray();

                if (cursors.Length > 1)
                {
                    throw new GatewayException(
                        "ValidationError",
                        "MULTIPLE_REF_CURSOR_NOT_SUPPORTED",
                        "Only one REF CURSOR is supported.",
                        StatusCodes.Status400BadRequest);
                }

                if (cursors.Length == 1)
                {
                    using var reader =
                        ((OracleRefCursor)cursors[0].Value).GetDataReader();

                    var columns = typeMapper.GetSchema(reader);
                    var rows = new List<IReadOnlyList<object?>>();

                    while (await reader.ReadAsync(deadline.Token))
                    {
                        if (rows.Count >= _options.MaxResponseRows)
                        {
                            throw Limit("ROW_LIMIT_EXCEEDED");
                        }

                        var row = new object?[reader.FieldCount];

                        for (var index = 0; index < row.Length; index++)
                        {
                            row[index] = typeMapper.ReadValue(reader, index);
                        }

                        rows.Add(row);
                    }

                    resultSet = new OracleResultSetDto(columns, rows);
                }

                var outputParameters =
                    parameterFactory.ReadOutputs(command.Parameters);

                transaction.Commit();

                var response = new OracleProcedureResponse(
                    true,
                    correlationId,
                    new OracleExecutionMetadataDto(
                        stopwatch.ElapsedMilliseconds,
                        RowsReturned: resultSet?.Rows.Count),
                    outputParameters,
                    resultSet);

                metrics.Completed(
                    database,
                    operation,
                    stopwatch.Elapsed.TotalMilliseconds,
                    rowsReturned: resultSet?.Rows.Count);

                return response;
            }
            catch
            {
                try
                {
                    transaction.Rollback();
                }
                catch
                {
                    // A exceção original deve continuar sendo propagada.
                }

                throw;
            }
        }
        catch (Exception exception)
        {
            metrics.Failed(database, operation, exception);
            throw;
        }
    }


    private CancellationTokenSource Deadline(CancellationToken source)
    { var cts = CancellationTokenSource.CreateLinkedTokenSource(source); cts.CancelAfter(TimeSpan.FromSeconds(_options.MaxExecutionTimeSeconds)); return cts; }
    private int Timeout(int? value) => value ?? _options.DefaultCommandTimeoutSeconds;
    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
    private static GatewayException Limit(string code) => new("ResponseLimitExceeded", code, "The result exceeded the configured limit.", 413);
    private static void SetSession(OracleConnection connection, string correlationId, string operation)
    {
        connection.ModuleName = "OracleGateway"; connection.ActionName = operation;
        connection.ClientId = correlationId.Length <= 64 ? correlationId : correlationId[..64];
    }
}
