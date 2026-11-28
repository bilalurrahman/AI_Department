# Onboarding notes — second product (shortener)

Phase 3 requires onboarding a second product from the template and **recording what was painful, then
fixing the template**. This is that record.

## What went smoothly

- `cp -r templates/product-template products/shortener` gave a complete product (backend, db, infra,
  frontend stub, CI/CD workflows, CLAUDE.md).
- The repo CI `dotnet` job auto-discovered `products/shortener/backend/tests/*.Tests.csproj` — no CI
  edit needed to get the new product gated.
- Adding a feature behind a flag followed the same pattern as example-app.

## Friction found → fix applied to the template

1. **Tests couldn't run on a newer-only .NET runtime.** The template targeted `net8.0` with no
   roll-forward, so `dotnet test` failed on a box with only a newer runtime installed.
   → Added `<RollForward>Major</RollForward>` to the template's `App.csproj` and `App.Tests.csproj`.
2. **Template test file didn't compile.** `HealthTests.cs` used `[Fact]`/`Assert`/`Task` but was
   missing `using Xunit;` (and relied on implicit usings that weren't enabled).
   → Added `using Xunit;` and enabled `<ImplicitUsings>` in `App.Tests.csproj`.
3. **`/health` returned 500 under the in-memory TestServer on a newer runtime.**
   `Results.Ok(object)` needs `PipeWriter.UnflushedBytes`, which the net8 TestServer pipe doesn't
   implement under a newer runtime (same issue hit in example-app slice 4).
   → Template `/health` now returns a JSON **string** via `Results.Content`.
4. **`App.sln` fought the rename.** The shipped solution hard-codes the `App` project names/GUIDs, so
   renaming the project to the product name breaks it.
   → For this product the `.sln` was removed (the CI job and `dotnet test` work from the test
     project directly). Template guidance updated: regenerate the solution after renaming, or skip it.

## Still manual (inherent to templating, documented not automated)

- Rename the `App` project/namespace to the product name across `*.csproj`, `Program.cs`,
  `FeatureFlags.cs`, and the test namespace.
- Fill `CLAUDE.md` (Purpose, Architecture) and the `README`.

Net: a second product reached a tested, CI-gated feature in a single pass; the four template fixes
above mean the next onboarding won't hit items 1–4.
