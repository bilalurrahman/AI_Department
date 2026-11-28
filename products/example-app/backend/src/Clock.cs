namespace ExampleApp.Export;

/// <summary>Abstracts "now" so expiry is testable. Production uses SystemClock.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
