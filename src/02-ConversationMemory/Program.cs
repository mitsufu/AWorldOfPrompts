using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PromptDemos.Common;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

var messages = new List<Message>();
const string defaultUserText = "Bonjour, je m'appelle Alice.";

Console.WriteLine("Conversation avec mémoire — /reset pour oublier, /exit pour quitter.");

while (true)
{
    Console.Write("\n");
    Console.ForegroundColor = ConsoleColor.Cyan;
    var userText = ConsoleInput.ReadOrDefault("USER", defaultUserText);
    Console.ResetColor();
    if (userText.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        break;

    if (userText.Equals("/reset", StringComparison.OrdinalIgnoreCase))
    {
        messages.Clear();
        Console.WriteLine("Mémoire effacée.");
        continue;
    }

    messages.Add(new Message("user", userText));

    var request = new
    {
        model = openAi.Model,
        instructions = "Tu réponds en français, clairement et brièvement.",
        input = messages
    };

    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine($"\nMÉMOIRE > {messages.Count} message(s)");
    Console.ResetColor();
    JsonConsole.WriteLine(JsonSerializer.Serialize(request, DemoJson.Pretty));

    using var response = await openAi.Http.PostAsJsonAsync(
        OpenAiDemo.ResponsesEndpoint, request, DemoJson.Default);
    var responseJson = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        JsonConsole.WriteLine(DemoJson.PrettyPrint(responseJson), error: true);
        messages.RemoveAt(messages.Count - 1);
        continue;
    }

    var answer = Responses.ExtractOutputText(responseJson);
    if (answer is null)
    {
        Console.Error.WriteLine("La réponse ne contient aucun texte exploitable.");
        JsonConsole.WriteLine(DemoJson.PrettyPrint(responseJson), error: true);
        messages.RemoveAt(messages.Count - 1);
        continue;
    }

    messages.Add(new Message("assistant", answer));

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("\nASSISTANT >");
    Console.ResetColor();
    Console.WriteLine(answer);
}

record Message(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);
