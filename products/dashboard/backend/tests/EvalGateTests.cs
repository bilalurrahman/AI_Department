using Dashboard.Features.Pipeline;
using Xunit;

namespace Dashboard.Tests;

internal sealed class FakeEvalRunner(bool ok, string stdout, string? error = null) : IEvalRunner
{
    public int Calls { get; private set; }

    public Task<(bool Ok, string Stdout, string? Error)> RunAsync(CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult((ok, stdout, error));
    }
}

public class EvalGateTests
{
    private const string Summary =
        """{"total":32,"passed":31,"failed":1,"pass_rate_pct":96,"tasks":"""
        + """[{"task":"GT-024-spec-status","status":"fail","detail":"spec status: 009(no Status:)"},"""
        + """{"task":"GT-027-restore-test-exists","status":"pass","detail":"ok"}]}""";

    private static Task<EvalRun> Run(IEvalRunner runner) =>
        new RunEvalsHandler(runner).Handle(new RunEvals());

    [Fact]
    public async Task Reads_the_summary_the_script_prints()
    {
        var result = await Run(new FakeEvalRunner(true, Summary));

        Assert.True(result.Ran);
        Assert.Equal(32, result.Total);
        Assert.Equal(31, result.Passed);
        Assert.Equal(1, result.Failed);
        Assert.Equal(96, result.PassRatePct);
        Assert.Equal("fail", result.Tasks[0].Status);
        Assert.Contains("009", result.Tasks[0].Detail);
        Assert.Null(result.Error);
    }

    // The human-readable report goes to stderr, but anything else could appear on stdout later.
    // Taking the last JSON line means a banner does not break the parse.
    [Fact]
    public async Task Ignores_anything_printed_before_the_summary()
    {
        var result = await Run(new FakeEvalRunner(true, $"warning: slow\n\n{Summary}\n"));

        Assert.Equal(32, result.Total);
    }

    // "Ran and failed" and "could not run" are different answers. A failing suite is the normal
    // case the view exists to show; collapsing it into an error would hide which task failed.
    [Fact]
    public async Task A_failing_suite_is_a_result_not_an_error()
    {
        var result = await Run(new FakeEvalRunner(true, Summary));

        Assert.True(result.Ran);
        Assert.Equal(1, result.Failed);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Reports_a_suite_that_could_not_run_as_not_run()
    {
        var result = await Run(new FakeEvalRunner(false, "", "bash was not found"));

        Assert.False(result.Ran);
        Assert.Equal("bash was not found", result.Error);
        Assert.Equal(0, result.Total);
        Assert.Empty(result.Tasks);
    }

    [Fact]
    public async Task Reports_output_with_no_summary_rather_than_inventing_zero_failures()
    {
        var result = await Run(new FakeEvalRunner(true, "-- Evals: 32/32 passed --\n"));

        Assert.False(result.Ran);
        Assert.Contains("no JSON summary", result.Error);
    }

    [Fact]
    public async Task Reports_an_unreadable_summary_rather_than_throwing()
    {
        var result = await Run(new FakeEvalRunner(true, """{"total":"many"}"""));

        Assert.False(result.Ran);
        Assert.Contains("could not be read", result.Error);
    }

    [Fact]
    public async Task Runs_the_suite_exactly_once_per_request()
    {
        var runner = new FakeEvalRunner(true, Summary);

        await Run(runner);

        Assert.Equal(1, runner.Calls);
    }
}
