using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using System.Data.Common;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

public interface IOracleTypeMapper
{
    IReadOnlyList<OracleColumnDto> GetSchema(DbDataReader reader);
    object? ReadValue(DbDataReader reader, int ordinal);
    object? NormalizeValue(object? value, string declaredType, int maxClobBytes, int maxBlobBytes);
}