using Codai.Cli.Ui;
using Codai.Core.Abstractions;
using FluentAssertions;
using Spectre.Console;

namespace Codai.Session.Tests;

public class ConfirmationPanelTests
{
    private static readonly SessionMenuItem[] Choices =
    [
        new("Update", "Install version 2.3.0", "update"),
        new("Skip", "Keep the current version", "skip"),
    ];

    [Fact]
    public void Enter_confirms_the_preselected_primary_button()
    {
        var panel = new ConfirmationPanel("Update Codai", "Codai 2.3.0 is available.", Choices);

        panel.HandleKey(Key(ConsoleKey.Enter));

        panel.Closed.Should().BeTrue();
        panel.Command.Should().Be("update");
    }

    [Theory]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.Tab)]
    public void Moving_to_skip_then_enter_returns_skip(ConsoleKey movement)
    {
        var panel = new ConfirmationPanel("Update Codai", "Codai 2.3.0 is available.", Choices);

        panel.HandleKey(Key(movement));
        panel.Closed.Should().BeFalse();
        panel.HandleKey(Key(ConsoleKey.Enter));

        panel.Command.Should().Be("skip");
    }

    [Fact]
    public void Shift_tab_and_left_wrap_between_buttons()
    {
        var panel = new ConfirmationPanel("Update Codai", "Codai 2.3.0 is available.", Choices);

        panel.HandleKey(new ConsoleKeyInfo('\t', ConsoleKey.Tab, true, false, false));
        panel.HandleKey(Key(ConsoleKey.Enter));

        panel.Command.Should().Be("skip");
    }

    [Fact]
    public void Escape_dismisses_without_a_choice()
    {
        var panel = new ConfirmationPanel("Update Codai", "Codai 2.3.0 is available.", Choices);

        panel.HandleKey(Key(ConsoleKey.Escape));

        panel.Closed.Should().BeTrue();
        panel.Command.Should().BeNull();
    }

    [Fact]
    public void Draws_title_escape_hint_body_and_both_buttons()
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer), Ansi = AnsiSupport.No });
        console.Profile.Width = 80;
        console.Profile.Height = 24;

        new ConfirmationPanel("Update Codai", "Codai 2.3.0 is available.\nRestart Codai afterwards.", Choices).Draw(console);

        var output = writer.ToString();
        output.Should().Contain("Update Codai").And.Contain("esc").And.Contain("Codai 2.3.0 is available.")
            .And.Contain("Restart Codai afterwards.").And.Contain("> Update").And.Contain("Skip");
    }

    private static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);
}
