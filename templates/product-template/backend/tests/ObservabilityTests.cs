using App.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace App.Tests;

public class ObservabilityTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public ObservabilityTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public void Exception_handler_is_registered()
    {
        // "No exception escapes an endpoint unhandled" is only true if the handler is wired.
        Assert.Contains(_factory.Services.GetServices<IExceptionHandler>(),
            h => h is UnhandledExceptionHandler);
    }

    [Fact]
    public async Task Unhandled_exception_is_logged_as_an_error_with_the_trace_id()
    {
        var log = new CapturingLogger();
        var handler = new UnhandledExceptionHandler(log);

        var ctx = new DefaultHttpContext { TraceIdentifier = "trace-42" };
        ctx.Request.Method = "POST";
        ctx.Request.Path = "/boom";

        var handled = await handler.TryHandleAsync(ctx, new InvalidOperationException("secret schema detail"), default);

        // false, so the standard ProblemDetails 500 is written and the exception message stays
        // out of the response body.
        Assert.False(handled);
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("/boom", entry.Message);
        Assert.Contains("trace-42", entry.Message);
    }

    [Fact]
    public async Task Request_pipeline_still_serves_with_observability_in_front()
    {
        // UseExceptionHandler + the trace-id scope + request logging sit ahead of every route.
        var res = await _factory.CreateClient().GetAsync("/");
        res.EnsureSuccessStatusCode();
    }

    private sealed record Entry(LogLevel Level, string Message);

    private sealed class CapturingLogger : ILogger<UnhandledExceptionHandler>
    {
        public List<Entry> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => new NoScope();
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add(new Entry(logLevel, formatter(state, exception)));

        private sealed class NoScope : IDisposable
        {
            public void Dispose() { }
        }
    }
}
