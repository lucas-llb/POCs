namespace McpAgentDemo;

public static class AgentProgram
{
    public static async Task<int> Main()
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        try
        {
            var options = AgentOptions.FromEnvironment();
            using var token = new HttpClient { Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds) };
            using var mcp = new HttpClient { Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds) };
            using var llm = new HttpClient { Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds) };
            await using var bridge = new McpToolBridge(options, token, mcp);
            var loop = new AgentLoop(options, new OpenAiChatClient(options, llm), bridge);
            var result = await new DemoRunner(bridge, loop).RunAsync(Console.Out, cancellation.Token);
            return result.ExitCode;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine(ex is ArgumentException ? "Invalid agent configuration." :
                ex is OperationCanceledException ? "Agent cancelled or timed out." :
                $"Agent startup/oracle failure ({ex.GetType().Name}). Verify MCP/OAuth and LLM endpoints.");
            return 1;
        }
    }
}
