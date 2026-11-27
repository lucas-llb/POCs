using Microsoft.Extensions.Configuration;

namespace OfficeAttendant;

/// <summary>
/// Flat settings read from configuration keys that match the environment variable names.
/// The defaults target the compose topology.
/// </summary>
public sealed class AttendantSettings
{
    [ConfigurationKeyName("LLM_BACKEND")]
    public string LlmBackend { get; set; } = "llamacpp";

    [ConfigurationKeyName("LLM_BASE_URL")]
    public string LlmBaseUrl { get; set; } = "http://llm:8080/v1";

    [ConfigurationKeyName("LLM_MODEL")]
    public string LlmModel { get; set; } = "gemma";

    [ConfigurationKeyName("LLM_TEMPERATURE")]
    public double LlmTemperature { get; set; } = 0.2;

    [ConfigurationKeyName("LLM_MAX_TOKENS")]
    public int LlmMaxTokens { get; set; } = 512;

    [ConfigurationKeyName("LLM_TIMEOUT_S")]
    public double LlmTimeoutS { get; set; } = 120;

    [ConfigurationKeyName("EMBEDDINGS_BACKEND")]
    public string EmbeddingsBackend { get; set; } = "llamacpp";

    [ConfigurationKeyName("EMBEDDINGS_BASE_URL")]
    public string EmbeddingsBaseUrl { get; set; } = "http://embeddings:8080/v1";

    [ConfigurationKeyName("EMBEDDINGS_MODEL")]
    public string EmbeddingsModel { get; set; } = "bge-m3";

    [ConfigurationKeyName("EMBEDDINGS_TIMEOUT_S")]
    public double EmbeddingsTimeoutS { get; set; } = 30;

    /// <summary>Qdrant gRPC address, or ":memory:" for the in-process store.</summary>
    [ConfigurationKeyName("QDRANT_URL")]
    public string QdrantUrl { get; set; } = "http://qdrant:6334";

    [ConfigurationKeyName("QDRANT_COLLECTION")]
    public string QdrantCollection { get; set; } = "office";

    [ConfigurationKeyName("RAG_TOP_K")]
    public int RagTopK { get; set; } = 4;

    [ConfigurationKeyName("RAG_MIN_SCORE")]
    public double RagMinScore { get; set; } = 0.35;

    /// <summary>Relative paths resolve against the application base directory.</summary>
    [ConfigurationKeyName("KNOWLEDGE_PATH")]
    public string KnowledgePath { get; set; } = "knowledge/office.md";

    [ConfigurationKeyName("INGEST_ON_STARTUP")]
    public bool IngestOnStartup { get; set; } = true;

    [ConfigurationKeyName("HISTORY_MAX_MESSAGES")]
    public int HistoryMaxMessages { get; set; } = 6;

    /// <summary>Binds the settings from configuration and rejects unknown backend names.</summary>
    public static AttendantSettings Load(IConfiguration configuration)
    {
        var settings = new AttendantSettings();
        configuration.Bind(settings);

        if (settings.LlmBackend is not ("llamacpp" or "fake"))
        {
            throw new InvalidOperationException($"LLM_BACKEND must be 'llamacpp' or 'fake', got '{settings.LlmBackend}'.");
        }

        if (settings.EmbeddingsBackend is not ("llamacpp" or "fake"))
        {
            throw new InvalidOperationException($"EMBEDDINGS_BACKEND must be 'llamacpp' or 'fake', got '{settings.EmbeddingsBackend}'.");
        }

        return settings;
    }

    public string ResolveKnowledgePath() =>
        Path.IsPathRooted(KnowledgePath) ? KnowledgePath : Path.Combine(AppContext.BaseDirectory, KnowledgePath);
}
