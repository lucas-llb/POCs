using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OfficeAttendant.Tests.Support;

namespace OfficeAttendant.Tests;

public sealed class LlamaCppChatClientTests
{
    [Fact]
    public async Task PostsExactChatPayloadAndTrimsTheReply()
    {
        var handler = new StubHttpHandler(_ => Json(ChatReply("  We are open Monday to Friday.\n")));
        var client = CreateClient(handler, "http://llm:8080/v1/");
        var messages = new[]
        {
            new ChatMessage("system", "You are a receptionist."),
            new ChatMessage("user", "What are the hours?"),
        };

        var reply = await client.CompleteAsync(messages);

        Assert.Equal("We are open Monday to Friday.", reply);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://llm:8080/v1/chat/completions", request.Url.ToString());

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal(["model", "messages", "temperature", "max_tokens"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("gemma", root.GetProperty("model").GetString());
        Assert.Equal(0.2, root.GetProperty("temperature").GetDouble());
        Assert.Equal(512, root.GetProperty("max_tokens").GetInt32());

        var sent = root.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(2, sent.Count);
        Assert.All(sent, m => Assert.Equal(["role", "content"], m.EnumerateObject().Select(p => p.Name)));
        Assert.Equal("system", sent[0].GetProperty("role").GetString());
        Assert.Equal("What are the hours?", sent[1].GetProperty("content").GetString());
    }

    [Theory]
    [InlineData("http-500")]
    [InlineData("connection-failure")]
    public async Task BackendFailuresRaiseLlmException(string failure)
    {
        var handler = new StubHttpHandler(_ => failure == "http-500"
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") }
            : throw new HttpRequestException("connection refused"));
        var client = CreateClient(handler, "http://llm:8080/v1");

        await Assert.ThrowsAsync<LlmException>(() => client.CompleteAsync([new ChatMessage("user", "Hello")]));
    }

    [Fact]
    public async Task ThoughtChannelContentReturnsEmptyReply()
    {
        var handler = new StubHttpHandler(_ => Json(ChatReply("<|channel>thought\n...<channel|>From 8am to 6pm.")));
        var client = CreateClient(handler, "http://llm:8080/v1");

        var reply = await client.CompleteAsync([new ChatMessage("user", "Hello")]);

        Assert.Equal(string.Empty, reply);
    }

    private static LlamaCppChatClient CreateClient(StubHttpHandler handler, string baseUrl) =>
        new(new HttpClient(handler), baseUrl, "gemma", 0.2, 512, NullLogger<LlamaCppChatClient>.Instance);

    private static string ChatReply(string content) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message = new { content }, finish_reason = "stop" } } });

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
