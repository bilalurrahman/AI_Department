using Dashboard.Features.Products;
using Dashboard.Infrastructure;
using Xunit;

namespace Dashboard.Tests;

public class HardRuleTests
{
    private static (IReadOnlyList<HardRule> Rules, string State) Parse(string markdown) =>
        GetProductPanelHandler.Rules(markdown.Split('\n'));

    [Fact]
    public void Reads_the_rules_under_the_hard_rules_heading()
    {
        var (rules, state) = Parse("""
        ## Purpose

        - **Not a rule.** This bullet is in another section.

        ## Hard rules for this product

        - **Never store a status.** Every state is derived from an issue or a spec.
        - **Never bind anything but `127.0.0.1`.** It runs with the owner's credentials.

        ## Coding standards

        - **Also not a rule.** Different section.
        """);

        Assert.Equal(2, rules.Count);
        Assert.Equal("Never store a status.", rules[0].Headline);
        Assert.Equal("Every state is derived from an issue or a spec.", rules[0].Detail);
        Assert.Equal("Never bind anything but `127.0.0.1`.", rules[1].Headline);
        Assert.Equal("2 rules from CLAUDE.md", state);
    }

    // The reason a rule exists usually starts after the first line break. Truncating there would
    // leave the headline with no why, which is the half that stops it being "fixed".
    [Fact]
    public void Joins_a_bullet_that_wraps_over_several_lines()
    {
        var (rules, _) = Parse("""
        ## Hard rules

        - **A missing workflow run is `null`, never a failure.** `gh run list` is capped, so an
          older merge legitimately has no run. Reporting that as red would make the dashboard
          untrustworthy.
        """);

        Assert.Single(rules);
        Assert.Contains("capped", rules[0].Detail);
        Assert.Contains("untrustworthy", rules[0].Detail);
    }

    [Fact]
    public void Keeps_a_bullet_with_no_bold_lead_in()
    {
        var (rules, _) = Parse("""
        ## Hard rules

        - Small PRs: one concern.
        """);

        Assert.Equal("Small PRs: one concern.", rules[0].Headline);
        Assert.Equal("", rules[0].Detail);
    }

    // Three different facts. An empty list for all of them would read as "this product has no
    // rules" when the truth is "nobody wrote them down".
    [Fact]
    public void Says_there_is_no_hard_rules_section_rather_than_returning_nothing()
    {
        var (rules, state) = Parse("""
        ## Purpose

        A product.

        ## Commands

        - Build: `dotnet build`
        """);

        Assert.Empty(rules);
        Assert.Contains("no \"Hard rules\" section", state);
    }

    [Fact]
    public void Says_the_section_is_empty_when_it_has_no_bullets()
    {
        var (rules, state) = Parse("""
        ## Hard rules for this product

        Nothing written down yet.

        ## Workflow
        """);

        Assert.Empty(rules);
        Assert.Contains("is empty", state);
    }

    [Fact]
    public void Handles_crlf_line_endings()
    {
        var (rules, _) = GetProductPanelHandler.Rules(
            ["## Hard rules\r", "\r", "- **A rule.** Its reason.\r"]);

        Assert.Equal("A rule.", rules[0].Headline);
    }
}

public class ProductTouchTests
{
    private static GhPull Pull(params string[] paths) =>
        new(1, "t", "OPEN", null, null, null, null, paths.Select(p => new GhFile(p)).ToList(), null);

    [Theory]
    [InlineData("products/songs/backend/src/X.cs", true)]
    [InlineData("products/songs/README.md", true)]
    [InlineData("products/songs-archive/backend/X.cs", false)]  // prefix, not the product
    [InlineData("products/shortener/backend/X.cs", false)]
    [InlineData("docs/specs/007-x.md", false)]
    [InlineData("products/songs", false)]                        // the directory itself, no file
    public void Matches_a_pull_request_to_a_product_by_path(string path, bool touches) =>
        Assert.Equal(touches, GetProductPanelHandler.Touches(Pull(path), "songs"));

    [Fact]
    public void Matches_regardless_of_casing()
    {
        Assert.True(GetProductPanelHandler.Touches(Pull("products/Songs/backend/X.cs"), "songs"));
    }
}
