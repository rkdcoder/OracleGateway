using OracleGateway.Backend.Infrastructure.Configuration;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleConnectionRegistry
{
    OracleConnectionOptions GetRequired(string logicalName);
    IReadOnlyCollection<string> GetEnabledNames();
}