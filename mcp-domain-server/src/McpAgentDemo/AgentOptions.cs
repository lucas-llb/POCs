namespace McpAgentDemo;

public sealed record AgentOptions
{
    public Uri McpUrl { get; init; } = new("http://localhost:8080/mcp");
    public Uri TokenUrl { get; init; } = new("http://localhost:8080/oauth/token");
    public string ClientId { get; init; } = "mcp-demo";
    public string ClientSecret { get; init; } = "dev-client-secret";
    public Uri LlmBaseUrl { get; init; } = new("http://127.0.0.1:8090/v1");
    public string Model { get; init; } = "gemma";
    public int TimeoutSeconds { get; init; } = 120;
    public int MaxToolRounds { get; init; } = 4;
    public int MaxToolCalls => MaxToolRounds * 4;

    public static AgentOptions FromEnvironment(Func<string, string?>? get = null)
    {
        get ??= Environment.GetEnvironmentVariable;
        var defaults = new AgentOptions();
        var options = new AgentOptions
        {
            McpUrl = ReadUri("MCP_URL", defaults.McpUrl),
            TokenUrl = ReadUri("TOKEN_URL", defaults.TokenUrl),
            LlmBaseUrl = ReadUri("LLM_BASE_URL", defaults.LlmBaseUrl),
            ClientId = get("OAUTH_CLIENT_ID") ?? defaults.ClientId,
            ClientSecret = get("OAUTH_CLIENT_SECRET") ?? defaults.ClientSecret,
            Model = get("LLM_MODEL") ?? defaults.Model,
            TimeoutSeconds = ReadNumber("LLM_TIMEOUT_SECONDS", 120, 3600),
            MaxToolRounds = ReadNumber("MAX_TOOL_ROUNDS", 4, 32),
        };
        options.Validate();
        return options;

        Uri ReadUri(string name, Uri fallback)
        {
            var value = get(name);
            if (value is null) return fallback;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !IsHttp(uri))
                throw new ArgumentException($"{name} must be an absolute HTTP(S) URL without credentials or fragments.");
            return uri;
        }
        int ReadNumber(string name, int fallback, int maximum)
        {
            var value = get(name);
            if (value is null) return fallback;
            if (!int.TryParse(value, out var number) || number < 1 || number > maximum)
                throw new ArgumentException($"{name} must be between 1 and {maximum}.");
            return number;
        }
    }

    public void Validate()
    {
        if (!IsHttp(McpUrl) || !IsHttp(TokenUrl) || !IsHttp(LlmBaseUrl))
            throw new ArgumentException("Endpoints must be absolute HTTP(S) URLs without credentials or fragments.");
        if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret) || string.IsNullOrWhiteSpace(Model))
            throw new ArgumentException("Client credentials and model must not be empty.");
        if (TimeoutSeconds is < 1 or > 3600 || MaxToolRounds is < 1 or > 32)
            throw new ArgumentException("Timeout or tool rounds are outside allowed bounds.");
    }

    private static bool IsHttp(Uri uri) => uri.IsAbsoluteUri && uri.Scheme is "http" or "https"
        && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
}
