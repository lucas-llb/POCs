using System.Text.Json;

namespace McpDomainServer.Auth;

/// <summary>Only promotes a reader's named write denial to HTTP 403, before MCP starts streaming.</summary>
public sealed class WriteScopeMiddleware(RequestDelegate next)
{
    private const int MaximumBodyBytes = 64 * 1024;

    public async Task InvokeAsync(HttpContext context, DemoAuthOptions auth)
    {
        if (context.Request.Path.Equals("/mcp", StringComparison.OrdinalIgnoreCase) &&
            HttpMethods.IsPost(context.Request.Method) && context.User.Identity?.IsAuthenticated == true &&
            !DemoAuthentication.HasScope(context.User, DemoAuthentication.WriteScope))
        {
            var request = context.Request;
            request.EnableBuffering(bufferThreshold: MaximumBodyBytes + 1, bufferLimit: MaximumBodyBytes + 1);
            try
            {
                // Read at most one byte beyond the budget, including when Content-Length is absent.
                var bytes = new byte[MaximumBodyBytes + 1];
                var length = 0;
                while (length < bytes.Length)
                {
                    var read = await request.Body.ReadAsync(bytes.AsMemory(length), context.RequestAborted);
                    if (read == 0) break;
                    length += read;
                }
                if (length > MaximumBodyBytes)
                {
                    context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                    return;
                }
                if (IsCreateOrder(bytes.AsMemory(0, length)))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.Headers.WWWAuthenticate =
                        $"Bearer error=\"insufficient_scope\", scope=\"{DemoAuthentication.WriteScope}\", resource_metadata=\"{auth.MetadataUri}\"";
                    return;
                }
            }
            finally
            {
                request.Body.Position = 0;
            }
        }
        await next(context);
    }

    private static bool IsCreateOrder(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("method", out var method) && method.ValueKind == JsonValueKind.String &&
                method.ValueEquals("tools/call") &&
                root.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object &&
                parameters.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                name.ValueEquals("create_order");
        }
        catch (JsonException)
        {
            // Invalid protocol input belongs to the MCP dispatcher, not this authorization preflight.
            return false;
        }
    }
}
