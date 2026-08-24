using Oracle.ManagedDataAccess.Client;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;

namespace OracleGateway.Backend.Infrastructure.Errors;

public sealed class GatewayException(string type, string code, string safeMessage, int statusCode, Exception? inner = null) : Exception(safeMessage, inner)
{
    public string Type { get; } = type;
    public string Code { get; } = code;
    public string SafeMessage { get; } = safeMessage;
    public int StatusCode { get; } = statusCode;
}

public sealed class OracleExceptionMapper
{
    public OracleErrorDto Map(Exception exception, bool deadlineReached = false, bool requestCancelled = false)
    {
        var ex = Unwrap(exception);
        return ex switch
        {
            GatewayException g => new(g.Type, g.Code, null, g.SafeMessage),
            OperationCanceledException when requestCancelled => new("Cancelled", "REQUEST_CANCELLED", null, "The request was cancelled."),
            OperationCanceledException when deadlineReached => new("Timeout", "EXECUTION_TIMEOUT", null, "Oracle execution exceeded the configured time limit."),
            TimeoutException => new("Timeout", "EXECUTION_TIMEOUT", null, "Oracle execution timed out."),
            OracleException o => new("OracleError", $"ORA-{Math.Abs(o.Number):00000}", o.Number, SanitizeOracleMessage(o.Message, o.Number)),
            _ => new("UnexpectedError", "UNEXPECTED_ERROR", null, "An unexpected error occurred while processing the Oracle request.")
        };
    }

    public int StatusCode(Exception exception)
    {
        var ex = Unwrap(exception);
        return ex switch
        {
            GatewayException g => g.StatusCode,
            OperationCanceledException or TimeoutException => StatusCodes.Status504GatewayTimeout,
            OracleException o when o.Number is 1017 or 12154 or 12514 or 12541 or 12545 => StatusCodes.Status503ServiceUnavailable,
            OracleException => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status500InternalServerError
        };
    }

    private static Exception Unwrap(Exception ex) => ex is AggregateException { InnerExceptions.Count: 1 } a ? a.InnerExceptions[0] : ex;
    private static string SanitizeOracleMessage(string message, int number)
    {
        if (string.IsNullOrWhiteSpace(message)) return $"Oracle returned error ORA-{Math.Abs(number):00000}.";
        var first = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (first.Length > 500) first = first[..500];
        return first;
    }
}
