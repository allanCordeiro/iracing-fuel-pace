using FuelPace.Core.Display;
using FuelPace.Core.Pipeline;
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

    [Fact] // Wave 0: the skeletons publish race mode with nothing planned; the page controller's inputs pass through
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
}
