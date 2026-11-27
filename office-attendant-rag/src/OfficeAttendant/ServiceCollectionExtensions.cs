using Qdrant.Client;

namespace OfficeAttendant;

public static class ServiceCollectionExtensions
{
    private const string LlmClientName = "llm";
    private const string EmbeddingsClientName = "embeddings";
    private const string InMemoryQdrantUrl = ":memory:";

    /// <summary>
    /// Registers the settings, the backends chosen by them, the <see cref="Attendant"/> and the startup ingestion.
    /// Settings are read from <see cref="IConfiguration"/> on first use, not while the services are being registered,
    /// so configuration added after this call (for example by a test host) still applies.
    /// </summary>
    public static IServiceCollection AddOfficeAttendant(this IServiceCollection services)
    {
        services.AddSingleton(provider => AttendantSettings.Load(provider.GetRequiredService<IConfiguration>()));

        AddBackendHttpClient(services, LlmClientName, settings => settings.LlmTimeoutS);
        AddBackendHttpClient(services, EmbeddingsClientName, settings => settings.EmbeddingsTimeoutS);

        // The container owns the client and disposes it on shutdown. It is only created for a real Qdrant URL.
        services.AddSingleton(provider => QdrantVectorStore.CreateClient(provider.GetRequiredService<AttendantSettings>().QdrantUrl));

        services.AddSingleton<IEmbedder>(provider =>
        {
            var settings = provider.GetRequiredService<AttendantSettings>();
            if (settings.EmbeddingsBackend == "fake")
            {
                return new HashingEmbedder();
            }

            return new LlamaCppEmbedder(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(EmbeddingsClientName),
                settings.EmbeddingsBaseUrl,
                settings.EmbeddingsModel,
                provider.GetRequiredService<ILogger<LlamaCppEmbedder>>());
        });

        services.AddSingleton<IChatClient>(provider =>
        {
            var settings = provider.GetRequiredService<AttendantSettings>();
            if (settings.LlmBackend == "fake")
            {
                return new FakeChatClient();
            }

            return new LlamaCppChatClient(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(LlmClientName),
                settings.LlmBaseUrl,
                settings.LlmModel,
                settings.LlmTemperature,
                settings.LlmMaxTokens,
                provider.GetRequiredService<ILogger<LlamaCppChatClient>>());
        });

        services.AddSingleton<IVectorStore>(provider =>
        {
            var settings = provider.GetRequiredService<AttendantSettings>();
            return settings.QdrantUrl == InMemoryQdrantUrl
                ? new InMemoryVectorStore(settings.QdrantCollection)
                : new QdrantVectorStore(provider.GetRequiredService<QdrantClient>(), settings.QdrantCollection);
        });

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<AttendantSettings>();
            return new Attendant(
                provider.GetRequiredService<IEmbedder>(),
                provider.GetRequiredService<IVectorStore>(),
                provider.GetRequiredService<IChatClient>(),
                settings.RagTopK,
                settings.RagMinScore,
                settings.HistoryMaxMessages);
        });

        services.AddHostedService<StartupIngestion>();
        return services;
    }

    /// <summary>
    /// A named client whose timeout comes from the settings. The singletons keep their client for the whole run,
    /// so connections are recycled by the handler instead of by the factory, which keeps DNS lookups fresh.
    /// </summary>
    private static void AddBackendHttpClient(IServiceCollection services, string name, Func<AttendantSettings, double> timeoutSeconds) =>
        services
            .AddHttpClient(name, (provider, http) =>
                http.Timeout = TimeSpan.FromSeconds(timeoutSeconds(provider.GetRequiredService<AttendantSettings>())))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
}

/// <summary>
/// Ingests the knowledge file before the server starts listening, when INGEST_ON_STARTUP is set.
/// The embeddings server and Qdrant may still be warming up, so the ingestion is retried.
/// </summary>
public sealed class StartupIngestion : IHostedService
{
    private readonly AttendantSettings _settings;
    private readonly IVectorStore _store;
    private readonly IEmbedder _embedder;
    private readonly ILogger<StartupIngestion> _logger;

    public StartupIngestion(AttendantSettings settings, IVectorStore store, IEmbedder embedder, ILogger<StartupIngestion> logger)
    {
        _settings = settings;
        _store = store;
        _embedder = embedder;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_settings.IngestOnStartup)
        {
            return;
        }

        var path = _settings.ResolveKnowledgePath();
        var count = await Ingestion.IngestWithRetriesAsync(_store, _embedder, path, logger: _logger, cancellationToken: cancellationToken);
        _logger.LogInformation("Ingested {Count} chunks from {Path}.", count, path);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
