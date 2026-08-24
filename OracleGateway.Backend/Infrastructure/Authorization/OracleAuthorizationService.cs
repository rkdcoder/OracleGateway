using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using System.Security.Claims;

namespace OracleGateway.Backend.Infrastructure.Authorization;

public sealed class OracleAuthorizationService(
    IOptions<OracleAuthorizationOptions> options)
    : IOracleAuthorizationService
{
    private readonly OracleAuthorizationOptions _options = options.Value;

    public void EnsureAuthorized(ClaimsPrincipal principal, string database)
    {
        var caller =
            principal.Identity?.Name
            ?? principal.FindFirst("client_id")?.Value
            ?? principal.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(caller))
            throw Denied();

        var callerConfiguration = _options.Callers.FirstOrDefault(
            item => string.Equals(
                item.Key.Trim(),
                caller.Trim(),
                StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(callerConfiguration.Key))
        {
            if (_options.DenyWhenCallerIsNotConfigured)
                throw Denied();

            return;
        }

        var normalizedDatabase = database.Trim();

        var isAllowed = callerConfiguration.Value.Any(allowedDatabase =>
            allowedDatabase.Trim() == "*" ||
            string.Equals(
                allowedDatabase.Trim(),
                normalizedDatabase,
                StringComparison.OrdinalIgnoreCase));

        if (!isAllowed)
            throw Denied();
    }

    private static GatewayException Denied()
    {
        return new GatewayException(
            "AuthorizationError",
            "DATABASE_ACCESS_DENIED",
            "The requested Oracle database is not available to this caller.",
            StatusCodes.Status403Forbidden);
    }
}
