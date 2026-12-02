using Dashboard.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Dashboard.Tests;

/// <summary>
/// The argv boundary. Spec 008's test plan requires this to exist before anything is written to
/// GitHub, because titles and bodies that reach `gh` come from whoever typed them.
/// </summary>
public sealed class GhArgvTests
{
    [Fact]
    public void Never_uses_a_shell()
    {
        var psi = GhCli.StartInfo(["issue", "list"]);
        Assert.False(psi.UseShellExecute);
        Assert.Equal("gh", psi.FileName);
        // Arguments and ArgumentList are mutually exclusive in .NET; a non-empty Arguments string
        // would mean something built a command line by concatenation.
        Assert.Equal("", psi.Arguments);
    }

    // Each of these is a single value. If any were ever concatenated into one command string, a
    // shell would treat them as a command separator, a substitution or a new line.
    [Theory]
    [InlineData("search'; DROP TABLE x --")]
    [InlineData("$(whoami)")]
    [InlineData("`id`")]
    [InlineData("a && rm -rf /")]
    [InlineData("two\nlines")]
    [InlineData("quote\" and 'quote")]
    [InlineData("--not-a-flag")]
    public void Passes_a_hostile_value_through_as_exactly_one_argument(string value)
    {
        var psi = GhCli.StartInfo(["issue", "create", "--title", value]);

        Assert.Equal(4, psi.ArgumentList.Count);
        Assert.Equal(value, psi.ArgumentList[3]);
        Assert.Equal(["issue", "create", "--title", value], psi.ArgumentList);
    }

    [Fact]
    public async Task An_empty_argument_list_fails_instead_of_running_gh()
    {
        var result = await new GhCli(new NullLogger<GhCli>()).RunAsync([]);
        Assert.False(result.Ok);
        Assert.Equal("no arguments", result.Error);
    }
}
