using System.Text.RegularExpressions;

namespace PromptDemos.Common;

public static class JsonConsole
{
    private static readonly Regex Tokens = new(
        """(?<key>"(?:\\.|[^"\\])*")(?=\s*:)|(?<text>"(?:\\.|[^"\\])*")|(?<number>-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)|(?<literal>\b(?:true|false|null)\b)""");

    public static void WriteLine(string json, bool error = false)
    {
        var writer = error ? Console.Error : Console.Out;
        if (error ? Console.IsErrorRedirected : Console.IsOutputRedirected)
        {
            writer.WriteLine(json);
            return;
        }

        var originalColor = Console.ForegroundColor;
        var position = 0;
        try
        {
            foreach (Match token in Tokens.Matches(json))
            {
                writer.Write(json.AsSpan(position, token.Index - position));
                Console.ForegroundColor = token.Groups["key"].Success ? ConsoleColor.Cyan
                    : token.Groups["text"].Success ? ConsoleColor.Green
                    : token.Groups["number"].Success ? ConsoleColor.Yellow
                    : ConsoleColor.Magenta;
                writer.Write(token.Value);
                Console.ForegroundColor = originalColor;
                position = token.Index + token.Length;
            }

            writer.Write(json.AsSpan(position));
            writer.WriteLine();
        }
        finally
        {
            Console.ForegroundColor = originalColor;
        }
    }
}
