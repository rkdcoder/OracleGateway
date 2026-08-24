using Oracle.ManagedDataAccess.Client;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleConnectionFactory
{
    OracleConnection Create(string logicalDatabase);
}
