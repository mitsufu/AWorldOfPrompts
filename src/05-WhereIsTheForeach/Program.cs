using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PromptDemos.Common;

const bool deterministic = false; // false pour laisser le LLM décider du foreach + if
const int maxTurns = 10;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
var statuts = await File.ReadAllTextAsync(
    Path.Combine(dataDirectory, "statuts-promptopolis.txt"));

var tool = deterministic
    ? CreateSendEmailToAssociatesTool()
    : CreateSendEmailToAssociateTool();

var instructions = "Envoie un email à tous les associés non dirigeants";

WriteBoundary(
    deterministic
        ? "MODE DÉTERMINISTE — foreach + if en C#"
        : "MODE LLM — boucle + if pilotés par le modèle",
    ConsoleColor.White);
Console.WriteLine($"Tool enregistré : {(deterministic ? "SendEmailToAssociates" : "SendEmailToAssociate")}");
Console.WriteLine($"Statuts chargés : {statuts.Length} caractères");

object input = statuts;
string? previousResponseId = null;
var history = new List<object>();

var toolCallCount = 0;
for (var turn = 1; turn <= maxTurns; turn++)
{
    var request = new Dictionary<string, object?>
    {
        ["model"] = openAi.Model,
        ["instructions"] = instructions,
        ["input"] = input,
        ["tools"] = new[] { tool },
        ["tool_choice"] = turn == 1 ? "required" : "auto",
        ["parallel_tool_calls"] = false
    };

    if (previousResponseId is not null)
        request["previous_response_id"] = previousResponseId;

    WriteBoundary($"CLIENT → LLM — REQUÊTE HTTP {turn}", ConsoleColor.Cyan);

    using var response = await openAi.Http.PostAsJsonAsync(
        OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
    var responseJson = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        JsonConsole.WriteLine(DemoJson.PrettyPrint(responseJson), error: true);
        return;
    }

    using var document = JsonDocument.Parse(responseJson);
    var responseOutput = document.RootElement.GetProperty("output");
    foreach (var item in responseOutput.EnumerateArray())
        history.Add(item.Clone());

    var calls = ExtractFunctionCalls(responseJson);
    if (calls.Count == 0)
    {
        WriteBoundary("HISTORIQUE JSON — RÉPONSES ET RÉSULTATS D’OUTILS", ConsoleColor.Yellow);
        JsonConsole.WriteLine(JsonSerializer.Serialize(
            new { output = history, tools = new[] { tool } }, DemoJson.Pretty));

        WriteBoundary($"LLM → USER — RÉPONSE FINALE ({toolCallCount} appel(s) d’outil)", ConsoleColor.Green);
        Console.WriteLine(Responses.ExtractOutputText(responseJson));
        return;
    }

    var outputs = new List<object>();

    foreach (var call in calls)
    {
        toolCallCount++;
        WriteBoundary($"LLM → CLIENT — APPEL D’OUTIL {toolCallCount} : {call.Name}", ConsoleColor.Yellow);
        JsonConsole.WriteLine(call.Arguments);

        var result = deterministic
            ? ExecutePluralTool(call)
            : ExecuteSingularTool(call);

        outputs.Add(new
        {
            type = "function_call_output",
            call_id = call.CallId,
            output = JsonSerializer.Serialize(result, DemoJson.Default)
        });
    }

    history.AddRange(outputs);
    previousResponseId = ExtractResponseId(responseJson);
    input = outputs;
}

Console.Error.WriteLine($"Arrêt de sécurité après {maxTurns} tours.");

static object ExecuteSingularTool(FunctionCall call)
{
    if (call.Name != "SendEmailToAssociate")
        return new { success = false, error = "Tool inattendu" };

    var arguments = JsonSerializer.Deserialize<SingleArguments>(
        call.Arguments, DemoJson.Default)!;

    // Aucun if sur le rôle ici : cette décision a été laissée au LLM.
    return SendEmailToAssociate(arguments.Associate);
}

static object ExecutePluralTool(FunctionCall call)
{
    if (call.Name != "SendEmailToAssociates")
        return new { success = false, error = "Tool inattendu" };

    var arguments = JsonSerializer.Deserialize<MultipleArguments>(
        call.Arguments, DemoJson.Default)!;

    return SendEmailToAssociates(arguments.Associates);
}

static object SendEmailToAssociates(List<Associate> associates)
{
    var sentTo = new List<string>();

    // En mode déterministe, le if et le foreach sont ici, en C#.
    foreach (var associate in associates.Where(a => a.Role == AssociateRole.Associe))
    {
        SendEmailToAssociate(associate);
        sentTo.Add(associate.Name);
    }

    return new { success = true, emailsSent = sentTo.Count, sentTo };
}

static object SendEmailToAssociate(Associate associate)
{
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine($"SendEmailToAssociate({associate.Name})");
    Console.ResetColor();

    // Simulation : aucun e-mail n'est réellement envoyé.
    return new { success = true, sentTo = associate.Name };
}

static object CreateSendEmailToAssociateTool() => new
{
    type = "function",
    name = "SendEmailToAssociate",
    description = "Envoie un e-mail à un seul associé non dirigeant.",
    parameters = new
    {
        type = "object",
        properties = new { associate = CreateAssociateSchema() },
        required = new[] { "associate" },
        additionalProperties = false
    },
    strict = true
};

static object CreateSendEmailToAssociatesTool() => new
{
    type = "function",
    name = "SendEmailToAssociates",
    description = "Transmet la liste complète des associés au client, qui filtre et envoie les e-mails.",
    parameters = new
    {
        type = "object",
        properties = new
        {
            associates = new
            {
                type = "array",
                items = CreateAssociateSchema()
            }
        },
        required = new[] { "associates" },
        additionalProperties = false
    },
    strict = true
};

static object CreateAssociateSchema() => new
{
    type = "object",
    properties = new
    {
        name = new { type = "string" },
        personType = new
        {
            type = "string",
            @enum = JsonSerializer.SerializeToElement(
                Enum.GetValues<PersonType>(), DemoJson.Default)
        },
        role = new
        {
            type = "string",
            @enum = JsonSerializer.SerializeToElement(
                Enum.GetValues<AssociateRole>(), DemoJson.Default)
        },
        ownershipPercent = new { type = "number" }
    },
    required = new[] { "name", "personType", "role", "ownershipPercent" },
    additionalProperties = false
};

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

static void WriteBoundary(string title, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n=== {title} ===");
    Console.ResetColor();
}

record FunctionCall(string Name, string Arguments, string CallId);
record SingleArguments(Associate Associate);
record MultipleArguments(List<Associate> Associates);
record Associate(string Name, PersonType PersonType, AssociateRole Role, decimal OwnershipPercent);

[JsonConverter(typeof(JsonStringEnumConverter<PersonType>))]
enum PersonType
{
    [JsonStringEnumMemberName("Personne physique")]
    Physical,

    [JsonStringEnumMemberName("Personne morale")]
    LegalEntity
}

[JsonConverter(typeof(JsonStringEnumConverter<AssociateRole>))]
enum AssociateRole
{
    [JsonStringEnumMemberName("Associé")]
    Associe,

    [JsonStringEnumMemberName("Gérant")]
    Gerant,

    [JsonStringEnumMemberName("Président")]
    President,

    [JsonStringEnumMemberName("Directeur général")]
    DirecteurGeneral,

    [JsonStringEnumMemberName("Administrateur")]
    Administrateur
}
