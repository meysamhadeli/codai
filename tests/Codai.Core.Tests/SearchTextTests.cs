using FluentAssertions;

namespace Codai.Core.Tests;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("auto compact", "Auto-compact window", "Set context budget")]
    [InlineData("lookup context7", "context7", "Documentation lookup")]
    [InlineData("  auto  ", "Auto-compact window", "")]
    [InlineData("", "anything", "")]
    [InlineData("   ", "anything", "")]
    public void Every_term_matches_some_field_case_insensitively(string query, string first, string second)
    {
        SearchText.Matches(query, first, second).Should().BeTrue();
    }

    [Theory]
    [InlineData("auto missing", "Auto-compact window", "Set context budget")]
    [InlineData("zzz", "Auto-compact window", "Set context budget")]
    public void Query_fails_when_any_term_is_absent(string query, string first, string second)
    {
        SearchText.Matches(query, first, second).Should().BeFalse();
    }

    [Fact]
    public void Label_matches_hide_rows_that_only_match_in_description()
    {
        var rows = new[] { (Label: "Use your own provider", Detail: "API credentials"), (Label: "Continue with ChatGPT", Detail: "Use your account plan") };

        var matches = SearchText.Filter("us", rows, row => [row.Label], row => [row.Detail]);

        matches.Should().ContainSingle().Which.Label.Should().Be("Use your own provider");
    }

    [Fact]
    public void Falls_back_to_secondary_fields_when_no_label_matches()
    {
        var rows = new[] { (Label: "Continue with ChatGPT", Detail: "Use your account plan") };

        SearchText.Filter("account", rows, row => [row.Label], row => [row.Detail]).Should().ContainSingle();
    }

    [Fact]
    public void Empty_query_returns_every_row()
    {
        var rows = new[] { "a", "b" };

        SearchText.Filter("  ", rows, row => [row], row => []).Should().HaveCount(2);
    }
}
