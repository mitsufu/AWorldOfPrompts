using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PromptDemos.Common;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var statutesPath = args.FirstOrDefault()
    ?? Path.Combine(AppContext.BaseDirectory, "data", "statuts-promptopolis.txt");

if (!File.Exists(statutesPath))
{
    Console.Error.WriteLine($"Fichier introuvable : {statutesPath}");
    return;
}

var userText = await File.ReadAllTextAsync(statutesPath);
Console.WriteLine($"STATUTS > {Path.GetFileName(statutesPath)} ({userText.Length} caractères)");

var schema = new
{
    type = "object",
    properties = new
    {
        societe = new
        {
            type = "string",
            description = "Nom de la société"
        },
        associes = new
        {
            type = "array",
            items = new
            {
                type = "object",
                properties = new
                {
                    nom = new { type = "string" },
                    typePersonne = new
                    {
                        type = "string",
                        @enum = JsonSerializer.SerializeToElement(
                            Enum.GetValues<TypePersonne>(), DemoJson.Default)
                    },
                    role = new
                    {
                        type = "string",
                        @enum = JsonSerializer.SerializeToElement(
                            Enum.GetValues<RoleAssocie>(), DemoJson.Default)
                    },
                    participationPourcent = new
                    {
                        type = "number",
                        description = "Pourcentage de participation, sans le symbole %"
                    }
                },
                required = new[]
                {
                    "nom", "typePersonne", "role", "participationPourcent"
                },
                additionalProperties = false
            }
        }
    },
    required = new[] { "societe", "associes" },
    additionalProperties = false
};

var request = new
{
    model = openAi.Model,
    instructions = "Extrais fidèlement la société et ses associés depuis les statuts.",
    input = userText,
    text = new
    {
        format = new
        {
            type = "json_schema",
            name = "extraction_associes",
            strict = true,
            schema
        }
    }
};

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("\n> HTTP — JSON Schema imposé au modèle");
Console.ResetColor();
JsonConsole.WriteLine(JsonSerializer.Serialize(request, DemoJson.Pretty));

using var response = await openAi.Http.PostAsJsonAsync(
    OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
var responseJson = await response.Content.ReadAsStringAsync();

Console.ForegroundColor = ConsoleColor.Yellow;
Console.WriteLine($"\n< HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
Console.ResetColor();
JsonConsole.WriteLine(DemoJson.PrettyPrint(responseJson));

if (!response.IsSuccessStatusCode)
    return;

var outputText = Responses.ExtractOutputText(responseJson);
if (outputText is null)
{
    Console.Error.WriteLine("La réponse ne contient aucun output_text.");
    return;
}

var extraction = JsonSerializer.Deserialize<Extraction>(outputText, DemoJson.Default);
if (extraction is null)
{
    Console.Error.WriteLine("Impossible de désérialiser le résultat.");
    return;
}

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("\nCLIENT C# >");
Console.ResetColor();
Console.WriteLine($"Société : {extraction.Societe}");

foreach (var associe in extraction.Associes)
{
    Console.WriteLine(
        $"- {associe.Nom} ({associe.TypePersonne}), {associe.Role} : "
        + $"{associe.ParticipationPourcent}%");
}

record Extraction(
    [property: JsonPropertyName("societe")] string Societe,
    [property: JsonPropertyName("associes")] List<Associe> Associes);

record Associe(
    [property: JsonPropertyName("nom")] string Nom,
    [property: JsonPropertyName("typePersonne")] TypePersonne TypePersonne,
    [property: JsonPropertyName("role")] RoleAssocie Role,
    [property: JsonPropertyName("participationPourcent")] decimal ParticipationPourcent);

[JsonConverter(typeof(JsonStringEnumConverter<TypePersonne>))]
enum TypePersonne
{
    [JsonStringEnumMemberName("Personne physique")]
    Physique,

    [JsonStringEnumMemberName("Personne morale")]
    Morale
}

[JsonConverter(typeof(JsonStringEnumConverter<RoleAssocie>))]
enum RoleAssocie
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
