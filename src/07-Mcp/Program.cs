using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PromptDemos.Common;

const string ProtocolVersion = "2026-07-28";

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;

if (args.Contains("--server"))
    await RunServerAsync();
else
    await RunClientAsync();

static async Task RunClientAsync()
{
    Console.WriteLine("=== MCP : un protocole standard entre un client et des tools ===");
    Console.WriteLine("Transport : stdio | Protocole : 2026-07-28 | Aucun LLM\n");

    using var server = StartServer();
    var tools = await SendAsync(server, 1, "tools/list", new JsonObject());
    var tool = tools["result"]?["tools"]?[0];

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"\nTOOL DÉCOUVERT : {tool?["name"]}");
    Console.ResetColor();
    Console.WriteLine(tool?["description"]);
    Console.WriteLine("Input JSON Schema :");
    JsonConsole.WriteLine(Pretty(tool?["inputSchema"]));

    Console.Write("\n");
    var query = ConsoleInput.ReadOrDefault(
        "RECHERCHE",
        "répartition du capital et associés");

    var result = await SendAsync(server, 2, "tools/call", new JsonObject
    {
        ["name"] = "rechercher_statuts",
        ["arguments"] = new JsonObject { ["query"] = query }
    });

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("\nRÉSULTAT DU TOOL");
    Console.ResetColor();
    Console.WriteLine(result["result"]?["content"]?[0]?["text"]);

    server.StandardInput.Close();
    await server.WaitForExitAsync();
}

static Process StartServer()
{
    var startInfo = new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
    };
    startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
    startInfo.ArgumentList.Add("--server");
    return Process.Start(startInfo)
        ?? throw new InvalidOperationException("Impossible de démarrer le serveur MCP.");
}

static async Task<JsonNode> SendAsync(Process server, int id, string method, JsonObject parameters)
{
    parameters["_meta"] = new JsonObject
    {
        ["io.modelcontextprotocol/protocolVersion"] = ProtocolVersion,
        ["io.modelcontextprotocol/clientInfo"] = new JsonObject
        {
            ["name"] = "demo-mcp-client",
            ["version"] = "1.0.0"
        },
        ["io.modelcontextprotocol/clientCapabilities"] = new JsonObject()
    };
    var request = new JsonObject
    {
        ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters
    };

    Trace("CLIENT → SERVEUR", request, ConsoleColor.Cyan);
    await server.StandardInput.WriteLineAsync(request.ToJsonString(CompactJsonOptions()));
    await server.StandardInput.FlushAsync();

    var line = await server.StandardOutput.ReadLineAsync()
        ?? throw new InvalidOperationException(
            $"Le serveur MCP s'est arrêté : {await server.StandardError.ReadToEndAsync()}");
    var response = JsonNode.Parse(line) ?? throw new JsonException("Réponse MCP vide.");
    Trace("SERVEUR → CLIENT", response, ConsoleColor.Yellow);
    return response;
}

static async Task RunServerAsync()
{
    var path = Path.Combine(AppContext.BaseDirectory, "data", "statuts-promptopolis.txt");
    var articles = SplitByArticle(await File.ReadAllTextAsync(path));

    while (await Console.In.ReadLineAsync() is { } line)
    {
        JsonNode response;
        try
        {
            var request = JsonNode.Parse(line) ?? throw new JsonException("Requête vide.");
            var id = request["id"]?.DeepClone();
            response = request["method"]?.GetValue<string>() switch
            {
                "tools/list" => Success(id, ListTools()),
                "tools/call" => CallTool(id, request["params"], articles),
                var method => Error(id, -32601, $"Méthode inconnue : {method}")
            };
        }
        catch (JsonException exception)
        {
            response = Error(null, -32700, exception.Message);
        }

        await Console.Out.WriteLineAsync(response.ToJsonString(CompactJsonOptions()));
        await Console.Out.FlushAsync();
    }
}

static JsonObject ListTools() => new()
{
    ["resultType"] = "complete",
    ["tools"] = new JsonArray
    {
        new JsonObject
        {
            ["name"] = "rechercher_statuts",
            ["title"] = "Recherche dans les statuts",
            ["description"] = "Recherche les articles pertinents dans les statuts de Promptopolis.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["query"] = new JsonObject
                    {
                        ["type"] = "string", ["description"] = "Les mots ou la question à rechercher."
                    }
                },
                ["required"] = new JsonArray("query"),
                ["additionalProperties"] = false
            }
        }
    },
    ["ttlMs"] = 300_000,
    ["cacheScope"] = "public"
};

static JsonNode CallTool(JsonNode? id, JsonNode? parameters, List<string> articles)
{
    var name = parameters?["name"]?.GetValue<string>();
    if (name != "rechercher_statuts")
        return Error(id, -32602, $"Tool inconnu : {name}");

    var query = parameters?["arguments"]?["query"]?.GetValue<string>();
    if (string.IsNullOrWhiteSpace(query))
        return Error(id, -32602, "L'argument 'query' est obligatoire.");

    var matches = Search(articles, query, 3);
    var text = matches.Count == 0
        ? "Aucun article pertinent trouvé."
        : string.Join("\n\n---\n\n", matches);
    return Success(id, new JsonObject
    {
        ["resultType"] = "complete",
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = false
    });
}

static List<string> Search(List<string> articles, string query, int count)
{
    var terms = Regex.Matches(query.ToLowerInvariant(), @"[\p{L}\p{N}]{3,}")
        .Select(match => match.Value).Distinct().ToArray();
    return articles
        .Select(article => new
        {
            Text = article,
            Score = terms.Sum(term => Regex.Matches(
                article.ToLowerInvariant(), Regex.Escape(term)).Count)
        })
        .Where(match => match.Score > 0)
        .OrderByDescending(match => match.Score)
        .Take(count)
        .Select(match => match.Text)
        .ToList();
}

static List<string> SplitByArticle(string document) =>
    Regex.Split(document, @"(?=^Article \d+\s+—)", RegexOptions.Multiline)
        .Select(article => article.Trim())
        .Where(article => article.Length > 0)
        .ToList();

static JsonObject Success(JsonNode? id, JsonObject result) => new()
{
    ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result
};

static JsonObject Error(JsonNode? id, int code, string message) => new()
{
    ["jsonrpc"] = "2.0",
    ["id"] = id?.DeepClone(),
    ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
};

static void Trace(string title, JsonNode message, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine($"\n--- {title} ---");
    Console.ResetColor();
    JsonConsole.WriteLine(Pretty(message));
}

static string Pretty(JsonNode? node) => node?.ToJsonString(new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
}) ?? "null";

static JsonSerializerOptions CompactJsonOptions() => new()
{
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};
