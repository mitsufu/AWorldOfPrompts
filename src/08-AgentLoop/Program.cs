using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using PromptDemos.Common;

const int maxTurns = 10;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var statutesPath = Path.Combine(
    AppContext.BaseDirectory, "data", "statuts-promptopolis.txt");
var articles = ParseArticles(await File.ReadAllTextAsync(statutesPath));
var tools = CreateTools();

Console.Write("OBJECTIF > ");
var objective = Console.ReadLine();
if (string.IsNullOrWhiteSpace(objective))
{
    objective = "Identifie tous les associés, leur rôle et leur participation, "
        + "puis vérifie que la somme des participations vaut 100 %.";
}

Console.WriteLine("\nL'agent ne reçoit pas les statuts directement.");
Console.WriteLine("Tools disponibles : lister_articles, lire_article, additionner_pourcentages");

object input = objective;
string? previousResponseId = null;

for (var turn = 1; turn <= maxTurns; turn++)
{
    WriteStep($"TOUR {turn} — LLM", ConsoleColor.Cyan);

    var request = new Dictionary<string, object?>
    {
        ["model"] = openAi.Model,
        ["instructions"] = "Tu es un agent chargé d'analyser des statuts de société. "
            + "Tu n'as accès au document que par les tools. Utilise-les pour obtenir "
            + "les faits nécessaires et vérifier les calculs. Réponds en français. "
            + "Ne décris pas ton raisonnement interne ; donne uniquement le résultat vérifié.",
        ["input"] = input,
        ["tools"] = tools,
        ["tool_choice"] = "auto",
        ["parallel_tool_calls"] = false
    };

    if (previousResponseId is not null)
        request["previous_response_id"] = previousResponseId;

    using var response = await openAi.Http.PostAsJsonAsync(
        OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
    var responseJson = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        Console.Error.WriteLine(DemoJson.PrettyPrint(responseJson));
        return;
    }

    var calls = ExtractFunctionCalls(responseJson);
    if (calls.Count == 0)
    {
        WriteStep("RÉPONSE FINALE", ConsoleColor.Green);
        Console.WriteLine(Responses.ExtractOutputText(responseJson)
            ?? "Le modèle n'a produit ni action ni réponse.");
        return;
    }

    var observations = new List<object>();
    foreach (var call in calls)
    {
        WriteStep($"ACTION — {call.Name}", ConsoleColor.Yellow);
        Console.WriteLine(call.Arguments);

        var observation = ExecuteTool(call, articles);

        WriteStep("OBSERVATION", ConsoleColor.Magenta);
        Console.WriteLine(observation);

        observations.Add(new
        {
            type = "function_call_output",
            call_id = call.CallId,
            output = observation
        });
    }

    previousResponseId = ExtractResponseId(responseJson);
    input = observations;
}

Console.Error.WriteLine($"Arrêt de sécurité après {maxTurns} tours sans réponse finale.");

static string ExecuteTool(FunctionCall call, IReadOnlyDictionary<int, Article> articles)
{
    try
    {
        return call.Name switch
        {
            "lister_articles" => JsonSerializer.Serialize(
                articles.Values.Select(article => new { article.Number, article.Title }),
                DemoJson.Default),

            "lire_article" => ReadArticle(call.Arguments, articles),

            "additionner_pourcentages" => AddPercentages(call.Arguments),

            _ => JsonSerializer.Serialize(new { error = "Tool inconnu" }, DemoJson.Default)
        };
    }
    catch (JsonException exception)
    {
        return JsonSerializer.Serialize(new { error = exception.Message }, DemoJson.Default);
    }
}

static string ReadArticle(string json, IReadOnlyDictionary<int, Article> articles)
{
    var arguments = JsonSerializer.Deserialize<ReadArticleArguments>(json, DemoJson.Default);
    if (arguments is null || !articles.TryGetValue(arguments.Number, out var article))
        return JsonSerializer.Serialize(new { error = "Article introuvable" }, DemoJson.Default);

    return JsonSerializer.Serialize(new
    {
        article.Number,
        article.Title,
        article.Content
    }, DemoJson.Default);
}

static string AddPercentages(string json)
{
    var arguments = JsonSerializer.Deserialize<AddArguments>(json, DemoJson.Default);
    if (arguments?.Values is null)
        return JsonSerializer.Serialize(new { error = "Valeurs manquantes" }, DemoJson.Default);

    var total = arguments.Values.Sum();
    return JsonSerializer.Serialize(new { total, equalsOneHundred = total == 100m }, DemoJson.Default);
}

static IReadOnlyDictionary<int, Article> ParseArticles(string document)
{
    var matches = Regex.Matches(
        document,
        @"^Article (?<number>\d+)\s+—\s+(?<title>[^\r\n]+)\s*(?<content>.*?)(?=^Article \d+\s+—|\z)",
        RegexOptions.Multiline | RegexOptions.Singleline);

    return matches.Select(match => new Article(
            int.Parse(match.Groups["number"].Value),
            match.Groups["title"].Value.Trim(),
            match.Groups["content"].Value.Trim()))
        .ToDictionary(article => article.Number);
}

static object[] CreateTools() =>
[
    new
    {
        type = "function",
        name = "lister_articles",
        description = "Liste les numéros et titres des articles disponibles dans les statuts.",
        parameters = new
        {
            type = "object",
            properties = new { },
            required = Array.Empty<string>(),
            additionalProperties = false
        },
        strict = true
    },
    new
    {
        type = "function",
        name = "lire_article",
        description = "Retourne le contenu complet d'un article des statuts à partir de son numéro.",
        parameters = new
        {
            type = "object",
            properties = new
            {
                number = new { type = "integer", description = "Numéro de l'article" }
            },
            required = new[] { "number" },
            additionalProperties = false
        },
        strict = true
    },
    new
    {
        type = "function",
        name = "additionner_pourcentages",
        description = "Additionne une liste de pourcentages et indique si le total vaut exactement 100.",
        parameters = new
        {
            type = "object",
            properties = new
            {
                values = new
                {
                    type = "array",
                    items = new { type = "number" },
                    description = "Pourcentages à additionner"
                }
            },
            required = new[] { "values" },
            additionalProperties = false
        },
        strict = true
    }
];

static List<FunctionCall> ExtractFunctionCalls(string json)
{
    using var document = JsonDocument.Parse(json);
    return document.RootElement.GetProperty("output").EnumerateArray()
        .Where(item => item.GetProperty("type").GetString() == "function_call")
        .Select(item => new FunctionCall(
            item.GetProperty("name").GetString()!,
            item.GetProperty("arguments").GetString()!,
            item.GetProperty("call_id").GetString()!))
        .ToList();
}

static string ExtractResponseId(string json)
{
    using var document = JsonDocument.Parse(json);
    return document.RootElement.GetProperty("id").GetString()!;
}

static void WriteStep(string title, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n=== {title} ===");
    Console.ResetColor();
}

record FunctionCall(string Name, string Arguments, string CallId);
record ReadArticleArguments(int Number);
record AddArguments(List<decimal> Values);
record Article(int Number, string Title, string Content);
