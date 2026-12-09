using Codai.Cli.Ui;
using FluentAssertions;

namespace Codai.Session.Tests;

public class SettingsIconTests
{
    private static readonly string[] SettingsCommands =
    [
        "/session", "/new", "/connect", "/models", "/agents", "/autocompact", "/skills", "/mcps",
        "/plugins", "/diff", "/themes", "/update", "/help", ":docs", "/exit",
    ];

    [Fact]
    public void Every_settings_section_has_its_own_nerd_font_icon()
    {
        var glyphs = SettingsCommands
            .Select(command => TerminalIcons.For(TerminalIcons.Command(command), unicode: true, nerdFont: true))
            .ToList();

        glyphs.Should().OnlyHaveUniqueItems();
    }
}
