using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;

namespace OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;

public abstract class OracleRequestBase
{
    public required string Database { get; init; }
    public IReadOnlyList<OracleParameterDto> Parameters { get; init; } = [];
    public int? TimeoutSeconds { get; init; }
    public string? CorrelationId { get; init; }
    public OracleCallerDto? Caller { get; init; }
}

public sealed class OracleQueryRequest : OracleRequestBase
{
    public required string Sql { get; init; }
}

public sealed class OracleExecuteRequest : OracleRequestBase
{
    public required string Sql { get; init; }
}

public sealed class OracleScalarRequest : OracleRequestBase
{
    public required string Sql { get; init; }
}

public sealed class OracleProcedureRequest : OracleRequestBase
{
    public required string Procedure { get; init; }
}
