using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;

namespace OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Responses;

public sealed record OracleExecuteResponse(
    bool Success,
    string CorrelationId,
    OracleExecutionMetadataDto Metadata,
    IReadOnlyList<OracleOutputParameterDto> OutputParameters);

public sealed record OracleScalarResponse(
    bool Success,
    string CorrelationId,
    object? Value,
    OracleExecutionMetadataDto Metadata,
    IReadOnlyList<OracleOutputParameterDto> OutputParameters);

public sealed record OracleProcedureResponse(
    bool Success,
    string CorrelationId,
    OracleExecutionMetadataDto Metadata,
    IReadOnlyList<OracleOutputParameterDto> OutputParameters,
    OracleResultSetDto? ResultSet);

public sealed record OracleErrorResponse(bool Success, string CorrelationId, OracleErrorDto Error);
