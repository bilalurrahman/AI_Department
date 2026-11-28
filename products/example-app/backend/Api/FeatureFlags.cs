namespace ExampleApp.Api;

/// <summary>Minimal config-backed feature flags. Reads "FeatureFlags:&lt;key&gt;"; default off (fail safe).</summary>
public interface IFeatureFlags
{
    bool IsEnabled(string key);
}

public sealed class ConfigFeatureFlags(IConfiguration config) : IFeatureFlags
{
    public bool IsEnabled(string key) => config.GetValue<bool?>($"FeatureFlags:{key}") ?? false;
}
