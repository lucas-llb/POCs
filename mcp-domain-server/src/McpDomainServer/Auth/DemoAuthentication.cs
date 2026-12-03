using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.AspNetCore.Authentication;

namespace McpDomainServer.Auth;

public static class DemoAuthentication
{
    public const string ReadPolicy = "DomainRead";
    public const string WritePolicy = "DomainWrite";
    public const string ReadScope = "domain:read";
    public const string WriteScope = "domain:write";

    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope").Any(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(scope, StringComparer.Ordinal));

    public static IServiceCollection AddDemoAuthentication(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IConfiguration>().GetSection("Auth").Get<DemoAuthOptions>()
                ?? throw new InvalidOperationException("Missing Auth configuration.");
            options.Validate();
            return options;
        });
        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
        }).AddJwtBearer().AddMcp();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<DemoAuthOptions>((options, auth) =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = auth.SecurityKey,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateIssuer = true,
                    ValidIssuer = auth.Issuer,
                    ValidateAudience = true,
                    ValidAudience = auth.Resource,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.Zero,
                };
            });
        services.AddOptions<McpAuthenticationOptions>(McpAuthenticationDefaults.AuthenticationScheme)
            .Configure<DemoAuthOptions>((options, auth) =>
            {
                options.ResourceMetadataUri = auth.MetadataUri;
                options.ResourceMetadata = new()
                {
                    Resource = auth.Resource,
                    AuthorizationServers = { auth.Issuer },
                    ScopesSupported = [ReadScope, WriteScope],
                    BearerMethodsSupported = ["header"],
                };
            });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(ReadPolicy, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasScope(context.User, ReadScope)));
            options.AddPolicy(WritePolicy, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasScope(context.User, WriteScope)));
        });
        return services;
    }
}
