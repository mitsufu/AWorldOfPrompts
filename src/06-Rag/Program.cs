using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using PromptDemos.Common;

const int retrievedChunkCount = 4;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var statutsPath = Path.Combine(
    AppContext.BaseDirectory, "data", "statuts-promptopolis.txt");
var statuts = await File.ReadAllTextAsync(statutsPath);
var chunks = SplitByArticle(statuts);

WriteStep("1. INDEXATION", ConsoleColor.Magenta);
Console.WriteLine($"{chunks.Count} extraits créés depuis {Path.GetFileName(statutsPath)}");
Console.WriteLine($"Modèle d'embedding : {openAi.EmbeddingModel}");

var chunkVectors = await CreateEmbeddingsAsync(openAi, chunks);
Console.WriteLine($"{chunkVectors.Count} vecteurs de {chunkVectors[0].Length} dimensions reçus");

Console.Write("\n");
var question = ConsoleInput.ReadOrDefault(
    "QUESTION",
    "Qui sont les associés, quels sont leurs rôles et leurs participations ?");

var questionVector = (await CreateEmbeddingsAsync(openAi, [question]))[0];

var retrievedChunks = chunks
    .Select((text, index) => new RetrievedChunk(
        index,
        text,
        CosineSimilarity(questionVector, chunkVectors[index])))
    .OrderByDescending(chunk => chunk.Score)
    .Take(retrievedChunkCount)
    .ToArray();

WriteStep("2. RETRIEVAL — similarité cosinus calculée en C#", ConsoleColor.Yellow);
for (var index = 0; index < retrievedChunks.Length; index++)
{
    var chunk = retrievedChunks[index];
    var title = chunk.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).First();
    Console.WriteLine($"Extrait {index + 1} | score cosinus : {chunk.Score:F3} | {title}");
}

var context = string.Join("\n\n", retrievedChunks.Select((chunk, index) =>
    $"[Extrait {index + 1}]\n{chunk.Text}"));

var augmentedPrompt = $"""
    QUESTION
    {question}

    CONTEXTE RETROUVÉ
    {context}
    """;

WriteStep("3. AUGMENTED PROMPT — seuls les extraits retenus", ConsoleColor.Cyan);
Console.WriteLine($"QUESTION\n{question}\n\nCONTEXTE RETROUVÉ");
for (var index = 0; index < retrievedChunks.Length; index++)
{
    var chunk = retrievedChunks[index];
    Console.WriteLine($"\n[Extrait {index + 1}] — score cosinus : {chunk.Score:F3}");
    Console.WriteLine(chunk.Text);
}

var request = new
{
    model = openAi.Model,
    instructions = "Réponds uniquement avec le contexte fourni. "
        + "Si l'information manque, dis-le. Cite les extraits entre crochets.",
    input = augmentedPrompt
};

using var response = await openAi.Http.PostAsJsonAsync(
    OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
var responseJson = await response.Content.ReadAsStringAsync();

if (!response.IsSuccessStatusCode)
{
    Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
    JsonConsole.WriteLine(DemoJson.PrettyPrint(responseJson), error: true);
    return;
}

WriteStep("4. GENERATION", ConsoleColor.Green);
Console.WriteLine(Responses.ExtractOutputText(responseJson));

WriteStep("REQUÊTE HTTP DE GÉNÉRATION — JSON ENVOYÉ", ConsoleColor.Cyan);
JsonConsole.WriteLine(JsonSerializer.Serialize(request, DemoJson.Pretty));

static List<string> SplitByArticle(string document)
{
    return Regex.Split(document, @"(?=^Article \d+\s+—)", RegexOptions.Multiline)
        .Select(chunk => chunk.Trim())
        .Where(chunk => chunk.Length > 0)
        .ToList();
}

static async Task<List<float[]>> CreateEmbeddingsAsync(
    OpenAiDemo openAi,
    IReadOnlyList<string> inputs)
{
    var request = new
    {
        model = openAi.EmbeddingModel,
        input = inputs,
        encoding_format = "float"
    };

    using var response = await openAi.Http.PostAsJsonAsync(
        OpenAiDemo.EmbeddingsEndpoint, request, DemoJson.Default);
    var json = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
        throw new HttpRequestException(
            $"Embeddings HTTP {(int)response.StatusCode}: {DemoJson.PrettyPrint(json, fullResponse: true)}");

    using var document = JsonDocument.Parse(json);

    return document.RootElement.GetProperty("data").EnumerateArray()
        .OrderBy(item => item.GetProperty("index").GetInt32())
        .Select(item => item.GetProperty("embedding").EnumerateArray()
            .Select(value => value.GetSingle())
            .ToArray())
        .ToList();
}

static double CosineSimilarity(float[] left, float[] right)
{
    double dotProduct = 0;
    double leftNorm = 0;
    double rightNorm = 0;

    for (var index = 0; index < left.Length; index++)
    {
        dotProduct += left[index] * right[index];
        leftNorm += left[index] * left[index];
        rightNorm += right[index] * right[index];
    }

    return dotProduct / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
}

static void WriteStep(string title, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n=== {title} ===");
    Console.ResetColor();
}

record RetrievedChunk(int Index, string Text, double Score);
