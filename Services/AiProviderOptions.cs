namespace SchoolManagement.Services;

public static class AiProviderOptions
{
    private const string DefaultGroqModel = "openai/gpt-oss-20b";

    public static string? GroqApiKey(IConfiguration configuration) =>
        First(configuration["Groq:ApiKey"], configuration["GROQ_API_KEY"]);

    public static string? OpenAiApiKey(IConfiguration configuration) =>
        First(configuration["OpenAI:ApiKey"], configuration["OPENAI_API_KEY"]);

    public static string? ChatApiKey(IConfiguration configuration) =>
        GroqApiKey(configuration) ?? OpenAiApiKey(configuration);

    public static string ChatProvider(IConfiguration configuration) =>
        GroqApiKey(configuration) is not null ? "Groq" : "OpenAI-compatible";

    public static string ChatModel(IConfiguration configuration) =>
        First(configuration["Groq:ChatModel"], configuration["OpenAI:ChatModel"])
        ?? DefaultGroqModel;

    public static string ChatBaseUrl(IConfiguration configuration) =>
        (GroqApiKey(configuration) is not null
            ? configuration["Groq:BaseUrl"] ?? "https://api.groq.com/openai/v1"
            : configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1").TrimEnd('/');

    public static string EmbeddingBaseUrl(IConfiguration configuration) =>
        (configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1").TrimEnd('/');

    public static string EmbeddingModel(IConfiguration configuration) =>
        configuration["OpenAI:EmbeddingModel"] ?? "text-embedding-3-small";

    public static bool IsChatConfigured(IConfiguration configuration) => ChatApiKey(configuration) is not null;

    private static string? First(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
