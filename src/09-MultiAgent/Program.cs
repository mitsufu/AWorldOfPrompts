using System.Net.Http.Json;
using System.Text.Json;
using PromptDemos.Common;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var statutesPath = Path.Combine(
    AppContext.BaseDirectory, "data", "statuts-promptopolis.txt");
var statutes = await File.ReadAllTextAsync(statutesPath);

Console.Write("MISSION > ");
var mission = Console.ReadLine();
if (string.IsNullOrWhiteSpace(mission))
{
    mission = "Prépare une note de synthèse sur l'actionnariat et la gouvernance "
        + "de Promptopolis, en signalant toute incohérence.";
}

WriteStep("ORCHESTRATEUR — délégation parallèle", ConsoleColor.Cyan);
Console.WriteLine("├─ Agent juridique : gouvernance et pouvoirs");
Console.WriteLine("└─ Agent financier : capital et participations");

var legalTask = RunAgentAsync(
    openAi,
    "AGENT JURIDIQUE",
    "Tu es juriste en droit des sociétés. Analyse uniquement la gouvernance, "
        + "les rôles officiels, les pouvoirs et les règles de décision. "
        + "Produis un rapport factuel et concis en français.",
    mission,
    statutes);

var financialTask = RunAgentAsync(
    openAi,
    "AGENT FINANCIER",
    "Tu es analyste financier. Analyse uniquement les apports, le capital, "
        + "les participations et leur cohérence arithmétique. "
        + "Produis un rapport factuel et concis en français.",
    mission,
    statutes);

var reports = await Task.WhenAll(legalTask, financialTask);

foreach (var report in reports)
{
    WriteStep($"HANDOFF — {report.AgentName}", ConsoleColor.Yellow);
    Console.WriteLine(report.Text);
    Console.WriteLine($"Tokens : {report.TotalTokens}");
}

WriteStep("ORCHESTRATEUR → AGENT COORDINATEUR", ConsoleColor.Magenta);
Console.WriteLine("Le coordinateur ne reçoit pas les statuts, seulement les deux rapports.");

var handoff = $"""
    MISSION
    {mission}

    RAPPORT JURIDIQUE
    {reports.Single(report => report.AgentName == "AGENT JURIDIQUE").Text}

    RAPPORT FINANCIER
    {reports.Single(report => report.AgentName == "AGENT FINANCIER").Text}
    """;

var synthesis = await RunAgentAsync(
    openAi,
    "AGENT COORDINATEUR",
    "Tu coordonnes deux spécialistes. Réconcilie leurs rapports sans inventer "
        + "d'information. Produis une note structurée avec : actionnariat, "
        + "gouvernance, contrôles effectués et éventuelles incohérences.",
    mission,
    handoff);

WriteStep("RÉPONSE FINALE", ConsoleColor.Green);
Console.WriteLine(synthesis.Text);
Console.WriteLine($"\nTokens cumulés : {reports.Sum(report => report.TotalTokens) + synthesis.TotalTokens}");

static async Task<AgentReport> RunAgentAsync(
    OpenAiDemo openAi,
    string agentName,
    string instructions,
    string mission,
    string context)
{
    var request = new
    {
        model = openAi.Model,
        instructions,
        input = $"MISSION\n{mission}\n\nCONTEXTE\n{context}",
        store = false
    };

    using var response = await openAi.Http.PostAsJsonAsync(
        OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
    var json = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
        throw new HttpRequestException(
            $"{agentName} — HTTP {(int)response.StatusCode}: {DemoJson.PrettyPrint(json)}");

    return new AgentReport(
        agentName,
        Responses.ExtractOutputText(json) ?? "Aucun rapport produit.",
        ExtractTotalTokens(json));
}

static int ExtractTotalTokens(string json)
{
    using var document = JsonDocument.Parse(json);
    return document.RootElement.TryGetProperty("usage", out var usage)
        && usage.TryGetProperty("total_tokens", out var total)
            ? total.GetInt32()
            : 0;
}

static void WriteStep(string title, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n=== {title} ===");
    Console.ResetColor();
}

record AgentReport(string AgentName, string Text, int TotalTokens);
