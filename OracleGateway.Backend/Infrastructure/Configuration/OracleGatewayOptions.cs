using System.ComponentModel.DataAnnotations;

namespace OracleGateway.Backend.Infrastructure.Configuration;

public sealed class OracleGatewayOptions
{
    public const string SectionName = "OracleGateway";
    [Range(1, 3600)] public int DefaultCommandTimeoutSeconds { get; init; } = 60;
    [Range(1, 3600)] public int MaxCommandTimeoutSeconds { get; init; } = 120;
    [Range(1, 3600)] public int MaxExecutionTimeSeconds { get; init; } = 130;
    [Range(1, int.MaxValue)] public int MaxResponseRows { get; init; } = 100_000;
    [Range(1024, long.MaxValue)] public long MaxResponseBytes { get; init; } = 100 * 1024 * 1024;
    [Range(256, int.MaxValue)] public int MaxRowBytes { get; init; } = 1024 * 1024;
    [Range(1, int.MaxValue)] public int MaxClobSizeBytes { get; init; } = 1024 * 1024;
    [Range(1, int.MaxValue)] public int MaxBlobSizeBytes { get; init; } = 1024 * 1024;
    [Range(1, int.MaxValue)] public int MaxRequestBodyBytes { get; init; } = 1024 * 1024;
    [Range(1, int.MaxValue)] public int MaxConcurrentRequests { get; init; } = 100;
    [Range(1, 300)] public int ConcurrencyAcquireTimeoutSeconds { get; init; } = 5;
    [Range(1, 1_000_000)] public int MaxSqlLength { get; init; } = 100_000;
    [Range(1, 1000)] public int MaxParameters { get; init; } = 100;
}

public sealed class OracleConnectionOptions
{
    [Required] public string ConnectionString { get; init; } = string.Empty;
    [Range(1, int.MaxValue)] public int MaxConcurrentRequests { get; init; } = 10;
    public bool Enabled { get; init; } = true;
}

public sealed class OracleAuthorizationOptions
{
    public bool DenyWhenCallerIsNotConfigured { get; init; } = true;
    public Dictionary<string, string[]> Callers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
