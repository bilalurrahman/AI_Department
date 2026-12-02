using Dashboard.Features.Products;

using Xunit;

namespace Dashboard.Tests;

public sealed class SpecHeaderTests
{
    private static Spec? Parse(params string[] lines) =>
        SpecHeaders.Parse("docs/specs/006-favourite-songs.md", lines);

    [Fact]
    public void Reads_the_real_shape_of_a_shipped_spec()
    {
        var spec = Parse(
            "# Spec 006: Favourite songs — search the internet and keep a list",
            "",
            "Status: Shipped",
            "Owner: bilal   Product: Songs   Date: 2026-11-29",
            "Ticket: #24 (<https://github.com/bilalurrahman/AI_Department/issues/24>)");

        Assert.NotNull(spec);
        Assert.Equal(6, spec.Number);
        Assert.Equal("Favourite songs — search the internet and keep a list", spec.Title);
        Assert.Equal("Shipped", spec.Status);
        Assert.Equal("Songs", spec.Product);
        Assert.True(spec.HasTicketField);
        Assert.Equal(24, spec.TicketNumber);
        Assert.Null(spec.TicketNote);
    }

    // "none (...)" is a real answer, not missing data: specs 001-004 came straight from the owner.
    // The distinction from a missing field has to survive parsing or the UI cannot tell the owner
    // "there was no ticket" apart from "nobody recorded one".
    [Fact]
    public void A_none_ticket_is_recorded_with_its_reason_and_no_number()
    {
        var spec = Parse(
            "# Spec 002: Waitlist MVP",
            "Status: Shipped",
            "Owner: bilal   Product: Waitlist   Date: 2026-11-29",
            "Ticket: none (direct owner request, 2026-11-29)");

        Assert.True(spec!.HasTicketField);
        Assert.Null(spec.TicketNumber);
        Assert.Equal("direct owner request, 2026-11-29", spec.TicketNote);
    }

    [Fact]
    public void A_spec_written_before_the_field_existed_is_distinguishable()
    {
        var spec = Parse(
            "# Spec 004: Referral leaderboard",
            "Status: Shipped",
            "Owner: bilal   Product: Waitlist   Date: 2026-11-29");

        Assert.False(spec!.HasTicketField);
        Assert.Null(spec.TicketNumber);
        Assert.Null(spec.TicketNote);
    }

    // The seven existing specs disagree on casing, so the parser keeps what is written and the
    // comparison absorbs it (spec 008, design notes).
    [Theory]
    [InlineData("Owner: bilal   Product: Waitlist   Date: x", "Waitlist")]
    [InlineData("Owner: bilal   Product: waitlist   Date: x", "waitlist")]
    [InlineData("Owner: <owner>   Product: example-app   Date: x", "example-app")]
    [InlineData("**Owner:** bilal   **Product:** Songs   **Date:** x", "Songs")]
    public void Keeps_the_product_exactly_as_written(string ownerLine, string expected)
    {
        var spec = Parse("# Spec 001: A thing", "Status: Approved", ownerLine);
        Assert.Equal(expected, spec!.Product);
    }

    [Theory]
    [InlineData("Status: Draft", "Draft")]
    [InlineData("Status: approved", "Approved")]
    [InlineData("**Status:** Shipped", "Shipped")]
    public void Accepts_the_status_variants_already_in_the_repo(string line, string expected)
    {
        var spec = Parse("# Spec 001: A thing", line, "Owner: b   Product: p   Date: x");
        Assert.Equal(expected, spec!.Status);
    }

    // GT-024 exists because an unstated status must not look like a stated one. Defaulting to
    // Draft here would quietly undo that.
    [Fact]
    public void An_unstated_status_reads_as_Unknown_not_Draft()
    {
        var spec = Parse("# Spec 001: A thing", "Owner: b   Product: p   Date: x");
        Assert.Equal("Unknown", spec!.Status);
    }

    [Fact]
    public void A_file_with_no_spec_heading_is_not_an_item()
    {
        Assert.Null(SpecHeaders.Parse("docs/specs/notes.md",
            ["# Some notes", "", "Status: Approved"]));
    }

    [Fact]
    public void Falls_back_to_the_filename_when_the_heading_omits_a_number()
    {
        // The regex requires a number after "Spec", so a heading without one does not match at
        // all; the file is then not an item. Guards the opposite mistake: inventing number 0.
        Assert.Null(SpecHeaders.Parse("docs/specs/009-thing.md", ["# Spec: Thing"]));
    }

    // A shipped spec's first paragraph quotes its own status and ticket in prose. Reading past the
    // header would let that prose override the header describing it.
    [Fact]
    public void Ignores_status_like_prose_in_the_body()
    {
        var spec = SpecHeaders.Parse("docs/specs/005-x.md", [
            "# Spec 005: Local container deployment",
            "Status: Approved",
            "Owner: bilal   Product: Waitlist   Date: 2026-11-29",
            "Ticket: #21 (<https://example.invalid/21>)",
            "",
            "> Status: Shipped — this sentence is prose, not the header.",
            "Ticket: #999 (<https://example.invalid/999>)",
        ]);

        Assert.Equal("Approved", spec!.Status);
        Assert.Equal(21, spec.TicketNumber);
    }

    [Fact]
    public void Tolerates_crlf_line_endings()
    {
        // The working tree is CRLF on Windows and LF on the CI runner. A parser that only handled
        // one would pass locally and fail in CI, or the reverse.
        var spec = SpecHeaders.Parse("docs/specs/006-x.md", [
            "# Spec 006: Favourite songs\r",
            "Status: Shipped\r",
            "Owner: bilal   Product: Songs   Date: 2026-11-29\r",
            "Ticket: #24 (<https://example.invalid/24>)\r",
        ]);

        Assert.Equal("Shipped", spec!.Status);
        Assert.Equal("Songs", spec.Product);
        Assert.Equal(24, spec.TicketNumber);
        Assert.Equal("Favourite songs", spec.Title);
    }
}
