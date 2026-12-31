using Microsoft.Extensions.Configuration;
using Villora.Api.Identity;

namespace Villora.UnitTests.Identity;

public class TestNumberSignInTests
{
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset Noon = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private const string Code = "40718263";

    private static TestNumberSignIn Hosted(ManualClock clock, int challengesPerDay = 200, int failuresPerDay = 60) =>
        new([new TestPersona("+919000000001", Code, "owner")], clock, TestNumberOptions.HostedPreview(challengesPerDay, failuresPerDay));

    [Theory]
    [InlineData("40718263", true)]
    [InlineData("907134265512", true)]
    [InlineData("1234567", false)]
    [InlineData("1234567890123", false)]
    [InlineData("11111111", false)]
    [InlineData("12345678", false)]
    [InlineData("89012345", false)]
    [InlineData("98765432", false)]
    [InlineData("4071826a", false)]
    public void Hosted_preview_codes_must_be_long_and_not_trivial(string code, bool strong) =>
        Assert.Equal(strong, IdentitySetup.IsStrongPreviewCode(code));

    [Fact]
    public void Local_and_hosted_proofs_carry_different_issuers()
    {
        var clock = new ManualClock(Noon);
        var local = new TestNumberSignIn([new TestPersona("+919000000001", "1234", "owner")], clock);
        var hosted = Hosted(clock);

        var localProof = local.Verify(local.Start("9000000001").ChallengeId!, "1234").Proof;
        var hostedProof = hosted.Verify(hosted.Start("9000000001").ChallengeId!, Code).Proof;

        Assert.Equal(TestNumberSignIn.LocalIssuer, local.ConsumeProof(localProof)!.Issuer);
        Assert.Equal(TestNumberSignIn.PreviewIssuer, hosted.ConsumeProof(hostedProof)!.Issuer);
    }

    [Fact]
    public void An_unconfigured_number_gets_the_same_start_answer_and_never_verifies()
    {
        var clock = new ManualClock(Noon);
        var provider = Hosted(clock);

        var start = provider.Start("9123456789");

        Assert.Equal(ChallengeStartOutcome.Started, start.Outcome);
        Assert.Equal(ChallengeVerifyOutcome.Invalid, provider.Verify(start.ChallengeId!, Code).Outcome);
    }

    [Fact]
    public void The_daily_cap_on_code_requests_pauses_sign_in_until_the_next_utc_day()
    {
        var clock = new ManualClock(Noon);
        var provider = Hosted(clock, challengesPerDay: 2);

        Assert.Equal(ChallengeStartOutcome.Started, provider.Start("9000000001").Outcome);
        Assert.Equal(ChallengeStartOutcome.Started, provider.Start("9123456789").Outcome);
        var capped = provider.Start("9123456780");

        Assert.Equal(ChallengeStartOutcome.Throttled, capped.Outcome);
        Assert.Equal(TimeSpan.FromHours(12), capped.RetryAfter);
        clock.Now = Noon.AddHours(12);
        Assert.Equal(ChallengeStartOutcome.Started, provider.Start("9123456780").Outcome);
    }

    [Fact]
    public void Too_many_wrong_codes_across_all_numbers_stop_new_challenges_for_the_day()
    {
        var clock = new ManualClock(Noon);
        var provider = Hosted(clock, failuresPerDay: 3);
        var phones = new[] { "9100000001", "9100000002", "9100000003" };
        foreach (var phone in phones)
        {
            var id = provider.Start(phone).ChallengeId!;
            provider.Verify(id, "00000000");
        }

        Assert.Equal(ChallengeStartOutcome.Throttled, provider.Start("9000000001").Outcome);
    }

    [Fact]
    public void A_number_with_ten_wrong_codes_today_is_locked_until_tomorrow()
    {
        var clock = new ManualClock(Noon);
        var provider = Hosted(clock);
        for (var round = 0; round < 2; round++)
        {
            var id = provider.Start("9000000001").ChallengeId!;
            for (var i = 0; i < 5; i++)
            {
                provider.Verify(id, "00000000");
            }

            clock.Now += TimeSpan.FromMinutes(16); // past the 15-minute cooldown
        }

        var locked = provider.Start("9000000001");

        Assert.Equal(ChallengeStartOutcome.Throttled, locked.Outcome);
        Assert.True(locked.RetryAfter > TimeSpan.FromHours(11));
    }

    [Fact]
    public void Duplicate_numbers_or_subjects_and_weak_hosted_codes_are_refused()
    {
        static IConfigurationSection Section(params (string Key, string Value)[] values) =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>("Identity:HostedPreview:" + v.Key, v.Value)))
                .Build().GetSection("Identity:HostedPreview");

        var duplicatePhone = Section(
            ("Numbers:0:Phone", "9000000001"), ("Numbers:0:Code", Code), ("Numbers:0:Subject", "a"),
            ("Numbers:1:Phone", "+91 90000 00001"), ("Numbers:1:Code", "52918374"), ("Numbers:1:Subject", "b"));
        var duplicateCode = Section(
            ("Numbers:0:Phone", "9000000001"), ("Numbers:0:Code", Code), ("Numbers:0:Subject", "a"),
            ("Numbers:1:Phone", "9000000002"), ("Numbers:1:Code", Code), ("Numbers:1:Subject", "b"));
        Assert.Throws<InvalidOperationException>(() => IdentitySetup.ReadPersonas(duplicateCode, "Numbers", hostedRules: true));
        var weak = Section(("Numbers:0:Phone", "9000000001"), ("Numbers:0:Code", "123456"), ("Numbers:0:Subject", "a"));
        var none = Section(("Enabled", "true"));

        Assert.Throws<InvalidOperationException>(() => IdentitySetup.ReadPersonas(duplicatePhone, "Numbers", hostedRules: true));
        Assert.Throws<InvalidOperationException>(() => IdentitySetup.ReadPersonas(weak, "Numbers", hostedRules: true));
        Assert.Throws<InvalidOperationException>(() => IdentitySetup.ReadPersonas(none, "Numbers", hostedRules: true));
    }
}
