namespace ExampleApp.Api;

/// <summary>Body of POST /auth/step-up. Bound case-insensitively from JSON.</summary>
public sealed record StepUpRequest(string? UserId, string? Password);
