using System.Text;
using System.Text.Json;
using PromptDemos.Common;

using var openAi = OpenAiDemo.Create();
if (openAi is null)
    return;

Console.Write("USER > ");
var userText = Console.ReadLine();
if (string.IsNullOrWhiteSpace(userText))
    userText = "Explique en une phrase ce qu'est un LLM.";

var request = new
{
    model = openAi.Model,
    instructions = "Tu réponds en français, clairement et très brièvement.",
    input = userText
};

var requestJson = JsonSerializer.Serialize(request, DemoJson.Pretty);

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("\n> HTTP");
Console.ResetColor();
Console.WriteLine("POST /v1/responses HTTP/1.1");
Console.WriteLine("Host: api.openai.com");
Console.WriteLine("Authorization: Bearer ***");
Console.WriteLine("Content-Type: application/json\n");
Console.WriteLine(requestJson);

using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
using var response = await openAi.Http.PostAsync(OpenAiDemo.ResponsesEndpoint, content);
var responseJson = await response.Content.ReadAsStringAsync();

Console.ForegroundColor = ConsoleColor.Yellow;
Console.WriteLine($"\n< HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
Console.ResetColor();
Console.WriteLine(DemoJson.PrettyPrint(responseJson));

if (!response.IsSuccessStatusCode)
    return;

var answer = Responses.ExtractOutputText(responseJson);

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("\nASSISTANT >");
Console.ResetColor();
Console.WriteLine(answer);
