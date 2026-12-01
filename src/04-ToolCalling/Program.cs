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

var userText = ConsoleInput.ReadOrDefault(
    "USER",
    "Quelle est la participation de Nova Ventures et est-ce une personne morale ?");

var firstRequest = new
{
    model = openAi.Model,
    instructions = "Réponds en français. Consulte obligatoirement le registre avec le tool fourni.",
    input = userText,
    tools = new[] { tool },
    tool_choice = "required"
};

WriteBoundary("CLIENT → LLM", ConsoleColor.Cyan);
JsonConsole.WriteLine(JsonSerializer.Serialize(firstRequest, DemoJson.Pretty));

using var firstResponse = await openAi.Http.PostAsJsonAsync(
    OpenAiDemo.ResponsesEndpoint, firstRequest, DemoJson.Default);
var firstResponseJson = await firstResponse.Content.ReadAsStringAsync();

if (!firstResponse.IsSuccessStatusCode)
{
    WriteHttpError(firstResponse, firstResponseJson);
    return;
}

var call = ExtractFunctionCall(firstResponseJson);
if (call is null)
{
    Console.Error.WriteLine("Le LLM n'a demandé aucun appel de fonction.");
    JsonConsole.WriteLine(DemoJson.PrettyPrint(firstResponseJson), error: true);
    return;
}

WriteBoundary("LLM → CLIENT", ConsoleColor.Yellow);
Console.WriteLine($"Tool      : {call.Name}");
Console.Write("Arguments : ");
JsonConsole.WriteLine(call.Arguments);
Console.WriteLine($"Call ID   : {call.CallId}");

var toolOutput = await ExecuteToolAsync(call, registryPath);

WriteBoundary("CLIENT — EXÉCUTION LOCALE", ConsoleColor.Magenta);
Console.WriteLine($"Lecture de : {registryPath}");
Console.Write("Résultat   : ");
JsonConsole.WriteLine(toolOutput);

var secondRequest = new
{
    model = openAi.Model,
    previous_response_id = ExtractResponseId(firstResponseJson),
    input = new[]
    {
        new
        {
            type = "function_call_output",
            call_id = call.CallId,
            output = toolOutput
        }
    },
    tools = new[] { tool }
};

WriteBoundary("CLIENT → LLM", ConsoleColor.Cyan);
JsonConsole.WriteLine(JsonSerializer.Serialize(secondRequest, DemoJson.Pretty));

using var secondResponse = await openAi.Http.PostAsJsonAsync(
    OpenAiDemo.ResponsesEndpoint, secondRequest, DemoJson.Default);
var secondResponseJson = await secondResponse.Content.ReadAsStringAsync();

if (!secondResponse.IsSuccessStatusCode)
{
    WriteHttpError(secondResponse, secondResponseJson);
    return;
}

var answer = Responses.ExtractOutputText(secondResponseJson);

WriteBoundary("LLM → USER", ConsoleColor.Green);
Console.WriteLine(answer ?? "La réponse ne contient aucun texte.");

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

static FunctionCall? ExtractFunctionCall(string json)
{
    using var document = JsonDocument.Parse(json);

    foreach (var item in document.RootElement.GetProperty("output").EnumerateArray())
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

static string ExtractResponseId(string json)
{
    using var document = JsonDocument.Parse(json);
    return document.RootElement.GetProperty("id").GetString()!;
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
