using Rkd.Scalar.Security.ApiKey;
using Rkd.Scalar.Security.Contracts;
using System.Security.Claims;

namespace OracleGateway.Backend.Infrastructure.Security.Scalar;

public class ApiKeyValidator : ICredentialValidator<ApiKeyCredentials>
{
    private readonly IConfiguration _configuration;

    public ApiKeyValidator(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task<ClaimsIdentity?> ValidateAsync(
        ApiKeyCredentials request,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Validate(request.Key));
    }

    private ClaimsIdentity? Validate(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        var credentials = _configuration
            .GetSection("Credentials")
            .Get<Dictionary<string, string>>();

        if (credentials is null || credentials.Count == 0)
            return null;

        foreach (var credential in credentials)
        {
            if (!string.Equals(
                    credential.Value,
                    key,
                    StringComparison.Ordinal))
            {
                continue;
            }

            var identity = new ClaimsIdentity(
                authenticationType: "ApiKey");

            identity.AddClaim(
                new Claim(ClaimTypes.Name, credential.Key));

            return identity;
        }

        return null;
    }
}