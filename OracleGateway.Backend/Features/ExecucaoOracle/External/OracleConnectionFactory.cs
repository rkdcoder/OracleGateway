using Oracle.ManagedDataAccess.Client;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

namespace OracleGateway.Backend.Features.ExecucaoOracle.External;

public sealed class OracleConnectionFactory(IOracleConnectionRegistry registry) : IOracleConnectionFactory
{
    public OracleConnection Create(string logicalDatabase) => new(registry.GetRequired(logicalDatabase).ConnectionString);
}
