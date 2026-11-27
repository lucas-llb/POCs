namespace OfficeAttendant.Tests.Support;

/// <summary>One request seen by <see cref="StubHttpHandler"/>, with its body read as text.</summary>
public sealed record RecordedRequest(HttpMethod Method, Uri Url, string Body);

/// <summary>Answers each request with the responder, which may throw, and records every request.</summary>
public sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    public List<RecordedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body));
        return _responder(request);
    }
}
