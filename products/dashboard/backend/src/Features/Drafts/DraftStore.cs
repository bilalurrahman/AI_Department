using Microsoft.Data.Sqlite;

namespace Dashboard.Features.Drafts;

/// <summary>
/// Drafts, in a SQLite file outside the repository.
/// </summary>
/// <remarks>
/// Outside the repository on purpose (spec 008): drafts are the owner's unpublished notes, so
/// committing them would publish half-formed thoughts and conflict on every branch. Same place and
/// same reasoning as <c>scripts/traces/traces.py</c>'s index, and <c>.gitignore</c> already covers
/// <c>*.db</c>.
///
/// Plain ADO rather than EF Core: one table, four statements. EF would add a dependency, a context
/// and a migration story for a file one person writes to.
/// </remarks>
public sealed class DraftStore
{
    private readonly string _connectionString;

    public DraftStore(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
        Initialise();
    }

    /// <summary>
    /// Where the drafts live: <c>AI_DEPT_DASHBOARD_DB</c>, else
    /// <c>~/.config/ai-department/dashboard.db</c>.
    /// </summary>
    public static string DefaultPath(IConfiguration configuration) =>
        configuration["AI_DEPT_DASHBOARD_DB"]
        ?? Environment.GetEnvironmentVariable("AI_DEPT_DASHBOARD_DB")
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "ai-department", "dashboard.db");

    private void Initialise()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS drafts (
              id          INTEGER PRIMARY KEY AUTOINCREMENT,
              title       TEXT    NOT NULL,
              body        TEXT    NOT NULL,
              product     TEXT    NOT NULL,
              kind        TEXT    NOT NULL,
              created_at  TEXT    NOT NULL,
              issue_number INTEGER,
              promoted_at TEXT
            );
            -- One draft per issue. Promotion is one-way, and this is what makes a double click
            -- unable to attach two drafts to the same issue.
            CREATE UNIQUE INDEX IF NOT EXISTS ux_drafts_issue
              ON drafts(issue_number) WHERE issue_number IS NOT NULL;
            """;
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    public Draft Add(NewDraftValid draft)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO drafts (title, body, product, kind, created_at)
            VALUES ($title, $body, $product, $kind, $created)
            RETURNING id, created_at;
            """;
        command.Parameters.AddWithValue("$title", draft.Title);
        command.Parameters.AddWithValue("$body", draft.Body);
        command.Parameters.AddWithValue("$product", draft.Product);
        command.Parameters.AddWithValue("$kind", draft.Kind.ToString());
        command.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));

        using var reader = command.ExecuteReader();
        reader.Read();
        return new Draft(reader.GetInt64(0), draft.Title, draft.Body, draft.Product, draft.Kind,
            DateTimeOffset.Parse(reader.GetString(1)), null, null);
    }

    public Draft? Get(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM drafts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public IReadOnlyList<Draft> All()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM drafts ORDER BY id DESC;";
        using var reader = command.ExecuteReader();
        var drafts = new List<Draft>();
        while (reader.Read()) drafts.Add(Read(reader));
        return drafts;
    }

    /// <summary>
    /// Records the issue a draft became. Returns false if it was already promoted.
    /// </summary>
    /// <remarks>
    /// The <c>issue_number IS NULL</c> predicate is the guard, not a prior read: two promotes
    /// racing would both pass a check-then-write and the second would overwrite the first issue
    /// number, losing the link to a real issue that had already been created.
    /// </remarks>
    public bool MarkPromoted(long id, int issueNumber)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE drafts SET issue_number = $issue, promoted_at = $at
            WHERE id = $id AND issue_number IS NULL;
            """;
        command.Parameters.AddWithValue("$issue", issueNumber);
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() == 1;
    }

    /// <summary>
    /// Deletes a draft. Refuses once it has been promoted: the issue on GitHub would stay and the
    /// record of what created it would be gone.
    /// </summary>
    public bool Delete(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM drafts WHERE id = $id AND issue_number IS NULL;";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteNonQuery() == 1;
    }

    private static Draft Read(SqliteDataReader reader) =>
        new(
            reader.GetInt64(reader.GetOrdinal("id")),
            reader.GetString(reader.GetOrdinal("title")),
            reader.GetString(reader.GetOrdinal("body")),
            reader.GetString(reader.GetOrdinal("product")),
            Enum.Parse<DraftKind>(reader.GetString(reader.GetOrdinal("kind")), ignoreCase: true),
            DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at"))),
            reader.IsDBNull(reader.GetOrdinal("issue_number"))
                ? null
                : reader.GetInt32(reader.GetOrdinal("issue_number")),
            reader.IsDBNull(reader.GetOrdinal("promoted_at"))
                ? null
                : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("promoted_at"))));
}
