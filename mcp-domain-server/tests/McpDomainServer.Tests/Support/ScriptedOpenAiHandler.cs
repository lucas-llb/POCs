using System.Net;
using System.Text;
using System.Text.Json;

namespace McpDomainServer.Tests.Support;

public sealed class ScriptedOpenAiHandler(params Func<JsonElement, string>[] steps) : HttpMessageHandler
{
    private readonly Queue<Func<JsonElement, string>> remaining = new(steps);
    public List<JsonElement> Requests { get; } = [];
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
    public bool Cancel { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.Null(request.Headers.Authorization);
        Assert.Equal("/v1/chat/completions", request.RequestUri!.AbsolutePath);
        using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        Requests.Add(json.RootElement.Clone());
        if (Cancel) throw new OperationCanceledException("Scripted timeout");
        Assert.NotEmpty(remaining);
        return new HttpResponseMessage(StatusCode)
        {
            Content = new StringContent(remaining.Dequeue()(json.RootElement), Encoding.UTF8, "application/json"),
        };
    }

    public static string Final(string text) => Envelope(new { role = "assistant", content = text }, "stop");
    public static string Calls(params (string Id, string Name, string Arguments)[] calls) =>
        Envelope(new { role = "assistant", content = (string?)null, tool_calls = calls.Select(c =>
            new { id = c.Id, type = "function", function = new { name = c.Name, arguments = c.Arguments } }) }, "tool_calls");
    public static string Envelope(object message, string finish) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message, finish_reason = finish } } });
    public static JsonElement ToolResult(JsonElement request)
    {
        var content = request.GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString()!;
        using var json = JsonDocument.Parse(content);
        return json.RootElement.Clone();
    }
}
