using System.Text.Json;

namespace Selkie.App.Views;

/// <summary>
/// Compiles a small acceptance scenario into fixed browser operations with quoted operands.
/// </summary>
internal static class BrowserChecks
{
    internal static string[] Parse(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length is 0 or > MAX_STEPS || text.Length > MAX_SIZE)
            throw new ArgumentException($"Enter up to {MAX_STEPS} steps and {MAX_SIZE} characters.");
        foreach (var line in lines) _ = Script(line);
        return lines;
    }

    internal static string Script(string line)
    {
        var split = line.IndexOf(' ');
        if (split <= 0 || split == line.Length - 1) throw new ArgumentException("Expected an operation and a value.");
        var value = line[(split + 1)..].Trim();
        var quoted = JsonSerializer.Serialize(value);
        return line[..split] switch
        {
            "text" => $"document.body.innerText.includes({quoted})",
            "exists" => $"!!document.querySelector({quoted})",
            "click" => $"(()=>{{const e=document.querySelector({quoted});if(!e||e.disabled)return false;" +
                "e.click();return true;})()",
            "fill" => Fill(value),
            _ => throw new ArgumentException("Use text, exists, click or fill.")
        };
    }

    private static string Fill(string input)
    {
        var split = input.IndexOf('|');
        if (split < 1) throw new ArgumentException("Use fill selector|value.");
        var selector = JsonSerializer.Serialize(input[..split].Trim());
        var value = JsonSerializer.Serialize(input[(split + 1)..]);
        return $"(()=>{{const e=document.querySelector({selector});if(!e)return false;e.value={value};" +
            "for(const t of ['input','change'])e.dispatchEvent(new Event(t,{bubbles:true}));return true;})()";
    }

    private const int MAX_SIZE = 4000;
    private const int MAX_STEPS = 30;
}
