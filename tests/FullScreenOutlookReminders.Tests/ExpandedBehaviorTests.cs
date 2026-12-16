using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ExpandedBehaviorTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ResponseFilter_DefaultsToAcceptedAndOrganizerOnly()
    {
        var accepted = Event("accepted", "Accepted");
        var organizer = Event("organizer", "NotResponded") with { IsOrganizer = true };
        var tentative = Event("tentative", "TentativelyAccepted");
        var unanswered = Event("unanswered", "NotResponded");
        var declined = Event("declined", "Declined");

        var statuses = AppSettings.Normalize(null).IncludedResponseStatuses;

        Assert.True(MeetingEligibility.IsEligible(accepted, statuses, false));
        Assert.True(MeetingEligibility.IsEligible(organizer, statuses, false));
        Assert.False(MeetingEligibility.IsEligible(tentative, statuses, false));
        Assert.False(MeetingEligibility.IsEligible(unanswered, statuses, false));
        Assert.False(MeetingEligibility.IsEligible(declined, statuses, false));
    }

    [Fact]
    public void ResponseFilter_SupportsIndependentSelectionsAndDeclinedOptIn()
    {
        var selected = ResponseStatusPolicy.Normalize(["Tentative", "Declined", "Other"]);

        Assert.True(MeetingEligibility.IsEligible(
            Event("tentative", "TentativelyAccepted"),
            selected,
            false));
        Assert.True(MeetingEligibility.IsEligible(
            Event("declined", "Declined"),
            selected,
            false));
        Assert.True(MeetingEligibility.IsEligible(
            Event("unknown", "Unexpected"),
            selected,
            false));
        Assert.False(MeetingEligibility.IsEligible(
            Event("accepted", "Accepted"),
            selected,
            false));
        Assert.Empty(ResponseStatusPolicy.Normalize(Array.Empty<string>()));
    }

    [Fact]
    public void SubjectFilter_DefaultsToOutOfOfficeKeywords()
    {
        var settings = AppSettings.Normalize(null);

        Assert.False(MeetingEligibility.IsEligible(
            Event("ooo", "Accepted") with { Subject = "OOO - personal time" },
            settings.IncludedResponseStatuses,
            false,
            settings.ExcludedSubjectKeywords));
        Assert.False(MeetingEligibility.IsEligible(
            Event("oof", "Accepted") with { Subject = "Re: OOF" },
            settings.IncludedResponseStatuses,
            false,
            settings.ExcludedSubjectKeywords));
    }

    [Fact]
    public void LegacyShowAll_MigratesToAllResponseCategories()
    {
        var migrated = AppSettings.Normalize(
            new AppSettings { ShowAllMeetings = true });

        Assert.Equal(
            ResponseStatusPolicy.All,
            migrated.IncludedResponseStatuses);
        Assert.Null(migrated.ShowAllMeetings);
    }

    [Fact]
    public void OverlapGroup_UsesDirectIntervalsAndKeepsSwitchBackPeers()
    {
        var selected = Event("selected", "Accepted", Now, Now.AddMinutes(30));
        var direct = Event("direct", "Accepted", Now.AddMinutes(20), Now.AddMinutes(50));
        var transitiveOnly = Event(
            "transitive",
            "Accepted",
            Now.AddMinutes(40),
            Now.AddMinutes(70));

        var group = ReminderOverlapPolicy.GetGroup(
            [selected, direct, transitiveOnly],
            selected,
            Now.AddMinutes(-5),
            false,
            ["Accepted"]);

        Assert.Equal(2, group.Count);
        Assert.Contains(selected, group);
        Assert.Contains(direct, group);
        Assert.DoesNotContain(transitiveOnly, group);
        Assert.False(ReminderOverlapPolicy.Overlaps(
            Event("left", "Accepted", Now, Now.AddMinutes(10)),
            Event("right", "Accepted", Now.AddMinutes(10), Now.AddMinutes(20))));
    }

    [Fact]
    public void OccurrenceIdentity_DistinguishesSameEventAcrossCalendars()
    {
        var primary = Event("same", "Accepted") with { CalendarId = "primary-id" };
        var personal = Event("same", "Accepted") with { CalendarId = "personal-id" };

        Assert.NotEqual(
            ReminderPolicy.EventKey(primary),
            ReminderPolicy.EventKey(personal));
    }

    [Fact]
    public void OccurrenceIdentity_PreservesPrimaryCalendarIdentity()
    {
        var primary = Event("same", "Accepted");

        Assert.StartsWith(
            "primary:|",
            ReminderPolicy.EventKey(primary),
            StringComparison.Ordinal);
    }

    [Fact]
    public void OverlapGroup_AppliesSubjectExclusions()
    {
        var selected = Event("selected", "Accepted");
        var excluded = Event(
            "excluded",
            "Accepted",
            Now.AddMinutes(5),
            Now.AddMinutes(35)) with
        {
            Subject = "OOO: unavailable",
        };

        var group = ReminderOverlapPolicy.GetGroup(
            [selected, excluded],
            selected,
            Now,
            false,
            ["Accepted"],
            ["OOO"]);

        Assert.Equal([selected], group);
    }

    [Fact]
    public void PausePolicy_HandlesFiniteIndefiniteAndExpiredStates()
    {
        Assert.Equal(
            "Reminders are paused until resumed",
            PausePolicy.Status(
                new AppSettings { PauseIndefinitely = true },
                Now));
        Assert.True(PausePolicy.IsPaused(
            new AppSettings { PauseUntil = Now.AddMinutes(15) },
            Now));
        Assert.False(PausePolicy.IsPaused(
            new AppSettings { PauseUntil = Now.AddMinutes(-1) },
            Now));
        Assert.Equal(
            new[] { "15 minutes", "30 minutes", "1 hour", "Until resumed" },
            PausePolicy.Choices.Select(choice => choice.Label));
        Assert.Null(PausePolicy.Choices[^1].Duration);
    }

    [Fact]
    public void SoundPolicy_NormalizesAndNeverPlaysForManualPreview()
    {
        Assert.Equal("BrightChime", ReminderSoundPolicy.Normalize("missing"));
        Assert.Equal("TwoNoteChime", ReminderSoundPolicy.Normalize("asterisk"));
        Assert.True(ReminderSoundPolicy.ShouldPlay(true, isManualPreview: false));
        Assert.False(ReminderSoundPolicy.ShouldPlay(true, isManualPreview: true));
        Assert.False(ReminderSoundPolicy.ShouldPlay(false, isManualPreview: false));
    }

    [Fact]
    public void PrivacyPolicy_RemovesSubjectFromLabelsAndTooltips()
    {
        var meeting = Event("secret", "Accepted") with
        {
            Subject = "Confidential compensation review",
            Location = "Board room",
            Organizer = "Sensitive person",
        };

        Assert.DoesNotContain("Confidential", MeetingPrivacy.Subject(meeting, true, false));
        Assert.DoesNotContain("Confidential", MeetingPrivacy.TrayLabel(meeting, true));
        Assert.DoesNotContain("Confidential", MeetingPrivacy.Tooltip(meeting, true, false));
        Assert.Contains("Confidential", MeetingPrivacy.Subject(meeting, true, true));
    }

    [Fact]
    public void ThemePolicy_DefaultsToSystemAndResolvesExplicitMode()
    {
        Assert.Equal(ThemePolicy.System, ThemePolicy.Normalize(null));
        Assert.True(ThemePolicy.IsLight(ThemePolicy.System, systemIsLight: true));
        Assert.False(ThemePolicy.IsLight(ThemePolicy.System, systemIsLight: false));
        Assert.True(ThemePolicy.IsLight(ThemePolicy.Light, systemIsLight: false));
        Assert.False(ThemePolicy.IsLight(ThemePolicy.Dark, systemIsLight: true));
    }

    private static CalendarEvent Event(string id, string response) =>
        Event(id, response, Now.AddMinutes(10), Now.AddMinutes(40));

    private static CalendarEvent Event(
        string id,
        string response,
        DateTimeOffset start,
        DateTimeOffset end) =>
        new(
            id,
            id,
            start,
            end,
            false,
            false,
            response,
            null,
            null,
            "https://teams.microsoft.com/l/meetup-join/test");
}
