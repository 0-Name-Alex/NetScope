using System.Text;

namespace NetScope.Cli;

public static class InteractiveMenu
{
    public static void EnsureUtf8()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Ignore if redirected
        }
    }

    public static void DrawBanner(string title, string? subtitle = null)
    {
        var width = 72;
        try
        {
            if (!Console.IsOutputRedirected && Console.WindowWidth > 40)
                width = Math.Min(Console.WindowWidth - 2, 86);
        }
        catch { }

        var line = new string('─', width - 2);
        Console.WriteLine($"\x1b[36m┌{line}┐\x1b[0m");
        Console.WriteLine($"\x1b[36m│\x1b[0m \x1b[97;1m◉ {PadRight(title, width - 6)}\x1b[0m \x1b[36m│\x1b[0m");
        if (!string.IsNullOrWhiteSpace(subtitle))
            Console.WriteLine($"\x1b[36m│\x1b[0m \x1b[90m{PadRight(subtitle, width - 4)}\x1b[0m \x1b[36m│\x1b[0m");
        Console.WriteLine($"\x1b[36m└{line}┘\x1b[0m");
    }

    public static void RenderProgressBar(string stage, double percent, string? extra = null)
    {
        if (Console.IsOutputRedirected)
            return;

        var clamped = Math.Clamp(percent, 0, 100);
        const int barWidth = 28;
        var filled = (int)Math.Round(clamped / 100.0 * barWidth);
        var bar = new string('█', filled) + new string('░', barWidth - filled);
        var suffix = string.IsNullOrWhiteSpace(extra) ? "" : $" \x1b[90m• {extra}\x1b[0m";

        var line = $"\r\x1b[36m[{bar}]\x1b[0m \x1b[97;1m{clamped,5:F1}%\x1b[0m  {stage}{suffix}\x1b[K";
        Console.Write(line);
    }

    public static void CompleteProgressBar(string message)
    {
        if (Console.IsOutputRedirected)
        {
            Console.WriteLine(message);
            return;
        }

        var bar = new string('█', 28);
        Console.WriteLine($"\r\x1b[32m[{bar}]\x1b[0m \x1b[32;1m100.0%\x1b[0m  {message}\x1b[K");
    }

    public static int SelectIndex(
        string title,
        IReadOnlyList<string> items,
        string? subtitle = null,
        int initialIndex = 0,
        Func<ConsoleKeyInfo>? readKey = null,
        Action? headerContent = null,
        IReadOnlyList<string>? descriptions = null)
    {
        if (items.Count == 0)
            return -1;

        var selected = Math.Clamp(initialIndex, 0, items.Count - 1);
        var keyReader = readKey ?? (() => Console.ReadKey(intercept: true));
        var interactiveConsole = readKey is null && !Console.IsOutputRedirected;

        var prevCursorVisible = true;
        if (interactiveConsole)
        {
            try
            {
                prevCursorVisible = Console.CursorVisible;
                Console.CursorVisible = false;
            }
            catch
            {
                interactiveConsole = false;
            }
        }

        try
        {
            while (true)
            {
                if (interactiveConsole)
                    Console.Clear();

                DrawBanner(title, subtitle);
                headerContent?.Invoke();
                RenderMenuItems(items, selected);
                if (descriptions is not null && selected >= 0 && selected < descriptions.Count && !string.IsNullOrWhiteSpace(descriptions[selected]))
                    RenderDescriptionFooter(descriptions[selected]);

                var key = keyReader();
                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                    case ConsoleKey.K:
                        selected = (selected - 1 + items.Count) % items.Count;
                        break;
                    case ConsoleKey.DownArrow:
                    case ConsoleKey.J:
                        selected = (selected + 1) % items.Count;
                        break;
                    case ConsoleKey.Home:
                        selected = 0;
                        break;
                    case ConsoleKey.End:
                        selected = items.Count - 1;
                        break;
                    case ConsoleKey.PageUp:
                        selected = Math.Max(0, selected - 8);
                        break;
                    case ConsoleKey.PageDown:
                        selected = Math.Min(items.Count - 1, selected + 8);
                        break;
                    case ConsoleKey.Enter:
                        return selected;
                    case ConsoleKey.Escape:
                    case ConsoleKey.Q:
                        return -1;
                }
            }
        }
        finally
        {
            if (interactiveConsole)
            {
                try { Console.CursorVisible = prevCursorVisible; } catch { }
            }
        }
    }

    private static void RenderMenuItems(IReadOnlyList<string> items, int selected)
    {
        Console.WriteLine("\x1b[90m  ↑/↓ Navigate   Enter Select   Esc/Q Back\x1b[0m\n");

        const int maxVisible = 14;
        var windowStart = 0;
        if (items.Count > maxVisible)
            windowStart = Math.Clamp(selected - maxVisible / 2, 0, items.Count - maxVisible);

        var windowEnd = Math.Min(items.Count, windowStart + maxVisible);

        if (windowStart > 0)
            Console.WriteLine("\x1b[90m    ▲ more above\x1b[0m");

        for (var i = windowStart; i < windowEnd; i++)
        {
            if (i == selected)
                Console.WriteLine($"  \x1b[44;97;1m ❯ {items[i]} \x1b[0m");
            else
                Console.WriteLine($"    {items[i]}");
        }

        if (windowEnd < items.Count)
            Console.WriteLine("\x1b[90m    ▼ more below\x1b[0m");
    }

    private static void RenderDescriptionFooter(string description)
    {
        var width = 72;
        try
        {
            if (!Console.IsOutputRedirected && Console.WindowWidth > 40)
                width = Math.Min(Console.WindowWidth - 2, 86);
        }
        catch { }

        Console.WriteLine();
        Console.WriteLine($"\x1b[90m  {new string('─', width - 4)}\x1b[0m");
        var lines = description.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var prefix = i == 0 ? "  \x1b[36mℹ\x1b[0m " : "    ";
            Console.WriteLine($"{prefix}\x1b[37m{lines[i]}\x1b[0m");
        }
    }

    public static string Prompt(string label, string defaultValue = "")
    {
        Console.Write(string.IsNullOrWhiteSpace(defaultValue)
            ? $"\x1b[36m{label}:\x1b[0m "
            : $"\x1b[36m{label}\x1b[0m \x1b[90m[{defaultValue}]\x1b[0m: ");

        var input = Console.ReadLine()?.Trim();
        return string.IsNullOrWhiteSpace(input) ? defaultValue : input;
    }

    public static void WaitForKey()
    {
        Console.WriteLine("\n\x1b[90mPress any key to return...\x1b[0m");
        Console.ReadKey(intercept: true);
    }

    private static string PadRight(string s, int width)
    {
        if (width <= 0) return string.Empty;
        if (s.Length > width) return s[..(width - 1)] + "…";
        return s.PadRight(width);
    }
}
