using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PromptDemos.Common;

public sealed class OpenAiDemo : IDisposable
{
    public const string ResponsesEndpoint = "https://api.openai.com/v1/responses";
    public const string EmbeddingsEndpoint = "https://api.openai.com/v1/embeddings";

    private OpenAiDemo(string apiKey, string model, string embeddingModel)
    {
        Model = model;
        EmbeddingModel = embeddingModel;
        Http = new HttpClient();
        Http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", apiKey);
    }

    public string Model { get; }
    public string EmbeddingModel { get; }
    public HttpClient Http { get; }

    public static OpenAiDemo? Create()
    {
        DotEnv.Load();

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("La variable OPENAI_API_KEY n'est pas définie.");
            return null;
        }

        var model = Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "gpt-4o-mini";
        var embeddingModel = Environment.GetEnvironmentVariable("OPENAI_EMBEDDING_MODEL")
            ?? "text-embedding-3-small";
        return new OpenAiDemo(apiKey, model, embeddingModel);
    }

    public void Dispose() => Http.Dispose();
}

public static class DemoJson
{
    public static readonly JsonSerializerOptions Default =
        new(JsonSerializerDefaults.Web)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

    public static readonly JsonSerializerOptions Pretty =
        new(JsonSerializerDefaults.Web)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true
        };

    public static string PrettyPrint(string json, bool fullResponse = false)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (fullResponse)
                return JsonSerializer.Serialize(root, Pretty);

            var fields = new Dictionary<string, JsonElement>();
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("output", out var output))
                    fields.Add("output", output);
                if (root.TryGetProperty("tools", out var tools))
                    fields.Add("tools", tools);
            }

            return JsonSerializer.Serialize(fields, Pretty);
        }
        catch (JsonException)
        {
            return json;
        }
    }
}

public static class Responses
{
    public static string? ExtractOutputText(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("output", out var output))
            return null;

        return output
            .EnumerateArray()
            .Where(item => item.TryGetProperty("content", out _))
            .SelectMany(item => item.GetProperty("content").EnumerateArray())
            .Where(part => part.TryGetProperty("type", out var type)
                && type.GetString() == "output_text")
            .Select(part => part.TryGetProperty("text", out var text)
                ? text.GetString()
                : null)
            .FirstOrDefault(text => text is not null);
    }
}
