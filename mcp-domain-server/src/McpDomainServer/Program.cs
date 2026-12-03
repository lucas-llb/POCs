using McpDomainServer.Auth;
using McpDomainServer.Domain;
using McpDomainServer.Tools;
using ModelContextProtocol.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null && builder.Configuration["HTTP_PORTS"] is null)
    builder.WebHost.UseUrls("http://localhost:8080");

builder.Services.AddDemoAuthentication();
builder.Services.AddSingleton<DomainStore>();
builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
    .WithTools<DomainTools>()
    .AddAuthorizationFilters();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<WriteScopeMiddleware>();
app.MapGet("/health", () => Results.Json(new { status = "ok" })).AllowAnonymous();
app.MapPost("/oauth/token", TokenEndpoint.HandleAsync).AllowAnonymous();
app.MapMcp("/mcp").RequireAuthorization(DemoAuthentication.ReadPolicy);
app.Run();

public partial class Program;
