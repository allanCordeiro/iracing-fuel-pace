using FuelPace.Core.Baselines;
using FuelPace.Core.Pipeline;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;
using FuelPace.Tests.Baselines;
using FuelPace.Tests.Support;

namespace FuelPace.Tests.Pipeline;

/// <summary>PRD v3.1 §9 end to end: a learned stop goes SaveLearned → I/O queue → ProfileStore.UpdateLearned →
/// InstallSavedProfile, and the session's profile then carries the values (and so does the file).</summary>
public class PitLearningPipelineTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "fuelpace-tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_learned_stop_reaches_the_file_and_the_sessions_profile()
    {
        var store = new ProfileStore(_root);
        using var io = new BackgroundWorkQueue("test-io");
        var p = new TelemetryPipeline(new StrategyConfig(), new FixedTimeProvider(T0), store, io);
        var info = SessionInfoParser.Parse(SyntheticRace.Yaml);
        var doc = ProfileDocument.CreateFor(info);
        doc.Baseline = BaselineCalculator.Compute(BaselineCalculatorTests.Fixture6, 100, [], T0);
        store.Save(doc);
        double mean = doc.Baseline!.LapMeanS;
        Assert.True(mean > 0);
        p.OnSessionContext(info, store.Load(info.CarPath, info.TrackName));
        Assert.Null(p.CurrentProfile!.PitEntryPct);

        DriveOneStop(p, mean);

        Assert.True(io.WaitIdle(TimeSpan.FromSeconds(10)));
        Assert.Equal(0.97, p.CurrentProfile!.PitEntryPct!.Value, 5);
        Assert.Equal(28, p.CurrentProfile.PitLossSec!.Value, 3);
        // 2026-12-01: the refuel rate and the lane / service split (lane + service = loss − time fuelling)
        Assert.Equal(2.5, p.CurrentProfile.RefuelRateLps!.Value, 3);
        Assert.Equal(28 - 12, p.CurrentProfile.PitLaneLossSec!.Value + p.CurrentProfile.PitServiceSec!.Value, 3);
        Assert.NotNull(p.CurrentProfile.Baseline); // the baseline survived

        var onDisk = store.Load(info.CarPath, info.TrackName)!;
        Assert.Equal(0.97, onDisk.PitEntryPct!.Value, 5);
        Assert.Equal(28, onDisk.PitLossSec!.Value, 3);
        Assert.Equal(doc.Baseline.ValidLaps, onDisk.Baseline!.ValidLaps);
        Assert.True(p.TryReuseProfile(info));
    }

    [Fact]
    public void A_first_ever_session_creates_the_profile_with_the_learned_entry()
    {
        // Integration (v3.1): no profile on disk yet (no capture, no baseline); the pipeline saves through the SessionInfo
        // overload, which creates the profile, so the first session at a track keeps the pit entry it learned.
        var store = new ProfileStore(_root);
        using var io = new BackgroundWorkQueue("test-io");
        var p = new TelemetryPipeline(new StrategyConfig(), new FixedTimeProvider(T0), store, io);
        var info = SessionInfoParser.Parse(SyntheticRace.Yaml);
        Assert.Null(store.Load(info.CarPath, info.TrackName));
        p.OnSessionContext(info, null);

        DriveOneStop(p, 100);

        Assert.True(io.WaitIdle(TimeSpan.FromSeconds(10)));
        var onDisk = store.Load(info.CarPath, info.TrackName);
        Assert.NotNull(onDisk);
        Assert.Equal(0.97, onDisk!.PitEntryPct!.Value, 5);
        Assert.Equal(0.97, p.CurrentProfile!.PitEntryPct!.Value, 5);
    }

    /// <summary>The in-lap ends on pit road 20 s slower than <paramref name="mean"/>; the out-lap is 8 s slower. In the
    /// stall the tank takes 30 L in 12 s.</summary>
    static void DriveOneStop(TelemetryPipeline p, double mean)
    {
        double t = 1000;
        int lap = 8;
        float fuel = 60;
        void Tick(float pct, bool pit = false, bool stall = false, bool cross = false)
        {
            if (cross) lap++;
            var f = new TelemetryFrame
            {
                SessionTime = t, SessionState = 4, FuelLevel = fuel, LapDistPct = pct, Lap = lap + 1, LapCompleted = lap,
                IsOnTrack = true, OnPitRoad = pit, PlayerCarInPitStall = stall,
            };
            p.Tick(in f);
        }
        void Run(float from, float to, double seconds, bool pit = false)
        {
            int n = (int)MathF.Ceiling((to - from) / 0.04f);
            for (int i = 1; i <= n; i++) { t += seconds / n; Tick(from + (to - from) * i / n, pit); }
        }

        Tick(0.97f);                                           // the previous lap, on track
        t += 2; Tick(0.0f, cross: true);                       // the line: the in-lap starts
        double lapStart = t;
        Run(0.0f, 0.95f, mean * 0.95);
        t += 0.1; Tick(0.97f, pit: true);                      // OnPitRoad turns on
        t += 5; Tick(0.99f, pit: true, stall: true);
        for (int i = 0; i < 12; i++) { t += 1; fuel += 2.5f; Tick(0.99f, pit: true, stall: true); } // 30 L in 12 s
        t = lapStart + mean + 20; Tick(0.01f, pit: true, cross: true); // the in-lap ends on pit road (20 s slower)
        t += 1; Tick(0.04f, pit: false);                       // pit exit
        Run(0.04f, 0.99f, mean * 0.9);
        t = lapStart + 2 * mean + 20 + 8; Tick(0.0f, cross: true); // the out-lap (8 s slower)
    }
}
