using Dashboard.Features.Drafts;
using Dashboard.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Dashboard.Tests;

public sealed class DraftTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "drafts-" + Guid.NewGuid().ToString("N"));
    private readonly DraftStore _store;
    private readonly RepoFiles _files;
    private readonly FakeGh _gh = new();

    public DraftTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "repo", "products", "songs"));
        Directory.CreateDirectory(Path.Combine(_dir, "repo", "products", "waitlist"));
        Directory.CreateDirectory(Path.Combine(_dir, "repo", "docs", "specs"));
        _store = new DraftStore(Path.Combine(_dir, "nested", "dashboard.db"));
        _files = new RepoFiles(Path.Combine(_dir, "repo"));
        _gh.Responses["label"] = """[{"name":"product:songs"},{"name":"type:bug"}]""";
    }

    public void Dispose()
    {
        // Microsoft.Data.Sqlite pools connections, so the file handle outlives the last
        // `using var connection`, and deleting the directory fails on Windows. Production never
        // deletes its database, so the pool is only a problem here.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private DraftHandlers Handlers() =>
        new(_store, _files, _gh, new GitHubReader(_gh, new MemoryCache(new MemoryCacheOptions())));

    private static NewDraft Input(
        string? title = "search breaks on an apostrophe",
        string? product = "songs",
        string? kind = "bug",
        string? body = "Searching for O'Brien returns nothing.") =>
        new(title, body, product, kind);

    // ---- storage -----------------------------------------------------------------------

    [Fact]
    public void Creates_the_database_directory_if_it_is_missing() =>
        Assert.True(File.Exists(Path.Combine(_dir, "nested", "dashboard.db")));

    [Fact]
    public void Stores_and_reads_back_a_draft()
    {
        var (draft, error) = Handlers().Handle(new CreateDraft(Input()));

        Assert.Null(error);
        Assert.NotNull(draft);
        Assert.Equal("search breaks on an apostrophe", draft.Title);
        Assert.Equal(DraftKind.Bug, draft.Kind);
        Assert.Equal("songs", draft.Product);
        Assert.False(draft.Promoted);
        Assert.Equal(draft, _store.Get(draft.Id));
    }

    [Fact]
    public void Lists_the_newest_draft_first()
    {
        var handlers = Handlers();
        handlers.Handle(new CreateDraft(Input(title: "first")));
        handlers.Handle(new CreateDraft(Input(title: "second")));
        Assert.Equal(["second", "first"], _store.All().Select(d => d.Title));
    }

    // ---- validation --------------------------------------------------------------------

    [Theory]
    [InlineData(null, "a title is required")]
    [InlineData("", "a title is required")]
    [InlineData("   ", "a title is required")]
    public void Refuses_an_empty_title(string? title, string expected)
    {
        var (draft, error) = Handlers().Handle(new CreateDraft(Input(title: title)));
        Assert.Null(draft);
        Assert.Equal(expected, error);
    }

    // The GitHub API silently drops a newline from an issue title, so the stored draft would stop
    // matching the issue it created.
    [Fact]
    public void Refuses_a_multi_line_title()
    {
        var (_, error) = Handlers().Handle(new CreateDraft(Input(title: "one\ntwo")));
        Assert.Equal("the title must be one line", error);
    }

    [Fact]
    public void Refuses_an_over_long_title()
    {
        var (_, error) = Handlers().Handle(new CreateDraft(Input(title: new string('x', 201))));
        Assert.Contains("200 characters", error);
    }

    // A typo'd product would make the item invisible in every product view.
    [Fact]
    public void Refuses_a_product_that_is_not_in_the_repository()
    {
        var (_, error) = Handlers().Handle(new CreateDraft(Input(product: "sngs")));
        Assert.Equal("'sngs' is not a product in this repository", error);
    }

    [Fact]
    public void Accepts_a_product_in_any_casing_and_stores_the_directory_name()
    {
        var (draft, error) = Handlers().Handle(new CreateDraft(Input(product: "SONGS")));
        Assert.Null(error);
        Assert.Equal("songs", draft!.Product);
    }

    [Fact]
    public void Refuses_an_unknown_kind()
    {
        var (_, error) = Handlers().Handle(new CreateDraft(Input(kind: "epic")));
        Assert.Equal("kind must be feature, bug or chore", error);
    }

    // Nothing is stripped or escaped: the title is stored and sent verbatim, and the argv boundary
    // is what makes that safe. Sanitising here would silently alter what the owner wrote.
    [Fact]
    public void Stores_a_title_containing_shell_metacharacters_unchanged()
    {
        var hostile = "fix $(whoami); DROP TABLE x -- `id`";
        var (draft, error) = Handlers().Handle(new CreateDraft(Input(title: hostile)));
        Assert.Null(error);
        Assert.Equal(hostile, draft!.Title);
    }

    // ---- promoting ---------------------------------------------------------------------

    private static void IssueCreated(FakeGh gh, int number) =>
        gh.Responses["issue"] = $"https://github.com/owner/repo/issues/{number}\n";

    [Fact]
    public async Task Promotes_a_draft_and_records_the_issue_number()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        IssueCreated(_gh, 42);

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.True(result.Ok);
        Assert.Equal(42, result.IssueNumber);
        Assert.Equal(42, _store.Get(draft.Id)!.IssueNumber);
        Assert.True(_store.Get(draft.Id)!.Promoted);
        Assert.NotNull(_store.Get(draft.Id)!.PromotedAt);
    }

    [Fact]
    public async Task Sends_the_title_and_body_as_separate_arguments()
    {
        var handlers = Handlers();
        var hostile = "fix $(whoami) && rm -rf /";
        var (draft, _) = handlers.Handle(new CreateDraft(Input(title: hostile)));
        IssueCreated(_gh, 7);

        await handlers.Handle(new PromoteDraft(draft!.Id));

        var call = _gh.Calls.Single(c => c.Count > 1 && c[0] == "issue" && c[1] == "create").ToList();
        // Exactly one argv element, unmodified. If this ever concatenated, a shell would run it.
        Assert.Equal(hostile, call[call.IndexOf("--title") + 1]);
        Assert.Equal("Searching for O'Brien returns nothing.", call[call.IndexOf("--body") + 1]);
    }

    [Fact]
    public async Task Applies_the_product_and_type_labels_that_exist()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        IssueCreated(_gh, 8);

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        var call = _gh.Calls.Single(c => c.Count > 1 && c[0] == "issue" && c[1] == "create");
        Assert.Contains("product:songs", call);
        Assert.Contains("type:bug", call);
        Assert.Empty(result.SkippedLabels);
    }

    // `gh issue create` fails outright on a label that does not exist, which would make promote
    // impossible until someone created six labels by hand. Reported, not created: creating labels
    // is a change to the repository the owner did not ask for by clicking Promote.
    [Fact]
    public async Task Skips_a_label_that_does_not_exist_and_says_which()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input(product: "waitlist", kind: "feature")));
        IssueCreated(_gh, 9);

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.True(result.Ok);
        Assert.Equal(["product:waitlist", "type:feature"], result.SkippedLabels);
        var call = _gh.Calls.Single(c => c.Count > 1 && c[0] == "issue" && c[1] == "create");
        Assert.DoesNotContain("--label", call);
    }

    // The most important one. A second promote must not create a second issue.
    [Fact]
    public async Task Refuses_to_promote_the_same_draft_twice()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        IssueCreated(_gh, 42);
        await handlers.Handle(new PromoteDraft(draft!.Id));

        var again = await handlers.Handle(new PromoteDraft(draft.Id));

        Assert.False(again.Ok);
        Assert.Contains("already promoted to issue #42", again.Error);
        Assert.Single(_gh.Calls, c => c.Count > 1 && c[0] == "issue" && c[1] == "create");
        Assert.Equal(42, _store.Get(draft.Id)!.IssueNumber);
    }

    // The store's WHERE clause, not the prior read, is what prevents this. Two promotes racing
    // would both pass a check-then-write and the second would overwrite a real issue number.
    [Fact]
    public async Task The_store_refuses_a_second_issue_number_even_without_the_prior_check()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        IssueCreated(_gh, 42);
        await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.False(_store.MarkPromoted(draft.Id, 99));
        Assert.Equal(42, _store.Get(draft.Id)!.IssueNumber);
    }

    [Fact]
    public async Task Leaves_the_draft_untouched_when_gh_is_unavailable()
    {
        var offline = new FakeGh(available: false);
        var handlers = new DraftHandlers(_store, _files, offline,
            new GitHubReader(offline, new MemoryCache(new MemoryCacheOptions())));
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.False(result.Ok);
        Assert.Contains("gh auth login", result.Error);
        Assert.Contains("untouched", result.Error);
        Assert.False(_store.Get(draft.Id)!.Promoted);
    }

    [Fact]
    public async Task Does_not_mark_a_draft_promoted_when_gh_fails()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        _gh.ForcedError = "GraphQL: Resource not accessible by personal access token";

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.False(result.Ok);
        Assert.False(_store.Get(draft.Id)!.Promoted);
    }

    // The issue exists on GitHub but its number could not be read, so the owner is told to link it
    // by hand rather than left with a draft that silently did nothing.
    [Fact]
    public async Task Says_what_to_do_when_the_issue_was_created_but_the_number_is_unreadable()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        _gh.Responses["issue"] = "Creating issue in owner/repo\n";

        var result = await handlers.Handle(new PromoteDraft(draft!.Id));

        Assert.False(result.Ok);
        Assert.Contains("created but gh did not return a URL", result.Error);
        Assert.Contains(draft.Title, result.Error);
        Assert.False(_store.Get(draft.Id)!.Promoted);
    }

    [Fact]
    public async Task Promoting_an_unknown_draft_fails_without_calling_gh()
    {
        var result = await Handlers().Handle(new PromoteDraft(9999));
        Assert.False(result.Ok);
        Assert.Equal("no such draft", result.Error);
        Assert.DoesNotContain(_gh.Calls, c => c.Count > 1 && c[1] == "create");
    }

    [Theory]
    [InlineData("https://github.com/owner/repo/issues/42\n", 42)]
    [InlineData("Creating issue\nhttps://github.com/o/r/issues/7", 7)]
    [InlineData("https://github.com/owner/repo/issues/42/", 42)]
    [InlineData("no url here", null)]
    [InlineData("", null)]
    [InlineData("https://github.com/owner/repo/issues/0", null)]
    public void Reads_the_issue_number_from_the_url_gh_prints(string stdout, int? expected) =>
        Assert.Equal(expected, DraftHandlers.IssueNumberFrom(stdout));

    // ---- deleting ----------------------------------------------------------------------

    [Fact]
    public void Deletes_an_unpromoted_draft()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));

        var (ok, error) = handlers.Handle(new DeleteDraft(draft!.Id));

        Assert.True(ok);
        Assert.Null(error);
        Assert.Null(_store.Get(draft.Id));
    }

    // Deleting the record would leave the issue on GitHub with nothing saying where it came from.
    [Fact]
    public async Task Refuses_to_delete_a_promoted_draft()
    {
        var handlers = Handlers();
        var (draft, _) = handlers.Handle(new CreateDraft(Input()));
        IssueCreated(_gh, 42);
        await handlers.Handle(new PromoteDraft(draft!.Id));

        var (ok, error) = handlers.Handle(new DeleteDraft(draft.Id));

        Assert.False(ok);
        Assert.Contains("issue #42", error);
        Assert.NotNull(_store.Get(draft.Id));
    }

    [Fact]
    public void Deleting_an_unknown_draft_says_so()
    {
        var (ok, error) = Handlers().Handle(new DeleteDraft(9999));
        Assert.False(ok);
        Assert.Equal("no such draft", error);
    }

    [Fact]
    public void A_logger_is_not_needed_to_construct_the_cli() =>
        Assert.NotNull(new GhCli(new NullLogger<GhCli>()));
}
