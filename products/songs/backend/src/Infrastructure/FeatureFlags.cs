namespace Songs.Infrastructure;

/// <summary>
/// Minimal feature-flag abstraction. Every risky change ships behind a flag (DoD + PLAYBOOK §5).
/// Backed by config in dev; swap for a managed flag service (e.g. Azure App Configuration) later.
/// </summary>
public interface IFeatureFlags
{
    bool IsEnabled(string key);
}

public sealed class ConfigFeatureFlags : IFeatureFlags
{
    private readonly IConfiguration _config;
    public ConfigFeatureFlags(IConfiguration config) => _config = config;

    // Reads "FeatureFlags:<key>" = true/false. Default off (fail safe).
    public bool IsEnabled(string key) =>
        _config.GetValue<bool?>($"FeatureFlags:{key}") ?? false;
}
