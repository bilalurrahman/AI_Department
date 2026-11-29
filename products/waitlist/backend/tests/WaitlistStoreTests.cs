using Xunit;

namespace Waitlist.Tests;

public class WaitlistStoreTests
{
    [Fact]
    public void Positions_follow_join_order()
    {
        var store = new InMemoryWaitlistStore();
        Assert.Equal(1, store.Join("a@example.com", null).Position);
        Assert.Equal(2, store.Join("b@example.com", null).Position);
        Assert.Equal(2, store.Count());
    }

    [Fact]
    public void Rejoin_does_not_add_a_row_or_grant_referral_credit()
    {
        var store = new InMemoryWaitlistStore();
        var first = store.Join("a@example.com", null);
        var again = store.Join("a@example.com", first.ReferralCode); // self-referral on rejoin

        Assert.Equal(first.Position, again.Position);
        Assert.Equal(0, again.Referrals);
        Assert.Equal(1, store.Count());
    }

    [Fact]
    public void Referral_credit_goes_to_a_valid_referrer_only()
    {
        var store = new InMemoryWaitlistStore();
        var a = store.Join("a@example.com", null);

        store.Join("b@example.com", a.ReferralCode);   // valid -> +1
        store.Join("c@example.com", "w-doesnotexist");  // unknown -> ignored

        Assert.True(store.TryGetByCode(a.ReferralCode, out var refreshed));
        Assert.Equal(1, refreshed!.Referrals);
    }

    [Fact]
    public void Lookup_by_unknown_code_fails()
    {
        var store = new InMemoryWaitlistStore();
        Assert.False(store.TryGetByCode("w-nope", out var entry));
        Assert.Null(entry);
    }

    [Theory]
    [InlineData("a@example.com", true)]
    [InlineData("first.last@sub.example.co.uk", true)]
    [InlineData("", false)]
    [InlineData("no-at-sign", false)]
    [InlineData("a@@example.com", false)]
    [InlineData("a@localhost", false)]      // no dotted domain
    [InlineData("a b@example.com", false)]  // whitespace
    [InlineData("@example.com", false)]
    [InlineData("a@example.", false)]
    public void Email_validation(string email, bool expected)
    {
        Assert.Equal(expected, EmailValidation.IsValid(email));
    }

    [Fact]
    public void Referral_codes_are_opaque_and_distinct()
    {
        var a = ReferralCode.NewOpaque();
        var b = ReferralCode.NewOpaque();
        Assert.NotEqual(a, b);
        Assert.StartsWith("w-", a);
        Assert.Equal(18, a.Length);               // "w-" + 16 Base32 chars
        Assert.Matches("^w-[a-z2-7]{16}$", a);    // random, not position-derived
    }
}
