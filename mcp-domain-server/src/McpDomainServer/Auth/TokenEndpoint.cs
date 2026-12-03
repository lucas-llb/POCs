using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace McpDomainServer.Auth;

public static class TokenEndpoint
{
    public static async Task<IResult> HandleAsync(HttpContext context, DemoAuthOptions auth)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        if (!context.Request.HasFormContentType)
            return Error("invalid_request");
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        if (!EqualsSecret(form["client_id"].ToString(), auth.ClientId) ||
            !EqualsSecret(form["client_secret"].ToString(), auth.ClientSecret))
        {
            context.Response.Headers.WWWAuthenticate = "Basic realm=\"mcp-demo\"";
            return Error("invalid_client", StatusCodes.Status401Unauthorized);
        }
        if (form["grant_type"] != "client_credentials")
            return Error("unsupported_grant_type");
        var requested = form.ContainsKey("scope") ? form["scope"].ToString() : DemoAuthentication.ReadScope;
        var scopes = requested.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        if (scopes.Any(scope => scope is not (DemoAuthentication.ReadScope or DemoAuthentication.WriteScope)))
            return Error("invalid_scope");
        var scopeValue = string.Join(' ', scopes);
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: auth.Issuer, audience: auth.Resource,
            claims: [new Claim("sub", auth.ClientId), new Claim("scope", scopeValue)],
            notBefore: now, expires: now.AddSeconds(auth.TokenLifetimeSeconds),
            signingCredentials: new SigningCredentials(auth.SecurityKey, SecurityAlgorithms.HmacSha256));
        return Results.Json(new
        {
            access_token = new JwtSecurityTokenHandler().WriteToken(token),
            token_type = "Bearer",
            expires_in = auth.TokenLifetimeSeconds,
            scope = scopeValue,
        });
    }

    private static bool EqualsSecret(string supplied, string expected) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    private static IResult Error(string error, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new { error }, statusCode: status);
}
