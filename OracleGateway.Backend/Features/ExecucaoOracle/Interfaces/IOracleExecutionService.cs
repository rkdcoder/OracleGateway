using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Responses;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleExecutionService
{
    Task<OracleExecuteResponse> ExecuteAsync(OracleExecuteRequest request, string correlationId, CancellationToken cancellationToken);
    Task<OracleScalarResponse> ScalarAsync(OracleScalarRequest request, string correlationId, CancellationToken cancellationToken);
    Task<OracleProcedureResponse> ProcedureAsync(OracleProcedureRequest request, string correlationId, CancellationToken cancellationToken);
}