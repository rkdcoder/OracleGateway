using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;
using OracleGateway.Backend.Infrastructure.Configuration;
using OracleGateway.Backend.Infrastructure.Errors;
using OracleGateway.Backend.Infrastructure.Metrics;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Services;

public sealed class OracleConcurrencyLimiter
{
    private readonly SemaphoreSlim _global;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _databases = new(StringComparer.OrdinalIgnoreCase);
    private readonly IOracleConnectionRegistry _registry;
    private readonly OracleGatewayOptions _options;
    private readonly OracleGatewayMetrics _metrics;

    public OracleConcurrencyLimiter(IOptions<OracleGatewayOptions> options, IOracleConnectionRegistry registry, OracleGatewayMetrics metrics)
    {
        _options = options.Value; _registry = registry; _metrics = metrics;
        _global = new SemaphoreSlim(_options.MaxConcurrentRequests, _options.MaxConcurrentRequests);
    }

    public async Task<IAsyncDisposable> AcquireAsync(string database, CancellationToken cancellationToken)
    {
        var normalized = database.Trim().ToUpperInvariant();
        var dbOptions = _registry.GetRequired(normalized);
        var local = _databases.GetOrAdd(normalized, _ => new SemaphoreSlim(dbOptions.MaxConcurrentRequests, dbOptions.MaxConcurrentRequests));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.ConcurrencyAcquireTimeoutSeconds));
        var global = false; var databaseAcquired = false;
        try
        {
            global = await _global.WaitAsync(Timeout.InfiniteTimeSpan, timeout.Token);
            databaseAcquired = await local.WaitAsync(Timeout.InfiniteTimeSpan, timeout.Token);
            _metrics.ActiveChanged(normalized, 1);
            return new Lease(_global, local, () => _metrics.ActiveChanged(normalized, -1));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            if (databaseAcquired) local.Release();
            if (global) _global.Release();
            _metrics.ConcurrencyRejected(normalized);
            throw new GatewayException("ConcurrencyLimitExceeded", "CONCURRENCY_LIMIT_EXCEEDED",
                "Oracle execution capacity is temporarily unavailable.", StatusCodes.Status429TooManyRequests);
        }
        catch
        {
            if (databaseAcquired) local.Release();
            if (global) _global.Release();
            throw;
        }
    }

    private sealed class Lease(SemaphoreSlim global, SemaphoreSlim local, Action released) : IAsyncDisposable
    {
        private int _disposed;
        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) { local.Release(); global.Release(); released(); }
            return ValueTask.CompletedTask;
        }
    }
}
