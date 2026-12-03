using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace McpDomainServer.Auth;

/// <summary>Public development credentials only; this is not a production identity provider.</summary>
public sealed class DemoAuthOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string SigningKey { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string Resource { get; set; } = "";
    public int TokenLifetimeSeconds { get; set; } = 300;

    public Uri MetadataUri => new(new Uri(Resource), "/.well-known/oauth-protected-resource/mcp");
    public SymmetricSecurityKey SecurityKey => new(Encoding.UTF8.GetBytes(SigningKey));

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret) ||
            Encoding.UTF8.GetByteCount(SigningKey) < 32 || TokenLifetimeSeconds is < 1 or > 900 ||
            !Uri.TryCreate(Issuer, UriKind.Absolute, out var issuer) || !issuer.IsLoopback ||
            !Uri.TryCreate(Resource, UriKind.Absolute, out var resource) || !resource.IsLoopback ||
            resource.Scheme is not ("http" or "https") || issuer.Scheme is not ("http" or "https") ||
            resource.AbsolutePath != "/mcp" || resource.Query.Length != 0 || resource.Fragment.Length != 0)
        {
            throw new InvalidOperationException("Auth requires loopback issuer/resource URLs, a 32-byte signing key, credentials, and a 1–900 second lifetime.");
        }
    }
}
