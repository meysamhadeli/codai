using Codai.Core;
using Codai.Core.Abstractions;
using Spectre.Console;

namespace Codai.Cli.Ui;

/// <summary>
/// A modal confirmation with a title, an escape hint, a message and side-by-side buttons.
/// The first choice is preselected; Left, Right and Tab move between buttons, Enter confirms, Escape dismisses.
/// </summary>
internal sealed class ConfirmationPanel(string title, string body, IReadOnlyList<SessionMenuItem> choices) : IInlineDecision
{
    private int _selected;

    public bool Closed { get; private set; }
    public string? Command { get; private set; }

    public void HandleKey(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.Escape)
        {
            Closed = true;
        }
        else if (key.Key == ConsoleKey.Enter)
        {
            Command = choices.Count > 0 ? choices[_selected].Value : null;
            Closed = true;
        }
        else if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab)
        {
            var direction = key.Key == ConsoleKey.LeftArrow || key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? -1 : 1;
            _selected = (_selected + direction + choices.Count) % Math.Max(1, choices.Count);
        }
    }

    public int MeasureHeight(int width, int maximumHeight) =>
        Math.Min(maximumHeight, 6 + BodyLines(Math.Max(1, width - 8)).Length);

    public void Draw(IAnsiConsole console, string theme = "graphite", int minimumTop = 1)
    {
        var inner = Math.Max(1, console.Profile.Width - 8);
        var height = MeasureHeight(console.Profile.Width, Math.Max(1, console.Profile.Height - minimumTop));
        var accent = TerminalThemes.Find(theme).Accent;
        var unicode = console.Profile.Capabilities.Unicode;
        const string escape = "esc";

        var titleText = ComposerLayout.Clip(title, Math.Max(1, inner - escape.Length - 2));
        var lines = new List<(string Text, string Style)>
        {
            (titleText + new string(' ', Math.Max(1, inner - titleText.GetCellWidth() - escape.Length)) + escape, "bold default"),
            (string.Empty, "default"),
        };
        lines.AddRange(BodyLines(inner).Select(line => (line, "default")));
        lines.Add((string.Empty, "default"));

        var buttons = string.Join("    ", choices.Select((choice, index) =>
            (index == _selected ? "> " : "  ") + choice.Label));
        // The primary (first) choice is accented while it is selected, like OpenCode's Update button.
        lines.Add((new string(' ', Math.Max(0, inner - buttons.GetCellWidth())) + buttons,
            _selected == 0 ? "bold " + accent : "default"));

        while (lines.Count < height - 2)
        {
            lines.Add((string.Empty, "default"));
        }
        DecisionPanel.DrawFrame(console, lines.Take(Math.Max(0, height - 2)).ToArray(), height, minimumTop, unicode);
    }

    private string[] BodyLines(int width) => TranscriptMarkdown.Clean(body)
        .Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')
        .SelectMany(line => SettingsPalette.WrapText(line, width, int.MaxValue)).ToArray();
}
