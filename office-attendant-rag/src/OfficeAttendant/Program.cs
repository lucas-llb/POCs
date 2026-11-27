using OfficeAttendant;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOfficeAttendant();

// Malformed JSON is answered with a plain 400 instead of an exception.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

var app = builder.Build();

// A failing backend is reported as 503 without exposing its details.
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
    }
    catch (Exception exception) when ((exception is LlmException or EmbeddingException or VectorStoreException) && !context.Response.HasStarted)
    {
        app.Logger.LogWarning(exception, "Backend unavailable on {Path}.", context.Request.Path);
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(UnavailableResponse.Default);
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", async (IVectorStore store, CancellationToken cancellationToken) =>
    Results.Ok(new { status = "ok", chunks = await store.CountAsync(cancellationToken) }));

app.MapPost("/api/chat", async (ChatRequest? request, Attendant attendant, CancellationToken cancellationToken) =>
{
    var errors = ChatRequestValidator.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var history = request!.History?.Select(item => new ChatMessage(item.Role!, item.Content!)).ToList();
    var result = await attendant.AnswerAsync(request.Message!.Trim(), history, cancellationToken);
    var sources = result.Sources.Select(source => new SourceDto(source.Title, source.Score)).ToList();
    return Results.Ok(new ChatResponse(result.Answer, sources));
});

app.MapPost("/api/ingest", async (IVectorStore store, IEmbedder embedder, AttendantSettings settings, CancellationToken cancellationToken) =>
    Results.Ok(new { chunks = await Ingestion.IngestAsync(store, embedder, settings.ResolveKnowledgePath(), cancellationToken) }));

app.Run();
