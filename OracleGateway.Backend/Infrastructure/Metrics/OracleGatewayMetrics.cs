using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text;

namespace OracleGateway.Backend.Infrastructure.Metrics;

public sealed class OracleGatewayMetrics
{
    public const string MeterName = "OracleGateway.Backend";
    private readonly Meter _meter = new(MeterName, "1.0.0");
    private readonly Counter<long> _requests; private readonly Counter<long> _errors;
    private readonly Histogram<double> _duration; private readonly Counter<long> _rowsReturned;
    private readonly Counter<long> _rowsAffected; private readonly Counter<long> _bytes;
    private readonly UpDownCounter<long> _active; private readonly Counter<long> _rejected;
    private readonly ConcurrentDictionary<string, Aggregate> _aggregates = new(StringComparer.Ordinal);

    public OracleGatewayMetrics()
    {
        _requests = _meter.CreateCounter<long>("oracle_gateway_requests_total");
        _errors = _meter.CreateCounter<long>("oracle_gateway_errors_total");
        _duration = _meter.CreateHistogram<double>("oracle_gateway_duration_ms", "ms");
        _rowsReturned = _meter.CreateCounter<long>("oracle_gateway_rows_returned");
        _rowsAffected = _meter.CreateCounter<long>("oracle_gateway_rows_affected");
        _bytes = _meter.CreateCounter<long>("oracle_gateway_response_bytes");
        _active = _meter.CreateUpDownCounter<long>("oracle_gateway_active_requests");
        _rejected = _meter.CreateCounter<long>("oracle_gateway_concurrency_rejected_total");
    }

    public void Completed(string db, string operation, double durationMs, long? rowsReturned = null, long? rowsAffected = null, long? responseBytes = null)
    {
        var tags = Tags(db, operation); _requests.Add(1, tags); _duration.Record(durationMs, tags);
        if (rowsReturned is not null) _rowsReturned.Add(rowsReturned.Value, tags);
        if (rowsAffected is not null) _rowsAffected.Add(rowsAffected.Value, tags);
        if (responseBytes is not null) _bytes.Add(responseBytes.Value, tags);
        var a = _aggregates.GetOrAdd(Key(db, operation), _ => new());
        Interlocked.Increment(ref a.Requests); Interlocked.Add(ref a.DurationMicroseconds, (long)(durationMs * 1000));
        if (rowsReturned is not null) Interlocked.Add(ref a.RowsReturned, rowsReturned.Value);
        if (rowsAffected is not null) Interlocked.Add(ref a.RowsAffected, rowsAffected.Value);
        if (responseBytes is not null) Interlocked.Add(ref a.ResponseBytes, responseBytes.Value);
    }
    public void Failed(string db, string operation, Exception exception)
    {
        var tags = Tags(db, operation); _requests.Add(1, tags); _errors.Add(1, tags);
        var a = _aggregates.GetOrAdd(Key(db, operation), _ => new()); Interlocked.Increment(ref a.Requests); Interlocked.Increment(ref a.Errors);
    }
    public void ActiveChanged(string db, long delta) { _active.Add(delta, new KeyValuePair<string, object?>("database", db)); var a=_aggregates.GetOrAdd(Key(db,"all"),_=>new()); Interlocked.Add(ref a.Active,delta); }
    public void ConcurrencyRejected(string db) { _rejected.Add(1,new KeyValuePair<string,object?>("database",db)); var a=_aggregates.GetOrAdd(Key(db,"all"),_=>new()); Interlocked.Increment(ref a.Rejected); }

    public string RenderPrometheus()
    {
        var b = new StringBuilder();
        foreach (var pair in _aggregates.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var parts=pair.Key.Split('|',2); var labels=$"database=\"{Escape(parts[0])}\",operation=\"{Escape(parts[1])}\""; var a=pair.Value;
            Line(b,"oracle_gateway_requests_total",labels,Volatile.Read(ref a.Requests)); Line(b,"oracle_gateway_errors_total",labels,Volatile.Read(ref a.Errors));
            Line(b,"oracle_gateway_duration_ms_sum",labels,Volatile.Read(ref a.DurationMicroseconds)/1000d); Line(b,"oracle_gateway_rows_returned",labels,Volatile.Read(ref a.RowsReturned));
            Line(b,"oracle_gateway_rows_affected",labels,Volatile.Read(ref a.RowsAffected)); Line(b,"oracle_gateway_response_bytes",labels,Volatile.Read(ref a.ResponseBytes));
            Line(b,"oracle_gateway_active_requests",labels,Volatile.Read(ref a.Active)); Line(b,"oracle_gateway_concurrency_rejected_total",labels,Volatile.Read(ref a.Rejected));
        }
        return b.ToString();
    }
    private static KeyValuePair<string,object?>[] Tags(string db,string op)=>[new("database",db),new("operation",op)];
    private static string Key(string db,string op)=>db+"|"+op;
    private static string Escape(string value)=>value.Replace("\\","\\\\").Replace("\"","\\\"");
    private static void Line(StringBuilder b,string name,string labels,double value)=>b.Append(name).Append('{').Append(labels).Append("} ").AppendLine(value.ToString(CultureInfo.InvariantCulture));
    private sealed class Aggregate { public long Requests,Errors,DurationMicroseconds,RowsReturned,RowsAffected,ResponseBytes,Active,Rejected; }
}
