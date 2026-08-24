using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleQueryStreamingService
{
    Task StreamAsync(HttpContext httpContext, OracleQueryRequest request, string correlationId, CancellationToken cancellationToken);
}