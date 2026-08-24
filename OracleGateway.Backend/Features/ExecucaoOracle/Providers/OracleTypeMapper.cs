using System.Data.Common;
using System.Globalization;
using Oracle.ManagedDataAccess.Types;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using Microsoft.Extensions.Options;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Providers;

public sealed class OracleTypeMapper(IOptions<OracleGatewayOptions> options) : IOracleTypeMapper
{
    private readonly OracleGatewayOptions _options = options.Value;

    public IReadOnlyList<OracleColumnDto> GetSchema(DbDataReader reader)
    {
        var schema = reader.GetColumnSchema();
        var columns = new List<OracleColumnDto>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            var item = i < schema.Count ? schema[i] : null;
            var oracleType = reader.GetDataTypeName(i);
            columns.Add(new OracleColumnDto(
                reader.GetName(i), MapContractType(oracleType, item?.NumericPrecision, item?.NumericScale),
                item?.AllowDBNull ?? true, item?.ColumnSize, item?.NumericPrecision, item?.NumericScale, oracleType));
        }
        return columns;
    }

    public object? ReadValue(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var value = reader.GetValue(ordinal);
        return value switch
        {
            OracleString x => x.IsNull ? null : x.Value,
            OracleDecimal x => x.IsNull ? null : NormalizeNumber(x),
            OracleDate x => x.IsNull ? null : x.Value,
            OracleTimeStamp x => x.IsNull ? null : x.Value,
            OracleTimeStampTZ x => x.IsNull ? null : x.ToString(),
            OracleBinary x => x.IsNull ? null : LimitBytes(x.Value),
            OracleClob x => x.IsNull ? null : LimitText(x.Value),
            OracleBlob x => x.IsNull ? null : LimitBytes(x.Value),
            byte[] x => LimitBytes(x),
            DateTimeOffset x => x.ToString("O", CultureInfo.InvariantCulture),
            DateTime x => x.ToString("O", CultureInfo.InvariantCulture),
            decimal or double or float or short or int or long or bool or string => value,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }

    public object? NormalizeValue(object? value, string declaredType, int maxClobBytes, int maxBlobBytes) =>
        value is null or DBNull ? null : value switch
        {
            OracleClob x => x.IsNull ? null : LimitText(x.Value, maxClobBytes),
            OracleBlob x => x.IsNull ? null : LimitBytes(x.Value, maxBlobBytes),
            OracleDecimal x => x.IsNull ? null : NormalizeNumber(x),
            OracleString x => x.IsNull ? null : x.Value,
            OracleDate x => x.IsNull ? null : x.Value.ToString("O", CultureInfo.InvariantCulture),
            byte[] x => LimitBytes(x, maxBlobBytes),
            _ => value
        };

    private static object NormalizeNumber(OracleDecimal number)
    {
        try { return number.Value; }
        catch (OverflowException) { return number.ToString(); }
    }

    private string LimitText(string value) => LimitText(value, _options.MaxClobSizeBytes);
    private static string LimitText(string value, int limit)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(value) > limit)
            throw Limit("CLOB_LIMIT_EXCEEDED", "A CLOB exceeded the configured limit.");
        return value;
    }
    private byte[] LimitBytes(byte[] value) => LimitBytes(value, _options.MaxBlobSizeBytes);
    private static byte[] LimitBytes(byte[] value, int limit)
    {
        if (value.Length > limit) throw Limit("BLOB_LIMIT_EXCEEDED", "A BLOB exceeded the configured limit.");
        return value;
    }

    private static string MapContractType(string oracleType, int? precision, int? scale)
    {
        var type = oracleType.ToUpperInvariant();
        if (type.Contains("CHAR") || type.Contains("CLOB") || type.Contains("XML")) return "String";
        if (type.Contains("RAW") || type.Contains("BLOB")) return "Binary";
        if (type.Contains("TIMESTAMP WITH TIME ZONE")) return "DateTimeOffset";
        if (type.Contains("TIMESTAMP") || type == "DATE") return "DateTime";
        if (type.Contains("BINARY_FLOAT")) return "Single";
        if (type.Contains("BINARY_DOUBLE") || type.Contains("FLOAT")) return "Double";
        if (type.Contains("NUMBER") || type.Contains("DECIMAL"))
        {
            if ((scale ?? 0) == 0 && precision is > 0 and <= 9) return "Int32";
            if ((scale ?? 0) == 0 && precision is > 9 and <= 18) return "Int64";
            return precision is <= 38 ? "Decimal" : "String";
        }
        return "String";
    }

    private static GatewayException Limit(string code, string message) => new("ResponseLimitExceeded", code, message, 413);
}
