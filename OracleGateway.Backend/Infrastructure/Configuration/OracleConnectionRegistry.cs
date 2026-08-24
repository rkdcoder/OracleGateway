using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Errors;

namespace OracleGateway.Backend.Infrastructure.Configuration;

public sealed class OracleConnectionRegistry(IConfiguration configuration) : IOracleConnectionRegistry
{
    private readonly Dictionary<string, OracleConnectionOptions> _connections = Load(configuration);

    public OracleConnectionOptions GetRequired(string logicalName)
    {
        var normalized = (logicalName ?? string.Empty).Trim().ToUpperInvariant();
        if (!_connections.TryGetValue(normalized, out var options) || !options.Enabled)
            throw new GatewayException("DatabaseNotConfigured", "DATABASE_NOT_CONFIGURED",
                "The requested Oracle database is not available to this caller.", StatusCodes.Status404NotFound);
        return options;
    }

    public IReadOnlyCollection<string> GetEnabledNames() =>
        _connections.Where(x => x.Value.Enabled).Select(x => x.Key).ToArray();

    private static Dictionary<string, OracleConnectionOptions> Load(IConfiguration configuration)
    {
        var result = new Dictionary<string, OracleConnectionOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in configuration.GetSection("OracleConnections").GetChildren())
        {
            var options = child.Get<OracleConnectionOptions>() ?? new OracleConnectionOptions();
            if (options.Enabled && string.IsNullOrWhiteSpace(options.ConnectionString))
                throw new OptionsValidationException($"OracleConnections:{child.Key}", typeof(OracleConnectionOptions),
                    ["ConnectionString is required for an enabled Oracle connection."]);
            result[child.Key.Trim().ToUpperInvariant()] = options;
        }
        return result;
    }
}
