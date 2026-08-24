using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using OracleGateway.Backend.Features.ExecucaoOracle.V1.Contracts.Requests;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;

namespace OracleGateway.Backend.Features.ExecucaoOracle.V1.Validators;

public sealed partial class OracleRequestValidator(IOptions<OracleGatewayOptions> options)
{
    private readonly OracleGatewayOptions _options = options.Value;

    public void Validate(OracleQueryRequest request) { Common(request); Sql(request.Sql, "query"); if (!QueryStart().IsMatch(request.Sql)) Fail("Query SQL must start with SELECT or WITH."); }
    public void Validate(OracleExecuteRequest request) { Common(request); Sql(request.Sql, "execute"); if (!DmlStart().IsMatch(request.Sql)) Fail("Execute SQL must start with INSERT, UPDATE, DELETE or MERGE."); }
    public void Validate(OracleScalarRequest request) { Common(request); Sql(request.Sql, "scalar"); }
    public void Validate(OracleProcedureRequest request) { Common(request); if (!ProcedureName().IsMatch(request.Procedure ?? string.Empty)) Fail("Invalid Oracle procedure name."); }

    private void Common(OracleRequestBase request)
    {
        if (!LogicalName().IsMatch(request.Database ?? string.Empty)) Fail("Invalid logical database name.");
        if (request.TimeoutSeconds is <= 0 || request.TimeoutSeconds > _options.MaxCommandTimeoutSeconds) Fail($"TimeoutSeconds must be between 1 and {_options.MaxCommandTimeoutSeconds}.");
        if (request.Parameters.Count > _options.MaxParameters) Fail($"At most {_options.MaxParameters} parameters are allowed.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in request.Parameters)
        {
            var name = (p.Name ?? string.Empty).Trim().TrimStart(':');
            if (!ParameterName().IsMatch(name)) Fail($"Invalid parameter name '{name}'.");
            if (!names.Add(name)) Fail($"Duplicate parameter '{name}'.");
            if (p.Size is < 0 || p.Precision is > 38) Fail($"Invalid metadata for parameter '{name}'.");
        }
        if (!string.IsNullOrWhiteSpace(request.CorrelationId) && request.CorrelationId.Length > 100) Fail("CorrelationId is too long.");
    }

    private void Sql(string sql, string operation)
    {
        if (string.IsNullOrWhiteSpace(sql)) Fail($"SQL is required for {operation}.");
        if (sql.Length > _options.MaxSqlLength) Fail($"SQL exceeds {_options.MaxSqlLength} characters.");
        var trimmed = SqlComments().Replace(sql, string.Empty).Trim();
        if (trimmed.Contains(';') && !IsSinglePlSqlBlock(trimmed)) Fail("Multiple SQL statements are not allowed.");
    }

    private static bool IsSinglePlSqlBlock(string value) =>
        (value.StartsWith("BEGIN", StringComparison.OrdinalIgnoreCase) || value.StartsWith("DECLARE", StringComparison.OrdinalIgnoreCase))
        && value.TrimEnd().EndsWith("; END;", StringComparison.OrdinalIgnoreCase);

    private static void Fail(string message) => throw new GatewayException("ValidationError", "INVALID_REQUEST", message, 400);

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant)] private static partial Regex LogicalName();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_$#]{0,127}$", RegexOptions.CultureInvariant)] private static partial Regex ParameterName();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_$#]*(\.[A-Za-z][A-Za-z0-9_$#]*){0,2}$", RegexOptions.CultureInvariant)] private static partial Regex ProcedureName();
    [GeneratedRegex(@"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex QueryStart();
    [GeneratedRegex(@"^\s*(INSERT|UPDATE|DELETE|MERGE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex DmlStart();
    [GeneratedRegex(@"(--[^\r\n]*|/\*.*?\*/)", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex SqlComments();
}
