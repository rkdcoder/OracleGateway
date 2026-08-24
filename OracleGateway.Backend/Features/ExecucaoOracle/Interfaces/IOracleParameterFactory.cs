using Oracle.ManagedDataAccess.Client;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleParameterFactory
{
    OracleParameter Create(OracleParameterDto parameter, bool allowRefCursor);
    IReadOnlyList<OracleOutputParameterDto> ReadOutputs(OracleParameterCollection parameters);
}