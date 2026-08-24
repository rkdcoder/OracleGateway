using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Responses;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Validators;

namespace OracleGateway.Backend.Features.ExecucaoOracle.V1.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = "ApiKey")]
[Route("internal/oracle/v1")]
public sealed class OracleExecutionController(
    OracleRequestValidator validator, IOracleAuthorizationService authorization,
    IOracleConnectionRegistry registry, IOracleExecutionService execution,
    IOracleQueryStreamingService streaming) : ControllerBase
{
    [HttpPost("query")]
    [Produces("application/x-ndjson")]
    public async Task Query([FromBody] OracleQueryRequest request, CancellationToken cancellationToken)
    {
        validator.Validate(request); Prepare(request.Database, request.CorrelationId);
        await streaming.StreamAsync(HttpContext, request, Correlation(request.CorrelationId), cancellationToken);
    }

    [HttpPost("execute")]
    [ProducesResponseType<OracleExecuteResponse>(200)]
    public async Task<ActionResult<OracleExecuteResponse>> Execute([FromBody] OracleExecuteRequest request, CancellationToken cancellationToken)
    {
        validator.Validate(request); Prepare(request.Database, request.CorrelationId);
        return Ok(await execution.ExecuteAsync(request, Correlation(request.CorrelationId), cancellationToken));
    }

    [HttpPost("scalar")]
    [ProducesResponseType<OracleScalarResponse>(200)]
    public async Task<ActionResult<OracleScalarResponse>> Scalar([FromBody] OracleScalarRequest request, CancellationToken cancellationToken)
    {
        validator.Validate(request); Prepare(request.Database, request.CorrelationId);
        return Ok(await execution.ScalarAsync(request, Correlation(request.CorrelationId), cancellationToken));
    }

    [HttpPost("procedure")]
    [ProducesResponseType<OracleProcedureResponse>(200)]
    public async Task<ActionResult<OracleProcedureResponse>> Procedure([FromBody] OracleProcedureRequest request, CancellationToken cancellationToken)
    {
        validator.Validate(request); Prepare(request.Database, request.CorrelationId);
        return Ok(await execution.ProcedureAsync(request, Correlation(request.CorrelationId), cancellationToken));
    }

    private void Prepare(string database, string? requestedCorrelationId)
    {
        authorization.EnsureAuthorized(User, database); registry.GetRequired(database);
        var id = Correlation(requestedCorrelationId); HttpContext.Items["CorrelationId"] = id;
        HttpContext.Response.Headers["X-Correlation-Id"] = id;
    }
    private string Correlation(string? requested) => HttpContext.Items["CorrelationId"] as string
        ?? (string.IsNullOrWhiteSpace(requested) ? Guid.NewGuid().ToString("D") : requested.Trim());
}
