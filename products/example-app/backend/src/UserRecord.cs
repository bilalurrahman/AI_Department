namespace ExampleApp.Export;

/// <summary>A record owned by a user. Slice 1 uses a minimal shape; extend per the spec.</summary>
public sealed record UserRecord(int Id, string OwnerUserId, string Name);
