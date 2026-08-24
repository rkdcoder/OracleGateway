using System.Text.Json;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Dtos;

public sealed record OracleCallerDto(
    string? SqlServer,
    string? Database,
    int? SessionId,
    string? Login,
    string? Application);

public sealed class OracleParameterDto
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public string Direction { get; init; } = "Input";
    public JsonElement? Value { get; init; }
    public int? Size { get; init; }
    public byte? Precision { get; init; }
    public byte? Scale { get; init; }
}

public sealed record OracleColumnDto(
    string Name,
    string Type,
    bool Nullable,
    int? Size = null,
    int? Precision = null,
    int? Scale = null,
    string? OracleType = null);

public sealed record OracleErrorDto(
    string Type,
    string Code,
    int? OracleCode,
    string Message);

public sealed record OracleOutputParameterDto(string Name, string Type, object? Value);
public sealed record OracleExecutionMetadataDto(long ElapsedMilliseconds, int? RowsAffected = null, long? RowsReturned = null);
public sealed record OracleResultSetDto(IReadOnlyList<OracleColumnDto> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);
