using FuelPace.Core.Display;
using FuelPace.Core.Pipeline;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;
using FuelPace.Tests.Support;

namespace FuelPace.Tests.Race;

/// <summary>
/// Feedback 2026-12-22 (Daytona Road, BMW M8 GTE, 1 h, 35 laps, 46 L tank): the race replayed through the pipeline with
/// the profiles of the driver's bundle. The recording (265 MB) is not in git: the test runs where it is
/// (<c>feedback/2026-12-22/</c>, or <c>FUELPACE_DAYTONA_IBT</c>) and is skipped elsewhere (CI).
/// </summary>
public sealed class DaytonaRegressionTests
{
    const string IbtName = "bmwm8gte_daytona 2011 road 2026-12-22 18-12-38.ibt";

    static string RequireDaytona()
    {
        var env = Environment.GetEnvironmentVariable("FUELPACE_DAYTONA_IBT");
        var path = !string.IsNullOrEmpty(env) ? env : Path.Combine(Fixtures.RepoRoot, "feedback", "2026-12-22", IbtName);
        Assert.SkipUnless(File.Exists(path), "Daytona recording (feedback 2026-12-22) absent");
        return path;
    }

    sealed class LastFrame : IFrameTap
    {
        public TelemetryFrame F;
        public void OnFrame(in TelemetryFrame f) => F = f;
        public void OnSessionInfo(string yaml, int version, SessionInfo info) { }
        public void OnSourceEnded() { }
    }

    /// <summary>Every publication of the race, with the frame it was made on.</summary>
    static List<(TelemetryFrame F, OverlayState S, GlanceView V)> Replay(string ibt)
    {
        // the bundle's profiles in a copy: the store's root holds a "profiles" folder, as %APPDATA%\FuelPace does
        string root = Fixtures.TempPath(".d");
        string profiles = Path.Combine(root, "profiles");
        Directory.CreateDirectory(profiles);
        string bundle = Path.Combine(Path.GetDirectoryName(ibt)!, "x", "profiles");
        if (!Directory.Exists(bundle)) bundle = Path.Combine(Fixtures.RepoRoot, "feedback", "2026-12-22", "x", "profiles");
        Assert.SkipUnless(Directory.Exists(bundle), "Daytona bundle profiles (feedback 2026-12-22/x/profiles) absent");
        foreach (var f in Directory.GetFiles(bundle, "*.json")) File.Copy(f, Path.Combine(profiles, Path.GetFileName(f)));
        try
        {
            var pipeline = new TelemetryPipeline(new StrategyConfig(), TimeProvider.System, null, null);
            pipeline.SetStopsConfig(new StopsConfig { Auto = true });
            using var source = new IbtTelemetrySource(ibt);
            var tap = new LastFrame();
            var loop = new TelemetryLoop(source, pipeline, new ProfileStore(root), inlineSessionInfo: true, tap: tap);
            var pubs = new List<(TelemetryFrame, OverlayState, GlanceView)>();
            long seen = 0;
            while (loop.Step())
            {
                if (pipeline.Overlay.PublishCount == seen) continue;
                seen = pipeline.Overlay.PublishCount;
                pubs.Add((tap.F, pipeline.Overlay.Read(), pipeline.Overlay.ReadView()));
            }
            return pubs;
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Race_replay_plans_one_stop_and_six_liters_at_the_last_stop()
    {
        var pubs = Replay(RequireDaytona());
        var race = pubs.Where(x => x.F.SessionNum == 2 && x.S.Stops.Mode == PlanMode.Stops && !x.F.OnPitRoad).ToList();
        Assert.NotEmpty(race);

        // Stint 1: from lap 7 one stop less is the plan, boxing on lap 17 (the race boxed on 16 with 2.4 L, saving none)
        var goal = race.Where(x => x.F.Lap is >= 7 and <= 11).ToList();
        Assert.NotEmpty(goal);
        Assert.All(goal, x =>
        {
            Assert.Equal(1, x.S.Stops.GoalStops);
            Assert.True(x.S.Stops.BoxLap >= 17, $"lap {x.F.Lap}: X {x.S.Stops.BoxLap}");
            Assert.Equal(NoBoxKind.Full, x.V.NoBox);
            Assert.Equal((sbyte)0, x.V.NoBoxMore); // CHEIO · ÚLTIMA PARADA
        });
        // … and when the saving did not come, the goal went before the box, not after it: one more stop on page 1
        var lastLaps = race.Where(x => x.F.Lap is 15 or 16).ToList();
        Assert.All(lastLaps, x => Assert.Equal(2, x.S.Stops.GoalStops));
        Assert.Contains(lastLaps, x => x.V.NoBox == NoBoxKind.Full && x.V.NoBoxMore == 1);

        // Stint 2: the box on lap 33 before the end of lap 32
        var lap32 = race.Where(x => x.F.Lap == 32).ToList();
        Assert.NotEmpty(lap32);
        Assert.All(lap32, x => Assert.Equal(33, x.S.Stops.BoxLap));

        // The stop at the end of lap 33: NO BOX: PÔR 6 L, page 2's PRÓX (the race put 2 L in and ran dry)
        var beforePit = race.Where(x => x.F.Lap == 33 && x.V.Decision is DecisionKind.Ok or DecisionKind.Economize).ToList();
        Assert.NotEmpty(beforePit);
        Assert.All(beforePit, x =>
        {
            Assert.Equal(NoBoxKind.Liters, x.V.NoBox);
            Assert.Equal(6f, x.V.NoBoxLiters);
            Assert.Equal(RaceViewBuilder.Build(in x.S).NextLiters, (short)x.V.NoBoxLiters);
        });

        // Never FOLGA ATÉ O BOX again: the blue of stops mode counts laps to the box
        Assert.All(race.Where(x => x.V.Decision == DecisionKind.Ok), x => Assert.True(x.V.DecisionIsBoxLaps));
    }
}
