using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dashboard.Features.Pipeline;
using Dashboard.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace Dashboard.Tests;

/// <summary>
/// A `gh` that answers from a script instead of the network. Spec 008's test plan requires this:
/// a test that shelled out to the real `gh` would break CI the first time a token expired, and
/// would depend on the live state of this repository.
/// </summary>
internal sealed class FakeGh(bool available = true) : IGh
{
    public bool Available { get; } = available;
    public List<IReadOnlyList<string>> Calls { get; } = [];
    public Dictionary<string, string> Responses { get; } = [];
    public string? ForcedError { get; set; }

    public Task<GhResult> RunAsync(IReadOnlyList<string> args, CancellationToken ct = default)
    {
        Calls.Add(args);
        if (!Available) return Task.FromResult(GhResult.Failed("gh not available"));
        if (ForcedError is not null) return Task.FromResult(GhResult.Failed(ForcedError));
        var kind = args.Count > 0 ? args[0] : "";
        return Task.FromResult(new GhResult(true, Responses.GetValueOrDefault(kind, "[]"), null));
    }
}

public sealed class EndpointTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dashapp-" + Guid.NewGuid().ToString("N"));
    private readonly FakeGh _gh = new();

    public EndpointTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs", "specs"));
        Directory.CreateDirectory(Path.Combine(_root, "docs", "department"));
        Directory.CreateDirectory(Path.Combine(_root, "products", "songs", "backend"));
        Directory.CreateDirectory(Path.Combine(_root, "products", "songs", "frontend"));
        Directory.CreateDirectory(Path.Combine(_root, "products", "shortener", "backend"));
        Directory.CreateDirectory(Path.Combine(_root, "scripts"));

        Write("docs/specs/000-template.md", "# Spec NNN: <title>\nStatus: Draft\n");
        Write("docs/specs/006-favourite-songs.md", """
            # Spec 006: Favourite songs
            Status: Shipped
            Owner: bilal   Product: Songs   Date: 2026-11-29
            Ticket: #24 (<https://example.invalid/24>)
            """);
        Write("docs/specs/009-ghost.md", """
            # Spec 009: A spec for a product that does not exist
            Status: Draft
            Owner: bilal   Product: nosuchproduct   Date: 2026-12-02
            Ticket: none (direct owner request)
            """);
        Write("products/songs/docker-compose.yml", "services:\n  db:\n    image: x\n  api:\n    image: y\n");
        Write("scripts/restore-test.sh", "case \"$product\" in\n  songs) db_default=Songs ;;\nesac\n");
        Write("docs/department/PROGRESS.md", "- [x] Done — 2026-12-02\n- [ ] Bicep IaC\n");
        Write("docs/department/golden-tasks.md", "**31 tasks as of 2026-12-02.** From the PLAYBOOK.");
    }

    private void Write(string relative, string content)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose()
    {
        // Microsoft.Data.Sqlite pools connections, so the file handle outlives the last
        // `using var connection`, and deleting the directory fails on Windows. Production never
        // deletes its database, so the pool is only a problem here.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private WebApplicationFactory<Program> App(IGh? gh = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("RepoRoot", _root);
            // Without this the test host would open the owner's real draft database at
            // ~/.config/ai-department/dashboard.db and write to it.
            b.UseSetting("AI_DEPT_DASHBOARD_DB", Path.Combine(_root, "drafts.db"));
            b.ConfigureServices(s =>
            {
                s.RemoveAll<IGh>();
                s.AddSingleton(gh ?? _gh);
            });
        });

    [Fact]
    public async Task Health_answers_ok()
    {
        using var client = App().CreateClient();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"status\":\"ok\"", await response.Content.ReadAsStringAsync());
    }

    // Spec 011. The dashboard re-reads itself every minute, and the snapshot is cached for exactly
    // that long — so the Refresh button has to be able to drop the cache, or a click inside the
    // minute re-renders the same numbers and looks broken.
    [Fact]
    public async Task Refresh_drops_the_cached_snapshot_so_the_next_read_asks_gh_again()
    {
        using var client = App().CreateClient();

        await client.GetAsync("/api/journey");
        var afterFirst = _gh.Calls.Count;
        Assert.True(afterFirst > 0);

        // Second read inside the TTL: served from cache, no new process.
        await client.GetAsync("/api/journey");
        Assert.Equal(afterFirst, _gh.Calls.Count);

        var refresh = await client.PostAsync("/api/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        // It clears, it does not fetch: the reads that follow the click do the work.
        Assert.Equal(afterFirst, _gh.Calls.Count);

        await client.GetAsync("/api/journey");
        Assert.True(_gh.Calls.Count > afterFirst);
    }

    [Fact]
    public async Task Lists_every_product_on_disk_with_what_it_has()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var products = view.GetProperty("products").EnumerateArray().ToList();

        Assert.Equal(["shortener", "songs"], products.Select(p => p.GetProperty("name").GetString()));

        var songs = products.Single(p => p.GetProperty("name").GetString() == "songs");
        Assert.True(songs.GetProperty("hasFrontend").GetBoolean());
        Assert.True(songs.GetProperty("hasComposeStack").GetBoolean());
        Assert.True(songs.GetProperty("hasDatabase").GetBoolean());
        Assert.True(songs.GetProperty("hasRestoreTest").GetBoolean());

        // No compose stack, so no database and no restore test is expected — GT-027's scoping.
        var shortener = products.Single(p => p.GetProperty("name").GetString() == "shortener");
        Assert.False(shortener.GetProperty("hasComposeStack").GetBoolean());
        Assert.False(shortener.GetProperty("hasDatabase").GetBoolean());
    }

    [Fact]
    public async Task Attaches_a_spec_to_its_product_case_insensitively()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var songs = view.GetProperty("products").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == "songs");

        // The spec says "Songs", the directory is "songs".
        var specs = songs.GetProperty("specs").EnumerateArray().ToList();
        Assert.Single(specs);
        Assert.Equal(6, specs[0].GetProperty("number").GetInt32());
    }

    // A spec whose Product: matches nothing is shown, not dropped: silently discarding it is how
    // a typo'd header becomes invisible.
    [Fact]
    public async Task Reports_a_spec_that_names_no_known_product_as_an_orphan()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var orphans = view.GetProperty("orphans").EnumerateArray().ToList();
        Assert.Single(orphans);
        Assert.Equal(9, orphans[0].GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task The_template_is_not_listed_as_a_spec()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/products");
        var all = view.GetProperty("products").EnumerateArray()
            .SelectMany(p => p.GetProperty("specs").EnumerateArray())
            .Concat(view.GetProperty("orphans").EnumerateArray())
            .Select(s => s.GetProperty("number").GetInt32());
        Assert.DoesNotContain(0, all);
    }

    [Fact]
    public async Task Reports_the_department_checklist()
    {
        using var client = App().CreateClient();
        var state = await client.GetFromJsonAsync<JsonElement>("/api/department");

        Assert.Equal(1, state.GetProperty("counts").GetProperty("done").GetInt32());
        Assert.Equal(1, state.GetProperty("counts").GetProperty("todo").GetInt32());
        Assert.Equal(31, state.GetProperty("goldenTasks").GetInt32());
        Assert.Single(state.GetProperty("unfinished").EnumerateArray());
    }

    [Fact]
    public async Task Builds_a_journey_from_an_issue_its_spec_and_its_pull_request()
    {
        _gh.Responses["issue"] = """
            [{"number":24,"title":"create an app to add favourite songs","state":"CLOSED",
              "body":"", "createdAt":"2026-11-29T00:00:00Z","closedAt":null,"labels":[]}]
            """;
        _gh.Responses["pr"] = """
            [{"number":28,"title":"feat(songs): Angular UI","state":"MERGED","body":"Closes #24.",
              "url":"https://example.invalid/28","mergedAt":"2026-11-30T00:00:00Z",
              "createdAt":"2026-11-30T00:00:00Z","files":[{"path":"products/songs/frontend/x.ts"}],
              "mergeCommit":{"oid":"deadbeef"}}]
            """;
        _gh.Responses["run"] = """
            [{"workflowName":"CI","conclusion":"success","status":"completed",
              "headSha":"deadbeef","event":"push","url":"https://example.invalid/r",
              "createdAt":"2026-11-30T00:00:00Z"}]
            """;

        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/journey");

        Assert.True(view.GetProperty("gitHubAvailable").GetBoolean());
        var items = view.GetProperty("items").EnumerateArray().ToList();

        var item = items.Single(i =>
            i.GetProperty("issueNumber").ValueKind != JsonValueKind.Null
            && i.GetProperty("issueNumber").GetInt32() == 24);

        Assert.Equal("songs", item.GetProperty("product").GetString());
        Assert.Equal(6, item.GetProperty("spec").GetProperty("number").GetInt32());
        Assert.Equal([28], item.GetProperty("pulls").EnumerateArray()
            .Select(p => p.GetProperty("number").GetInt32()));
        Assert.Equal("Shipped", item.GetProperty("furthest").GetString());
        Assert.All(item.GetProperty("stages").EnumerateArray(),
            s => Assert.True(s.GetProperty("reached").GetBoolean()));
    }

    // Spec 006 is attached to issue #24, so it must not also appear as a spec-only item.
    [Fact]
    public async Task A_spec_attached_to_an_issue_is_not_listed_twice()
    {
        _gh.Responses["issue"] = """
            [{"number":24,"title":"x","state":"CLOSED","body":"","createdAt":null,"closedAt":null,"labels":[]}]
            """;

        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/journey");
        var withSpec6 = view.GetProperty("items").EnumerateArray()
            .Count(i => i.GetProperty("spec").ValueKind != JsonValueKind.Null
                        && i.GetProperty("spec").GetProperty("number").GetInt32() == 6);
        Assert.Equal(1, withSpec6);
    }

    // The four specs the owner asked for directly have no issue. A view whose job is to show
    // everything cannot drop them.
    [Fact]
    public async Task A_spec_with_no_issue_still_appears()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/journey");
        var sources = view.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("source").GetString()).ToList();
        Assert.Contains("spec", sources);
        Assert.Equal(2, sources.Count);
    }

    [Fact]
    public async Task Filters_the_journey_by_product()
    {
        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/journey?product=SONGS");
        var items = view.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(items);
        Assert.Equal("songs", items[0].GetProperty("product").GetString());
    }

    // The failure mode that matters: everything read from disk must still render, and the GitHub
    // half must say it could not be asked rather than showing an empty list.
    [Fact]
    public async Task Still_serves_the_file_derived_view_when_gh_is_unavailable()
    {
        using var app = App(new FakeGh(available: false));
        using var client = app.CreateClient();

        var products = await client.GetFromJsonAsync<JsonElement>("/api/products");
        Assert.Equal(2, products.GetProperty("products").GetArrayLength());

        var journey = await client.GetFromJsonAsync<JsonElement>("/api/journey");
        Assert.False(journey.GetProperty("gitHubAvailable").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(journey.GetProperty("gitHubError").GetString()));

        // The specs are still there, and Build says why it is empty.
        var item = journey.GetProperty("items").EnumerateArray().First();
        var build = item.GetProperty("stages").EnumerateArray()
            .Single(s => s.GetProperty("stage").GetString() == "Build");
        Assert.Equal("could not reach GitHub", build.GetProperty("evidence").GetString());
    }

    [Fact]
    public async Task A_gh_error_is_reported_rather_than_read_as_empty_data()
    {
        _gh.ForcedError = "could not resolve host: github.com";

        using var client = App().CreateClient();
        var view = await client.GetFromJsonAsync<JsonElement>("/api/journey");

        Assert.False(view.GetProperty("gitHubAvailable").GetBoolean());
        Assert.Contains("github.com", view.GetProperty("gitHubError").GetString());
    }

    [Fact]
    public async Task Asks_gh_for_issues_pull_requests_and_runs_with_an_explicit_limit()
    {
        using var client = App().CreateClient();
        await client.GetAsync("/api/journey");

        Assert.Contains(_gh.Calls, c => c[0] == "issue" && c.Contains("--limit"));
        Assert.Contains(_gh.Calls, c => c[0] == "pr" && c.Contains("--limit"));
        Assert.Contains(_gh.Calls, c => c[0] == "run" && c.Contains("--limit"));
        // mergeCommit is what lets a run conclusion attach to a real commit instead of a guess.
        Assert.Contains(_gh.Calls, c => c[0] == "pr" && c.Any(a => a.Contains("mergeCommit")));
    }

    // ---- slice 3: the pipeline and the release notes ---------------------------------------

    [Fact]
    public async Task Pipeline_groups_the_runs_and_names_the_eval_gate()
    {
        _gh.Responses["run"] = """
        [{"workflowName":"CI","conclusion":"failure","status":"completed","headSha":"a1",
          "event":"push","url":"https://example.invalid/1","createdAt":"2026-12-02T10:00:00Z",
          "headBranch":"main","displayTitle":"feat: x"},
         {"workflowName":"Evals (golden tasks)","conclusion":"success","status":"completed",
          "headSha":"a1","event":"push","url":"https://example.invalid/2",
          "createdAt":"2026-12-02T09:00:00Z","headBranch":"main","displayTitle":"feat: x"}]
        """;
        using var app = App();

        var json = await app.CreateClient().GetFromJsonAsync<JsonElement>("/api/pipeline");

        Assert.Equal(2, json.GetProperty("workflows").GetArrayLength());
        Assert.Equal("success", json.GetProperty("evalGate").GetProperty("result").GetString());
        Assert.True(json.GetProperty("gitHubAvailable").GetBoolean());
        // The window is stated, not implied: a workflow absent from the list has no recent run.
        Assert.Contains("40 runs", json.GetProperty("window").GetString());
    }

    [Fact]
    public async Task Pipeline_says_github_is_unreachable_rather_than_reporting_no_runs()
    {
        using var app = App(new FakeGh(available: false));

        var json = await app.CreateClient().GetFromJsonAsync<JsonElement>("/api/pipeline");

        Assert.False(json.GetProperty("gitHubAvailable").GetBoolean());
        Assert.Equal(0, json.GetProperty("workflows").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("gitHubError").GetString()));
    }

    [Fact]
    public async Task Release_notes_group_merged_pull_requests()
    {
        _gh.Responses["pr"] = """
        [{"number":28,"title":"feat(songs): the Angular UI","state":"MERGED","body":"spec 006",
          "url":"https://example.invalid/28","mergedAt":"2026-12-01T10:00:00Z",
          "createdAt":"2026-11-30T10:00:00Z",
          "files":[{"path":"products/songs/frontend/src/x.ts"}],"mergeCommit":{"oid":"a1"}},
         {"number":31,"title":"fix(waitlist): SQL test integrity","state":"MERGED","body":"",
          "url":"https://example.invalid/31","mergedAt":"2026-12-01T11:00:00Z",
          "createdAt":"2026-11-30T10:00:00Z",
          "files":[{"path":"products/waitlist/backend/tests/x.cs"}],"mergeCommit":{"oid":"a2"}},
         {"number":40,"title":"feat(songs): still open","state":"OPEN","body":"",
          "url":"https://example.invalid/40","mergedAt":null,
          "createdAt":"2026-12-02T10:00:00Z","files":[],"mergeCommit":null}]
        """;
        using var app = App();
        var client = app.CreateClient();

        var all = await client.GetFromJsonAsync<JsonElement>("/api/release-notes");

        Assert.Equal(2, all.GetProperty("total").GetInt32());
        Assert.Equal(1, all.GetProperty("features").GetArrayLength());
        Assert.Equal(1, all.GetProperty("fixes").GetArrayLength());
        Assert.Equal(6, all.GetProperty("features")[0].GetProperty("specNumber").GetInt32());
        Assert.Contains("no git tag", all.GetProperty("boundary").GetString());

        // Scoped by the paths the pull request touched, not by its `(scope)`.
        var songs = await client.GetFromJsonAsync<JsonElement>("/api/release-notes?product=songs");
        Assert.Equal(1, songs.GetProperty("total").GetInt32());
        Assert.Equal(0, songs.GetProperty("fixes").GetArrayLength());
    }

    // ---- slice 4: the product panel and the eval gate ---------------------------------------

    [Fact]
    public async Task Product_panel_returns_the_hard_rules_and_the_open_pull_requests()
    {
        File.WriteAllText(Path.Combine(_root, "products", "songs", "CLAUDE.md"), """
        ## Hard rules for this product

        - **Never let a test call the live iTunes API.** It would break CI on an outage.

        ## Workflow
        """);
        _gh.Responses["pr"] = """
        [{"number":41,"title":"feat(songs): open work","state":"OPEN","body":"","url":"u41",
          "mergedAt":null,"createdAt":"2026-12-02T10:00:00Z",
          "files":[{"path":"products/songs/backend/src/X.cs"}],"mergeCommit":null},
         {"number":28,"title":"feat(songs): merged","state":"MERGED","body":"","url":"u28",
          "mergedAt":"2026-12-01T10:00:00Z","createdAt":"2026-11-30T10:00:00Z",
          "files":[{"path":"products/songs/frontend/src/x.ts"}],"mergeCommit":{"oid":"a1"}},
         {"number":31,"title":"fix(waitlist): other product","state":"OPEN","body":"","url":"u31",
          "mergedAt":null,"createdAt":"2026-12-02T10:00:00Z",
          "files":[{"path":"products/waitlist/backend/X.cs"}],"mergeCommit":null}]
        """;
        using var app = App();

        var json = await app.CreateClient().GetFromJsonAsync<JsonElement>("/api/products/songs");

        Assert.Equal("songs", json.GetProperty("name").GetString());
        Assert.Equal(1, json.GetProperty("rules").GetArrayLength());
        Assert.Contains("iTunes", json.GetProperty("rules")[0].GetProperty("headline").GetString());
        // Only this product's pull requests, matched on the paths they touched.
        Assert.Equal(1, json.GetProperty("openPulls").GetArrayLength());
        Assert.Equal(41, json.GetProperty("openPulls")[0].GetProperty("number").GetInt32());
        Assert.Equal(1, json.GetProperty("mergedCount").GetInt32());
    }

    // A product with no CLAUDE.md and one with no rules section are different facts, and neither
    // is "this product has no rules".
    [Fact]
    public async Task Product_panel_says_why_there_are_no_rules()
    {
        using var app = App();

        var json = await app.CreateClient().GetFromJsonAsync<JsonElement>("/api/products/shortener");

        Assert.Empty(json.GetProperty("rules").EnumerateArray());
        Assert.Contains("no CLAUDE.md", json.GetProperty("rulesState").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("rulesPath").ValueKind);
    }

    // The name reaches a file path. It is matched against the directories on disk, so anything
    // else is a 404 rather than a read.
    [Theory]
    [InlineData("/api/products/nope")]
    [InlineData("/api/products/..")]
    [InlineData("/api/products/%2e%2e%2f%2e%2e%2fsecrets")]
    public async Task Product_panel_refuses_a_name_that_is_not_a_product(string url)
    {
        using var app = App();

        var response = await app.CreateClient().GetAsync(url);

        Assert.True(
            response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
            $"{url} returned {(int)response.StatusCode}");
    }

    [Fact]
    public async Task Running_the_evals_returns_the_suite_result()
    {
        using var app = AppWithEvals(new FakeEvalRunner(
            true, """{"total":32,"passed":32,"failed":0,"pass_rate_pct":100,"tasks":[]}"""));

        var response = await app.CreateClient().PostAsync("/api/evals/run", null);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(json.GetProperty("ran").GetBoolean());
        Assert.Equal(32, json.GetProperty("total").GetInt32());
        Assert.Equal(100, json.GetProperty("passRatePct").GetInt32());
    }

    // "Could not run" is not "ran and passed with nothing in it".
    [Fact]
    public async Task A_suite_that_could_not_run_is_not_reported_as_a_pass()
    {
        using var app = AppWithEvals(new FakeEvalRunner(false, "", "bash was not found"));

        var response = await app.CreateClient().PostAsync("/api/evals/run", null);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False(json.GetProperty("ran").GetBoolean());
        Assert.Equal("bash was not found", json.GetProperty("error").GetString());
    }

    private WebApplicationFactory<Program> AppWithEvals(IEvalRunner runner) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("RepoRoot", _root);
            b.UseSetting("AI_DEPT_DASHBOARD_DB", Path.Combine(_root, "drafts.db"));
            b.ConfigureServices(s =>
            {
                s.RemoveAll<IGh>();
                s.AddSingleton<IGh>(_gh);
                // Without this the test host would run the real suite — seconds per test, and a
                // dependency on the repository's live state.
                s.RemoveAll<IEvalRunner>();
                s.AddSingleton(runner);
            });
        });

    // ---- promotion must not lose the product ------------------------------------------------

    // Found by promoting a real draft (#114): the repository has no `product:*` labels, so promote
    // skips them, the issue carries no evidence of which product it is about, and the item came
    // back `unassigned` — gone from the tab the owner filed it against. That is the whole workflow.
    [Fact]
    public async Task A_promoted_draft_keeps_the_product_it_was_filed_against()
    {
        _gh.Responses["label"] = "[]";                       // as this repository really is
        _gh.Responses["issue"] = """
        [{"number":114,"title":"throwaway","state":"OPEN","body":"","createdAt":"2026-12-02T12:00:00Z",
          "closedAt":null,"labels":[]}]
        """;
        using var app = App();
        var client = app.CreateClient();

        var created = await client.PostAsJsonAsync("/api/drafts",
            new { title = "search breaks", body = "", product = "songs", kind = "bug" });
        var draft = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = draft.GetProperty("id").GetInt64();

        // `gh issue create` prints the new issue's URL; the handler parses the number from it.
        _gh.Responses["issue"] = "https://github.test/owner/repo/issues/114";
        var promoted = await client.PostAsync($"/api/drafts/{id}/promote", null);
        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);

        _gh.Responses["issue"] = """
        [{"number":114,"title":"search breaks","state":"OPEN","body":"","createdAt":"2026-12-02T12:00:00Z",
          "closedAt":null,"labels":[]}]
        """;
        var journey = await client.GetFromJsonAsync<JsonElement>("/api/journey?product=songs");

        var items = journey.GetProperty("items").EnumerateArray().ToList();
        var item = Assert.Single(items, i => i.GetProperty("issueNumber").ValueKind != JsonValueKind.Null
            && i.GetProperty("issueNumber").GetInt32() == 114);
        Assert.Equal("issue", item.GetProperty("source").GetString());
        Assert.Equal("songs", item.GetProperty("product").GetString());
    }

    // If the owner does create the labels, that is the GitHub-native answer and it wins over the
    // draft's record of what they typed.
    [Fact]
    public async Task A_product_label_on_the_issue_decides_the_product()
    {
        _gh.Responses["issue"] = """
        [{"number":200,"title":"labelled","state":"OPEN","body":"","createdAt":"2026-12-02T12:00:00Z",
          "closedAt":null,"labels":[{"name":"type:bug"},{"name":"product:shortener"}]}]
        """;
        using var app = App();

        var journey = await app.CreateClient()
            .GetFromJsonAsync<JsonElement>("/api/journey?product=shortener");

        var items = journey.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, i => i.GetProperty("issueNumber").ValueKind != JsonValueKind.Null
            && i.GetProperty("issueNumber").GetInt32() == 200);
    }
}
