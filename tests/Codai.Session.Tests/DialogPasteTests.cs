using Codai.Cli;
using Codai.Cli.Ui;
using Codai.Core.Abstractions;
using FluentAssertions;

namespace Codai.Session.Tests;

public class DialogPasteTests
{
    [Fact]
    public void Approval_free_text_answer_accepts_pasted_text()
    {
        var panel = new DecisionPanel("Question", "Describe the change");

        panel.HandlePaste("ship it");
        panel.HandleKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));

        panel.Command.Should().Be("ship it");
    }

    [Fact]
    public void Text_field_palette_accepts_pasted_server_address()
    {
        var palette = new SettingsPalette("Codai / Provider server");

        palette.HandlePaste("https://example.test/v1");
        palette.HandleKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));

        palette.Closed.Should().BeTrue();
        palette.Command.Should().Be("https://example.test/v1");
    }

    [Fact]
    public async Task Overlay_paste_handler_takes_bracketed_paste_while_overlay_reads_keys()
    {
        var keys = new Queue<ConsoleKeyInfo>("\u001b[200~sk-test\u001b[201~"
            .Select(character => new ConsoleKeyInfo(character, ConsoleKey.NoName, false, false, false)));
        keys.Enqueue(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        var input = new SystemConsoleInput(() => "wrong clipboard", () => keys.TryDequeue(out var key) ? key : null);
        string? captured = null;
        input.ComposerRedrawHandler = (_, _, _, _) => { };
        input.OverlayKeyHandler = key =>
        {
            if (key.Key == ConsoleKey.V && key.Modifiers.HasFlag(ConsoleModifiers.Control))
            {
                input.TryTakePaste(key, out captured).Should().BeTrue();
                return true;
            }
            return false;
        };

        await input.ReadInteractiveLineAsync(true, CancellationToken.None);

        captured.Should().Be("sk-test");
    }

    [Fact]
    public void Plugin_browser_search_accepts_pasted_text()
    {
        var browser = new PluginBrowser([new SessionMenuItem("git-tools", "Git helpers", "git-tools")]);

        browser.HandlePaste("git\r\n").Should().BeTrue();

        browser.Query.Should().Be("git");
    }

    [Fact]
    public void Try_take_paste_ignores_other_keys()
    {
        var input = new SystemConsoleInput(() => "clipboard");

        input.TryTakePaste(new ConsoleKeyInfo('a', ConsoleKey.A, false, false, false), out var text).Should().BeFalse();
        text.Should().BeNull();
    }
}
