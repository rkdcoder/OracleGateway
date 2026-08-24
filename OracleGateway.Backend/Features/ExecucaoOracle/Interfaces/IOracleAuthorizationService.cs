namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleAuthorizationService
{
    void EnsureAuthorized(System.Security.Claims.ClaimsPrincipal principal, string database);
}