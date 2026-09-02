namespace PromptDemos.Common;

public static class ConsoleInput
{
    public static string ReadOrDefault(string label, string defaultValue)
    {
        Console.Write($"{label} (default: {defaultValue}) > ");
        var value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
    }
}
