using System.Net.Http.Json;
using System.Text.Json;
using PromptDemos.Common;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var registryPath = Path.Combine(
    AppContext.BaseDirectory, "data", "registre-associes.json");

var tool = new
{
    type = "function",
    name = "rechercher_associe",
    description = "Recherche un associé de Promptopolis dans le registre local par son nom.",
    parameters = new
    {
        type = "object",
        properties = new
        {
            nom = new
            {
                type = "string",
                description = "Nom complet de la personne ou dénomination de la société"
            }
        },
        required = new[] { "nom" },
        additionalProperties = false
    },
    strict = true
};

const string defaultUserText = "Quelle est la participation de Nova Ventures ?";
const int maxToolCalls = 5;
var history = new List<object>();

Console.WriteLine("Conversation avec tool calling — /reset pour oublier, /exit pour quitter.");
Console.WriteLine("Commencez par un bonjour, puis appuyez sur Entrée pour essayer l'outil.");

while (true)
{
    Console.Write($"\nUSER (default: {defaultUserText}) > ");
    var userText = Console.ReadLine();
    if (userText is null || userText.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        break;

    if (userText.Equals("/reset", StringComparison.OrdinalIgnoreCase))
    {
        history.Clear();
        Console.WriteLine("Mémoire effacée.");
        continue;
    }

    var input = new List<object>(history)
    {
        new { role = "user", content = string.IsNullOrWhiteSpace(userText) ? defaultUserText : userText }
    };

    for (var toolCalls = 0; toolCalls <= maxToolCalls; toolCalls++)
    {
        var request = new Dictionary<string, object>
        {
            ["model"] = openAi.Model,
            ["instructions"] = "Réponds en français. Discute normalement avec l'utilisateur. "
                + "Consulte le registre uniquement si la demande nécessite d'y vérifier "
                + "une information sur un associé de Promptopolis.",
            ["input"] = input,
            ["tools"] = new[] { tool },
            ["tool_choice"] = "auto",
            ["parallel_tool_calls"] = false
        };

        WriteBoundary("CLIENT → LLM", ConsoleColor.Cyan);
        JsonConsole.WriteLine(JsonSerializer.Serialize(request, DemoJson.Pretty));

        using var response = await openAi.Http.PostAsJsonAsync(
            OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
        var responseJson = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            WriteHttpError(response, responseJson);
            break;
        }

        using var document = JsonDocument.Parse(responseJson);
        var output = document.RootElement.GetProperty("output");
        var call = ExtractFunctionCall(output);
        if (call is null)
        {
            WriteBoundary("LLM → USER", ConsoleColor.Green);
            if (toolCalls == 0)
                Console.WriteLine("Aucun appel d'outil sur ce tour.");

            var answer = Responses.ExtractOutputText(responseJson);
            Console.WriteLine(answer ?? "La réponse ne contient aucun texte.");
            if (answer is not null)
            {
                AppendOutput(input, output);
                history = input;
            }
            break;
        }

        if (toolCalls == maxToolCalls)
        {
            Console.Error.WriteLine("Limite d'appels d'outil atteinte pour ce tour.");
            break;
        }

        WriteBoundary("LLM → CLIENT", ConsoleColor.Yellow);
        Console.WriteLine($"Tool      : {call.Name}");
        Console.Write("Arguments : ");
        JsonConsole.WriteLine(call.Arguments);
        Console.WriteLine($"Call ID   : {call.CallId}");

        WriteBoundary("CLIENT — EXÉCUTION LOCALE", ConsoleColor.Magenta);
        var toolOutput = await ExecuteToolAsync(call, registryPath);
        Console.Write("Résultat   : ");
        JsonConsole.WriteLine(toolOutput);

        AppendOutput(input, output);
        input.Add(new { type = "function_call_output", call_id = call.CallId, output = toolOutput });
    }
}

static async Task<string> ExecuteToolAsync(FunctionCall call, string registryPath)
{
    if (call.Name != "rechercher_associe")
        return JsonSerializer.Serialize(new { erreur = "Tool inconnu" }, DemoJson.Default);

    var arguments = JsonSerializer.Deserialize<RechercheArguments>(
        call.Arguments, DemoJson.Default);

    if (arguments is null || string.IsNullOrWhiteSpace(arguments.Nom))
        return JsonSerializer.Serialize(new { erreur = "Nom manquant" }, DemoJson.Default);

    await using var stream = File.OpenRead(registryPath);
    var associes = await JsonSerializer.DeserializeAsync<List<Associe>>(
        stream, DemoJson.Default) ?? [];

    var associe = associes.FirstOrDefault(item =>
        item.Nom.Contains(arguments.Nom, StringComparison.OrdinalIgnoreCase)
        || arguments.Nom.Contains(item.Nom, StringComparison.OrdinalIgnoreCase));

    if (associe is null)
        return JsonSerializer.Serialize(new { erreur = "Associé introuvable" }, DemoJson.Default);

    // Le client choisit les données qu'il autorise à franchir la frontière.
    return JsonSerializer.Serialize(new
    {
        associe.Nom,
        associe.TypePersonne,
        associe.Role,
        associe.ParticipationPourcent
    }, DemoJson.Default);
}

static FunctionCall? ExtractFunctionCall(JsonElement output)
{
    foreach (var item in output.EnumerateArray())
    {
        if (item.GetProperty("type").GetString() != "function_call")
            continue;

        return new FunctionCall(
            item.GetProperty("name").GetString()!,
            item.GetProperty("arguments").GetString()!,
            item.GetProperty("call_id").GetString()!);
    }

    return null;
}

static void AppendOutput(List<object> input, JsonElement output)
{
    foreach (var item in output.EnumerateArray())
        input.Add(item.Clone());
}

static void WriteBoundary(string title, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n=== {title} ===");
    Console.ResetColor();
}

static void WriteHttpError(HttpResponseMessage response, string json)
{
    Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
    JsonConsole.WriteLine(DemoJson.PrettyPrint(json), error: true);
}

record FunctionCall(string Name, string Arguments, string CallId);
record RechercheArguments(string Nom);
record Associe(
    string Nom,
    string TypePersonne,
    string Role,
    decimal ParticipationPourcent,
    string Email);
