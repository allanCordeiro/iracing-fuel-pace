using FuelPace.Core.Display;
using FuelPace.Core.Pipeline;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;
using FuelPace.Tests.Support;

namespace FuelPace.Tests.Pipeline;

/// <summary>PRD v3.1 Wave 0: the stops-mode plumbing of the pipeline (DP5 stint commands, the published Stops state).</summary>
public class StopsPlumbingTests
{
    static TelemetryPipeline NewPipeline() =>
        new(new StrategyConfig(), new FixedTimeProvider(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)), null, null);

    static TelemetryFrame Frame(bool onPitRoad = false, uint flags = 0) => new()
    {
        SessionTime = 100, SessionState = 4, FuelLevel = 60, LapDistPct = 0.5f, Lap = 10, IsOnTrack = true,
        OnPitRoad = onPitRoad, SessionFlags = flags,
    };

    [Fact] // DP5: requests from any thread add up until the next strategy run takes them
    public void Stint_requests_add_up_and_auto_drops_the_earlier_ones()
    {
        var p = NewPipeline();
        Assert.Equal((0, false), p.PendingStintRequests);
        p.RequestStintAdjust(+1);
        p.RequestStintAdjust(+1);
        p.RequestStintAdjust(-1);
        Assert.Equal((1, false), p.PendingStintRequests);
        p.RequestStintAuto();
        Assert.Equal((0, true), p.PendingStintRequests);
        p.RequestStintAdjust(-1); // asked after "auto": kept
        Assert.Equal((-1, true), p.PendingStintRequests);

        var f = Frame();
        p.Tick(in f); // the first tick runs the strategy
        Assert.Equal((0, false), p.PendingStintRequests);
    }

    [Fact]
    public void Stint_requests_from_many_threads_are_not_lost()
    {
        var p = NewPipeline();
        Parallel.For(0, 1000, i => p.RequestStintAdjust(i % 2 == 0 ? 1 : 2));
        Assert.Equal((1500, false), p.PendingStintRequests);
    }

    [Fact] // stops mode off and no session: race mode with nothing planned; the page controller's inputs pass through
    public void The_published_stops_state_is_race_mode_with_nothing_planned()
    {
        var p = NewPipeline();
        var stops = new StopsConfig { Auto = false, SplashMarginLaps = 2 };
        p.SetStopsConfig(stops);
        Assert.Same(stops, p.StopsConfig);

        var f = Frame(onPitRoad: true, flags: 0x00004000); // caution
        p.Tick(in f);
        var s = p.Overlay.Read().Stops;
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
        Assert.True(double.IsNaN(s.PlanMeanL) && double.IsNaN(s.BoxLapsRemaining) && double.IsNaN(s.PlusOneSaveL));
        Assert.False(s.Outlook.Available);
        Assert.Equal(-1, s.Outlook.Stops);
        Assert.True(s.OnPitRoad);
        Assert.True(s.Caution);
        Assert.Equal(RaceViewBuilder.Build(p.Overlay.Read()), p.Overlay.ReadRaceView());
    }

    // ---- PRD v3.1 §9: a profile saved with learned pit values replaces the one in use (as a saved capture does)

    static ProfileDocument Doc(SessionInfo info, double? pitEntryPct)
    {
        var d = ProfileDocument.CreateFor(info);
        d.PitEntryPct = pitEntryPct;
        return d;
    }

    [Fact]
    public void A_profile_saved_with_learned_values_is_installed_while_the_key_matches()
    {
        var p = NewPipeline();
        var info = SessionInfoParser.Parse(SyntheticRace.Yaml);
        var before = Doc(info, null);
        p.OnSessionContext(info, before);

        var learned = Doc(info, 0.97);
        p.InstallSavedProfile(info.ProfileKey, learned);
        Assert.Same(learned, p.CurrentProfile);
        Assert.Equal(0.97, p.CurrentProfile!.PitEntryPct);
        Assert.True(p.TryReuseProfile(info)); // still the same session, loaded
    }

    [Fact]
    public void A_profile_saved_for_another_key_or_without_a_session_is_not_installed()
    {
        var p = NewPipeline();
        var info = SessionInfoParser.Parse(SyntheticRace.Yaml);
        p.InstallSavedProfile(info.ProfileKey, Doc(info, 0.97)); // no session yet
        Assert.Null(p.CurrentProfile);

        var mine = Doc(info, null);
        p.OnSessionContext(info, mine);
        p.InstallSavedProfile("othercar__othertrack", Doc(info, 0.5)); // the session moved on meanwhile
        Assert.Same(mine, p.CurrentProfile);
    }
}
