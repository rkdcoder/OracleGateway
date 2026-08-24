using System.Data;
using System.Globalization;
using System.Text.Json;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using Microsoft.Extensions.Options;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Providers;

public sealed class OracleParameterFactory(IOptions<OracleGatewayOptions> options) : IOracleParameterFactory
{
    private readonly OracleGatewayOptions _limits = options.Value;

    public OracleParameter Create(OracleParameterDto dto, bool allowRefCursor)
    {
        var name = dto.Name.Trim().TrimStart(':');
        if (string.IsNullOrWhiteSpace(name)) throw Validation("Parameter name is required.");
        var type = ParseType(dto.Type, allowRefCursor);
        var direction = ParseDirection(dto.Direction);
        if (type == OracleDbType.RefCursor && direction == ParameterDirection.Input)
            throw Validation("RefCursor must be an output parameter.");

        var p = new OracleParameter(name, type) { Direction = direction };
        if (dto.Size is > 0) p.Size = dto.Size.Value;
        if (dto.Precision is not null) p.Precision = dto.Precision.Value;
        if (dto.Scale is not null) p.Scale = dto.Scale.Value;
        if (direction is ParameterDirection.Input or ParameterDirection.InputOutput)
            p.Value = ConvertInput(dto.Value, type);
        return p;
    }

    public IReadOnlyList<OracleOutputParameterDto> ReadOutputs(OracleParameterCollection parameters)
    {
        var output = new List<OracleOutputParameterDto>();
        foreach (OracleParameter p in parameters)
        {
            if (p.Direction == ParameterDirection.Input || p.OracleDbType == OracleDbType.RefCursor) continue;
            output.Add(new OracleOutputParameterDto(p.ParameterName, p.OracleDbType.ToString(), NormalizeOutput(p.Value)));
        }
        return output;
    }

    private object ConvertInput(JsonElement? input, OracleDbType type)
    {
        if (input is null || input.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return DBNull.Value;
        var value = input.Value;
        try
        {
            return type switch
            {
                OracleDbType.Varchar2 or OracleDbType.NVarchar2 or OracleDbType.Char or OracleDbType.NChar or OracleDbType.Clob => value.GetString() ?? (object)DBNull.Value,
                OracleDbType.Int16 => value.GetInt16(),
                OracleDbType.Int32 => value.GetInt32(),
                OracleDbType.Int64 => value.GetInt64(),
                OracleDbType.Decimal => value.GetDecimal(),
                OracleDbType.Double => value.GetDouble(),
                OracleDbType.Date or OracleDbType.TimeStamp => DateTime.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                OracleDbType.TimeStampTZ => DateTimeOffset.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                OracleDbType.Raw or OracleDbType.Blob => Convert.FromBase64String(value.GetString()!),
                OracleDbType.Boolean => value.GetBoolean(),
                _ => throw Validation($"Input is not supported for type '{type}'.")
            };
        }
        catch (GatewayException) { throw; }
        catch (Exception) { throw Validation($"Invalid value for parameter '{type}'."); }
    }

    private object? NormalizeOutput(object? value)
    {
        if (value is null or DBNull) return null;
        return value switch
        {
            OracleString x => x.IsNull ? null : x.Value,
            OracleDecimal x => x.IsNull ? null : x.ToString(),
            OracleDate x => x.IsNull ? null : x.Value,
            OracleTimeStamp x => x.IsNull ? null : x.Value,
            OracleTimeStampTZ x => x.IsNull ? null : x.ToString(),
            OracleBinary x => x.IsNull ? null : CheckBinary(x.Value),
            OracleClob x => x.IsNull ? null : CheckText(x.Value),
            OracleBlob x => x.IsNull ? null : CheckBinary(x.Value),
            byte[] x => CheckBinary(x),
            _ => value
        };
    }

    private string CheckText(string value)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(value) > _limits.MaxClobSizeBytes)
            throw new GatewayException("ResponseLimitExceeded", "CLOB_LIMIT_EXCEEDED", "A CLOB exceeded the configured limit.", 413);
        return value;
    }
    private byte[] CheckBinary(byte[] value)
    {
        if (value.Length > _limits.MaxBlobSizeBytes)
            throw new GatewayException("ResponseLimitExceeded", "BLOB_LIMIT_EXCEEDED", "A BLOB exceeded the configured limit.", 413);
        return value;
    }

    private static OracleDbType ParseType(string value, bool allowRefCursor) => value.Trim().ToUpperInvariant() switch
    {
        "STRING" => OracleDbType.NVarchar2,
        "INT16" => OracleDbType.Int16,
        "INT32" => OracleDbType.Int32,
        "INT64" => OracleDbType.Int64,
        "DECIMAL" => OracleDbType.Decimal,
        "DOUBLE" => OracleDbType.Double,
        "DATE" or "DATETIME" => OracleDbType.Date,
        "TIMESTAMP" => OracleDbType.TimeStamp,
        "TIMESTAMPWITHTIMEZONE" => OracleDbType.TimeStampTZ,
        "BOOLEAN" => OracleDbType.Boolean,
        "BINARY" or "GUID" => OracleDbType.Raw,
        "CLOB" => OracleDbType.Clob,
        "BLOB" => OracleDbType.Blob,
        "REFCURSOR" when allowRefCursor => OracleDbType.RefCursor,
        _ => throw Validation($"Unsupported Oracle parameter type '{value}'.")
    };

    private static ParameterDirection ParseDirection(string value) => value.Trim().ToUpperInvariant() switch
    {
        "INPUT" => ParameterDirection.Input,
        "OUTPUT" => ParameterDirection.Output,
        "INPUTOUTPUT" or "INOUT" => ParameterDirection.InputOutput,
        "RETURNVALUE" => ParameterDirection.ReturnValue,
        _ => throw Validation($"Unsupported parameter direction '{value}'.")
    };

    private static GatewayException Validation(string message) => new("ValidationError", "INVALID_PARAMETER", message, 400);
}
