using System.Globalization;
using FuelPace.Core.Baselines;
using FuelPace.Core.Diagnostics;
using FuelPace.Core.Display;
using FuelPace.Core.Laps;
using FuelPace.Core.Pipeline;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;

namespace FuelPace.Tests.Pipeline;

/// <summary>PRD v3.1 §4–§6 end to end (DP1–DP5): the pipeline wires the stops planner and the race outlook. The LapSim
/// player runs 20 s laps at 20 Hz on a 100 L tank, against a baseline of the same pace (MÉD 2.373, lim 2.23).</summary>
public class StopsPipelineTests
{
    static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    const double Hz = 20;

    static string TimeRaceYaml(double seconds) =>
        SampleYaml.WithSessions(SampleYaml.SessionBlock(0, "Race", "unlimited", Sec(seconds)));

    static string Sec(double s) => s.ToString("F4", CultureInfo.InvariantCulture) + " sec";

    /// <summary>The fuel of the six-lap baseline the other pipeline tests use, at this test's 20 s pace.</summary>
    static ProfileDocument Profile20(SessionInfo info)
    {
        LapSample[] laps =
        [
            new(2.382, 20.22, 64, null), new(2.404, 20.07, 66, null), new(2.373, 19.99, 65, null),
            new(2.403, 19.88, 67, null), new(2.389, 19.78, 64, null), new(2.289, 20.27, 58, null),
        ];
        var doc = ProfileDocument.CreateFor(info);
        doc.Baseline = BaselineCalculator.Compute(laps, info.TankCapacityL, [new BopSignature(0, 0, info.TankCapacityL)], T0);
        return doc;
    }

    static LapSim Sim(double fuelPerLapL = 2.4, double startFuelL = 100, int startLap = 1, double startPct = 0) =>
        new(lapTimeS: 20, fuelPerLapL: fuelPerLapL, startFuelL: startFuelL, startLap: startLap, startPct: startPct, hz: Hz);

    /// <summary>Feeds frames straight into a pipeline (no .ibt) and keeps every publication with the frame behind it.</summary>
    sealed class Drive
    {
        public readonly TelemetryPipeline P;
        public readonly SessionInfo Info;
        public readonly List<(TelemetryFrame F, OverlayState S)> Pubs = [];
        long _ticks;

        public readonly List<GlanceView> Views = [];

        public Drive(string yaml, StrategyConfig? cfg = null, StopsConfig? stops = null, DiagLog? log = null)
        {
            Info = SessionInfoParser.Parse(yaml);
            P = new TelemetryPipeline(cfg ?? new StrategyConfig(), new FixedTimeProvider(T0), null, null, log);
            if (stops is not null) P.SetStopsConfig(stops);
            P.OnSessionContext(Info, Profile20(Info));
        }

        /// <summary>Ticks the frames; <paramref name="before"/> runs ahead of each frame (to send commands).</summary>
        public void Run(IEnumerable<TelemetryFrame> frames, Action<TelemetryFrame>? before = null)
        {
            foreach (var frame in frames)
            {
                var f = frame;
                before?.Invoke(f);
                bool strategy = _ticks++ % TelemetryPipeline.StrategyEvery == 0;
                P.Tick(in f);
                if (!strategy) continue;
                Pubs.Add((f, P.Overlay.Read()));
                Views.Add(P.Overlay.ReadView());
            }
        }

        public IEnumerable<(TelemetryFrame F, OverlayState S)> Where(Func<TelemetryFrame, OverlayState, bool> p) =>
            Pubs.Where(x => p(x.F, x.S));

        public (TelemetryFrame F, OverlayState S) First(Func<TelemetryFrame, OverlayState, bool> p) => Where(p).First();
    }

    static double Pos(in TelemetryFrame f) => f.Lap + f.LapDistPct;

    /// <summary>§4.3: the automatic X for the frame and the planner's MÉD.</summary>
    static int AutoBoxLap(in TelemetryFrame f, double meanL, double reserveL = 0.5) =>
        f.Lap + (int)Math.Floor((f.FuelLevel - reserveL) / meanL - (1 - f.LapDistPct) + 1e-9);

    /// <summary>The automatic X at the plan's c (D3): the last lap c covers, or with the goal P − 1 the lap after it (the
    /// window opening for P − 1 stops) when that one is feasible.</summary>
    static void AssertAutoBoxLap(in TelemetryFrame f, in StopsState s)
    {
        int floor = AutoBoxLap(f, s.PlanFuelL);
        if (s.BoxLap == floor) return;
        Assert.True(s.Outlook.MinusOneIsGoal && s.BoxLap == floor + 1, $"X {s.BoxLap}, automatic {floor} (goal {s.GoalStops})");
    }

    /// <summary>A 4 h race: 2.4 L/lap for ten laps, then 2.75 (the fixed X becomes infeasible: V31-7), and a stop with
    /// 85 L at the end of lap 34 (pit road from 34 · 0.90 to 35 · 0.15).</summary>
    static IEnumerable<TelemetryFrame> LongRace(int laps = 40) =>
        Sim(fuelPerLapL: 2.75).FuelPerLap(Enumerable.Repeat(2.4, 10).ToArray()).TimeRace(14400)
            .PitRoad(34, 0.90, 1).PitRoad(35, 0, 0.15).Refuel(34, 0.95, 85).Run(laps, endPct: 0.5);

    [Fact] // V31-5 and V31-7 end to end
    public void Long_timed_race_switches_to_stops_after_a_lap_and_never_shows_pit()
    {
        var d = new Drive(TimeRaceYaml(14400));
        d.Run(LongRace());

        // The first lap is the v3 race mode: PIT FALTAM (the flag is out of reach from the start).
        var before = d.Where((f, s) => Pos(f) < 2).ToList();
        Assert.NotEmpty(before);
        Assert.All(before, x => Assert.Equal(PlanMode.Race, x.S.Stops.Mode));
        Assert.Contains(before, x => x.S.State == SignalState.NotFeasible);

        // One full lap later: stops mode, X automatic, and no PIT from the very first publication (V31-5).
        var entry = d.First((f, s) => s.Stops.Mode == PlanMode.Stops);
        Assert.InRange(Pos(entry.F), 2.0, 2.02);
        AssertAutoBoxLap(entry.F, entry.S.Stops);
        Assert.Equal(entry.S.Stops.BoxLapsRemaining, entry.S.LapsRemaining, 9); // the engine got L_rest = Lr_stint
        Assert.NotEqual(SignalState.NotFeasible, entry.S.State);

        // From then on stops mode never shows NOT FEASIBLE for more than 1.5 s, and the engine follows Lr_stint.
        double since = double.NaN, longest = 0;
        foreach (var (f, s) in d.Where((f, s) => Pos(f) >= Pos(entry.F)))
        {
            Assert.Equal(PlanMode.Stops, s.Stops.Mode);
            if (s.State == SignalState.NotFeasible)
            {
                if (double.IsNaN(since)) since = f.SessionTime;
                longest = Math.Max(longest, f.SessionTime - since);
            }
            else since = double.NaN;
            if (s.State != SignalState.Inactive) Assert.Equal(s.Stops.BoxLapsRemaining, s.LapsRemaining, 9);
        }
        Assert.True(longest <= SignalHysteresis.HoldSeconds, $"NOT FEASIBLE shown for {longest} s in stops mode");

        // Feedback 2026-12-22 (D2): at 2.75 L/lap the line crossings move the automatic box lap earlier, before the panel
        // could go PIT (V31-7's mid-lap drop, BOX ↓, is covered by the planner's unit tests).
        var earlier = d.First((f, s) => Pos(f) > Pos(entry.F) && f.Lap < 34 && s.Stops.BoxLap < entry.S.Stops.BoxLap);
        Assert.False(earlier.S.Stops.BoxLapManual);
        AssertAutoBoxLap(earlier.F, earlier.S.Stops);

        // DP4: on pit road the page 2 keeps the Lr of the last run outside INATIVO and the fuel of the moment.
        var lastOnTrack = d.Where((f, s) => !f.OnPitRoad && f.Lap == 34).Last();
        var onPit = d.Where((f, s) => f.OnPitRoad).ToList();
        Assert.NotEmpty(onPit);
        Assert.All(onPit, x =>
        {
            Assert.Equal(SignalState.Inactive, x.S.State);
            Assert.True(x.S.Stops.OnPitRoad);
            Assert.True(x.S.Stops.Outlook.Available);
            Assert.Equal(lastOnTrack.S.Stops.Outlook.LapsToFlag, x.S.Stops.Outlook.LapsToFlag, 9);
        });
        var refuelled = onPit.Last();
        Assert.True(refuelled.F.FuelLevel > 90);
        Assert.Equal(Math.Max(0, lastOnTrack.S.Stops.Outlook.LapsToFlag * refuelled.S.Stops.PlanMeanL - (refuelled.F.FuelLevel - 0.5)),
            refuelled.S.Stops.Outlook.NeedL, 6);

        // The first crossing after the refuelled stop chooses X again, with the previous stint's mean (DP3).
        var line = d.First((f, s) => f.Lap == 36);
        AssertAutoBoxLap(line.F, line.S.Stops);
        Assert.False(line.S.Stops.BoxLapManual);
        Assert.Equal(1, line.S.Stops.Outlook.Stints.Count);
        Assert.False(line.S.Stops.Outlook.Stints.LastIsCurrent);
        Assert.Equal(line.S.Stops.Outlook.Stints.S0, line.S.Stops.PlanMeanL, 5);
        Assert.InRange(line.S.Stops.PlanMeanL, 2.4, 2.75);
        // … then, D2, an automatic X is the automatic value at every crossing and stays put mid-lap
        foreach (var lap in d.Where((f, s) => Pos(f) > Pos(line.F)).GroupBy(x => x.F.Lap))
        {
            var first = lap.First();
            AssertAutoBoxLap(first.F, first.S.Stops);
            Assert.All(lap, x => Assert.Equal(first.S.Stops.BoxLap, x.S.Stops.BoxLap));
        }

        // §6.4: two stints by now, the current one last.
        var last = d.Pubs[^1].S.Stops.Outlook.Stints;
        Assert.Equal(2, last.Count);
        Assert.True(last.LastIsCurrent);
        Assert.Equal(2.75, last.S1, 3);
    }

    [Fact] // Review Focus 1
    public void Driver_swap_recomputes_the_box_lap_on_return()
    {
        var d = new Drive(TimeRaceYaml(14400));
        // I drive ten laps and go into the pits at the end of lap 10 …
        var mine = Sim().TimeRace(14400).PitRoad(10, 0.9, 1).Run(9, endPct: 0.95).ToArray();
        d.Run(mine);
        var left = d.Pubs[^1].S.Stops;
        Assert.Equal(PlanMode.Stops, left.Mode);
        int oldX = left.BoxLap;
        Assert.InRange(oldX, 30, 45);

        // … a teammate drives for 20 minutes: outside the car the fuel reads 0 …
        var gone = mine[^1];
        double t0 = gone.SessionTime;
        var away = Enumerable.Range(1, (int)(1200 * Hz)).Select(k =>
        {
            var f = gone;
            f.SessionTime = t0 + k / Hz;
            f.SessionTimeRemain = 14400 - f.SessionTime;
            f.IsOnTrack = f.OnPitRoad = f.PlayerCarInPitStall = false;
            f.FuelLevel = 0;
            f.Speed = 0;
            return f;
        }).ToArray();
        d.Run(away);
        Assert.All(d.Where((f, s) => !f.IsOnTrack), x =>
        {
            Assert.Equal(SignalState.Inactive, x.S.State);
            Assert.False(x.S.Stops.Outlook.Available); // out of the car: nothing, as today
            Assert.False(x.S.Stops.InCar);
        });
        Assert.All(d.Where((f, s) => f.IsOnTrack), x => Assert.True(x.S.Stops.InCar));
        int returned = d.Pubs.Count;

        // … and I take over in the pits at lap 40 with a full tank, leave the pits on lap 41 and cross the line.
        double t1 = away[^1].SessionTime + 1 / Hz;
        var back = Sim(startLap: 40, startPct: 0.95).TimeRace(14400).PitRoad(40, 0.95, 1).PitRoad(41, 0, 0.1).Run(2, endPct: 0.5)
            .Select(f =>
            {
                f.SessionTime += t1;
                f.SessionTimeRemain = 14400 - f.SessionTime;
                return f;
            });
        d.Run(back);

        // Back in the car on pit road: page 2 has no Lr from before the swap ("—") until the first run on track (DP4).
        var inPits = d.Pubs.Skip(returned).TakeWhile(x => x.F.OnPitRoad).ToList();
        Assert.NotEmpty(inPits);
        Assert.All(inPits, x =>
        {
            Assert.True(x.S.Stops.InCar);
            Assert.True(x.S.Stops.OnPitRoad);
            Assert.False(x.S.Stops.Outlook.Available);
        });
        Assert.True(d.First((f, s) => f.Lap == 41 && !f.OnPitRoad).S.Stops.Outlook.Available);

        var outLap = d.Where((f, s) => f.Lap == 41 && !f.OnPitRoad).ToList();
        Assert.NotEmpty(outLap);
        Assert.All(outLap, x => Assert.NotEqual(oldX, x.S.Stops.BoxLap)); // the old X does not survive the out-lap
        var line = d.First((f, s) => f.Lap == 42);
        Assert.Equal(PlanMode.Stops, line.S.Stops.Mode);
        AssertAutoBoxLap(line.F, line.S.Stops);
        Assert.InRange(line.S.Stops.BoxLap, 80, 84);
        Assert.Equal(2.4, line.S.Stops.PlanMeanL, 3); // DP3: the stint I drove before the swap
        Assert.All(d.Where((f, s) => Pos(f) > Pos(line.F)), x => Assert.Equal(line.S.Stops.BoxLap, x.S.Stops.BoxLap));
    }

    [Fact] // Review Focus 3
    public void Session_change_resets_planner_and_stint_history()
    {
        string yaml = SampleYaml.WithSessions(SampleYaml.SessionBlock(0, "Practice", "unlimited", Sec(3600)),
            SampleYaml.SessionBlock(1, "Race", "unlimited", Sec(14400)));
        var d = new Drive(yaml);
        var practice = Sim().TimeRace(3600).Refuel(4, 0.5, 5).Run(7, endPct: 0.5).ToArray();
        d.Run(practice);
        var p = d.Pubs[^1].S.Stops;
        Assert.Equal(PlanMode.Stops, p.Mode);
        Assert.True(p.BoxLap > 0);
        Assert.Equal(2, p.Outlook.Stints.Count); // the stint before the refuel, then the one after it
        Assert.True(p.Outlook.Stints.LastIsCurrent);
        d.P.RequestStintAdjust(-1);

        double t = practice[^1].SessionTime;
        var race = Sim().TimeRace(14400).Run(2, endPct: 0.5).Select(f =>
        {
            f.SessionNum = 1;
            f.SessionTime += t;
            return f;
        });
        int firstRace = d.Pubs.Count;
        d.Run(race);
        var s = d.Pubs[firstRace].S.Stops;
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
        Assert.Equal(0, s.Outlook.Stints.Count);
        Assert.Equal(d.P.CurrentProfile!.Baseline!.FuelMeanL, s.PlanMeanL, 9); // no stint of the practice survives

        // a full lap of the race again before stops mode, with an automatic X (the −1 did not survive either)
        var entry = d.First((f, o) => f.SessionNum == 1 && o.Stops.Mode == PlanMode.Stops);
        Assert.InRange(Pos(entry.F), 2.0, 2.02);
        Assert.False(entry.S.Stops.BoxLapManual);
    }

    [Fact] // CFG-V31-01 off: the v3 publications
    public void Stops_off_is_the_v3_path()
    {
        var off = new Drive(TimeRaceYaml(14400), stops: new StopsConfig { Auto = false });
        var on = new Drive(TimeRaceYaml(14400));
        var frames = LongRace(laps: 4).ToArray();
        off.Run(frames);
        on.Run(frames);

        Assert.All(off.Pubs, x =>
        {
            Assert.Equal(PlanMode.Race, x.S.Stops.Mode);
            Assert.Equal(-1, x.S.Stops.BoxLap);
            Assert.True(double.IsNaN(x.S.Stops.BoxLapsRemaining));
            Assert.Equal(x.S.Stops.Outlook.LapsToFlag, x.S.LapsRemaining, 9); // to the flag
        });
        // PIT FALTAM the whole race: the v3 behaviour this release fixes
        Assert.All(off.Pubs.Skip(1), x => Assert.Equal(SignalState.NotFeasible, x.S.State));
        // and until stops mode turns on, both publish the same v3 state
        for (int k = 0; k < off.Pubs.Count && on.Pubs[k].S.Stops.Mode == PlanMode.Race; k++)
            Assert.Equal(off.Pubs[k].S with { Stops = default }, on.Pubs[k].S with { Stops = default });
        Assert.Contains(on.Pubs, x => x.S.Stops.Mode == PlanMode.Stops);
    }

    [Fact] // DP1: a configured stint mode wins; the commands asked meanwhile do not fire later
    public void Manual_stint_mode_wins_over_stops()
    {
        var d = new Drive(TimeRaceYaml(14400), cfg: new StrategyConfig { Mode = LapsMode.Stint, StintLaps = 30 });
        var frames = Sim().TimeRace(14400).Run(6, endPct: 0.5).ToArray();
        int split = Array.FindIndex(frames, f => f.Lap == 4);
        bool sent = false;
        d.Run(frames.Take(split), f =>
        {
            if (sent || f.Lap != 2 || f.LapDistPct < 0.5f) return;
            d.P.RequestStintAdjust(+1);
            sent = true;
        });
        Assert.Equal((0, false), d.P.PendingStintRequests);
        Assert.All(d.Pubs, x =>
        {
            Assert.Equal(PlanMode.Race, x.S.Stops.Mode);
            Assert.True(x.S.IsStintMode);
        });
        // page 2 still counts to the flag, not to the end of the manual stint
        Assert.All(d.Where((f, s) => f.Lap >= 3), x => Assert.True(x.S.Stops.Outlook.LapsToFlag > 300));

        d.P.SetConfig(new StrategyConfig());
        d.Run(frames.Skip(split));
        var entry = d.First((f, s) => s.Stops.Mode == PlanMode.Stops);
        Assert.InRange(Pos(entry.F), 5.0, 5.02); // a full lap after the switch to auto
        Assert.False(entry.S.Stops.BoxLapManual);
        AssertAutoBoxLap(entry.F, entry.S.Stops);
    }

    [Fact] // §5 pills
    public void Window_caution_and_extra_stop_pills()
    {
        // 1300 s at 20 s laps: ~65 laps for a tank of ~41: one stop, the window opening around lap 24.
        var d = new Drive(TimeRaceYaml(1300));
        var frames = Sim().TimeRace(1300).Caution(26, 0.2, 0.6).Run(26, endPct: 0.9).ToArray();
        bool minus = false, autoSent = false;
        d.Run(frames, f =>
        {
            if (!minus && f.Lap == 3 && f.LapDistPct >= 0.5f)
            {
                d.P.RequestStintAdjust(-25);
                minus = true;
            }
            if (!autoSent && f.Lap == 4 && f.LapDistPct >= 0.5f)
            {
                d.P.RequestStintAuto();
                autoSent = true;
            }
        });

        var early = d.Where((f, s) => f.Lap == 3 && f.LapDistPct < 0.5).Last().S.Stops;
        Assert.Equal(PlanMode.Stops, early.Mode);
        Assert.Equal(1, early.Outlook.Stops);
        Assert.True(early.Outlook.WindowOpensIn > 10);
        Assert.Equal(StopsPills.None, early.Pills);

        // X moved before the opening: stopping there adds a stop
        var moved = d.Where((f, s) => f.Lap == 3 && f.LapDistPct > 0.52).First().S.Stops;
        Assert.Equal(early.BoxLap - 25, moved.BoxLap);
        Assert.True(moved.BoxLapManual);
        Assert.Equal(StopsPills.ExtraStop, moved.Pills);
        var auto = d.Where((f, s) => f.Lap == 4 && f.LapDistPct > 0.52).First().S.Stops;
        Assert.False(auto.BoxLapManual);
        Assert.Equal(StopsPills.None, auto.Pills);

        // the window opens on its own later in the stint; under caution it also asks "PIT? AMARELA"
        var open = d.First((f, s) => s.Stops.Pills.HasFlag(StopsPills.Window));
        Assert.True(open.S.Stops.Outlook.WindowOpen);
        Assert.InRange(open.F.Lap, 20, 26);
        Assert.All(d.Where((f, s) => Pos(f) > Pos(open.F)), x => Assert.True(x.S.Stops.Pills.HasFlag(StopsPills.Window)));
        var caution = d.Where((f, s) => f.Lap == 26 && f.LapDistPct is > 0.25f and < 0.55f).ToList();
        Assert.NotEmpty(caution);
        Assert.All(caution, x =>
        {
            Assert.True(x.S.Stops.Caution);
            Assert.Equal(StopsPills.Window | StopsPills.PitCaution, x.S.Stops.Pills);
        });
        Assert.All(d.Where((f, s) => f.Lap == 26 && f.LapDistPct > 0.65), x => Assert.Equal(StopsPills.Window, x.S.Stops.Pills));
    }

    [Fact] // Review Focus 4: no tank capacity in the session and none set by hand
    public void Unknown_tank_keeps_race_mode_and_blank_outlook()
    {
        string yaml = TimeRaceYaml(14400).Replace("DriverCarFuelMaxLtr: 100.000", "DriverCarFuelMaxLtr: 0.000");
        var d = new Drive(yaml);
        d.Run(Sim().TimeRace(14400).Run(3, endPct: 0.5));
        Assert.All(d.Pubs, x =>
        {
            Assert.Equal(PlanMode.Race, x.S.Stops.Mode);
            Assert.False(x.S.Stops.Outlook.Available);
        });

        // the manual capacity (CFG-V31-05) brings it back
        var manual = new Drive(yaml, stops: new StopsConfig { TankOverrideL = 100 });
        manual.Run(Sim().TimeRace(14400).Run(3, endPct: 0.5));
        Assert.Contains(manual.Pubs, x => x.S.Stops.Mode == PlanMode.Stops);
        Assert.True(manual.Pubs[^1].S.Stops.Outlook.Available);
    }

    [Fact] // Review Focus 2 end to end: a drive-through (pit road, no fuel) leaves X alone
    public void Pit_stop_without_refuel_keeps_the_box_lap_end_to_end()
    {
        var d = new Drive(TimeRaceYaml(14400));
        d.Run(Sim().TimeRace(14400).PitRoad(15, 0.9, 1).PitRoad(16, 0, 0.15).Run(18, endPct: 0.5));
        var before = d.Where((f, s) => f.Lap == 15 && f.LapDistPct < 0.85).Last().S.Stops;
        Assert.Equal(PlanMode.Stops, before.Mode);
        Assert.Contains(d.Pubs, x => x.F.OnPitRoad);
        Assert.All(d.Where((f, s) => Pos(f) > 15.5), x => Assert.Equal(PlanMode.Stops, x.S.Stops.Mode));
        // On pit road (INATIVO, its line crossing included) X does not move …
        Assert.All(d.Where((f, s) => f.OnPitRoad), x => Assert.Equal(before.BoxLap, x.S.Stops.BoxLap));
        // … and after it an automatic X is the automatic value at each crossing (D2), with no refuel resetting anything
        foreach (var lap in d.Where((f, s) => Pos(f) > 16.15 && !f.OnPitRoad).GroupBy(x => x.F.Lap).Skip(1))
        {
            var first = lap.First();
            Assert.False(first.S.Stops.BoxLapManual);
            AssertAutoBoxLap(first.F, first.S.Stops);
            Assert.All(lap, x => Assert.Equal(first.S.Stops.BoxLap, x.S.Stops.BoxLap));
        }
    }

    [Fact] // fix round 1 (the user's decision): in the last stint "box em" never exceeds "faltam"
    public void Last_stint_box_em_never_exceeds_the_laps_to_the_flag()
    {
        // ~65 laps; a 70 L stop at the end of lap 30 leaves ~34 laps on a tank that covers ~40: the flag is reachable, so
        // race mode comes back one lap after the pit exit; on the out-lap the automatic X lies past the flag.
        var d = new Drive(TimeRaceYaml(1300));
        d.Run(Sim().TimeRace(1300).PitRoad(30, 0.9, 1).PitRoad(31, 0, 0.15).Refuel(30, 0.95, 70).Run(33, endPct: 0.5));

        var stops = d.Where((f, s) => s.Stops.Mode == PlanMode.Stops && s.State != SignalState.Inactive).ToList();
        Assert.NotEmpty(stops);
        Assert.All(stops, x =>
        {
            Assert.True(x.S.Stops.BoxLapsRemaining <= x.S.Stops.Outlook.LapsToFlag + 1e-9,
                $"box em {x.S.Stops.BoxLapsRemaining} > faltam {x.S.Stops.Outlook.LapsToFlag}");
            Assert.Equal(x.S.Stops.BoxLapsRemaining, x.S.LapsRemaining, 9); // the engine got the capped value
        });
        // the cap was really in use: X stayed past the flag
        var capped = stops.Where(x => x.F.Lap >= 31).ToList();
        Assert.NotEmpty(capped);
        Assert.All(capped, x =>
        {
            Assert.True(StintPlanner.LapsToBox(x.S.Stops.BoxLap, x.F.Lap, x.F.LapDistPct, double.NaN) > x.S.Stops.Outlook.LapsToFlag);
            Assert.Equal(x.S.Stops.Outlook.LapsToFlag, x.S.Stops.BoxLapsRemaining, 9);
            Assert.True(double.IsNaN(x.S.Stops.PlusOneSaveL));
        });
        // and race mode came back
        Assert.Equal(PlanMode.Race, d.Pubs[^1].S.Stops.Mode);
    }

    [Fact] // feedback 2026-12-19 / 2026-12-22 (D4): before the last stop page 1 says what to put in, PRÓX's number
    public void Before_the_last_stop_page_one_says_what_to_put_in()
    {
        var log = new DiagLog(DiagLevel.Info, 1 << 16);
        var d = new Drive(TimeRaceYaml(1300), log: log);
        d.Run(Sim().TimeRace(1300).PitRoad(30, 0.9, 1).PitRoad(31, 0, 0.15).Refuel(30, 0.95, 70).Run(33, endPct: 0.5));

        int shown = 0;
        for (int i = 0; i < d.Pubs.Count; i++)
        {
            var (f, s) = d.Pubs[i];
            var v = d.Views[i];
            bool last = s.Stops.Mode == PlanMode.Stops && s.Stops.Outlook.Stops == 1 && v.Mode == GlanceMode.Full
                && v.Decision is DecisionKind.Ok or DecisionKind.Economize;
            if (!last) { Assert.Equal(NoBoxKind.None, v.NoBox); continue; }
            ref readonly var o = ref s.Stops.Outlook;
            if (o.Next == NextFill.Liters)
            {
                Assert.Equal(NoBoxKind.Liters, v.NoBox);
                Assert.Equal((float)Math.Ceiling(o.NextLiters - 1e-9), v.NoBoxLiters); // one number: page 2's PRÓX
                Assert.Equal(RaceViewBuilder.Build(in s).NextLiters, (short)v.NoBoxLiters);
            }
            else Assert.Equal(NoBoxKind.Full, v.NoBox);
            Assert.Equal((sbyte)0, v.NoBoxMore);
            shown++;
        }
        Assert.True(shown > 100, $"shown {shown} times");
        Assert.Equal(NoBoxKind.None, d.Views[^1].NoBox); // refuelled, race mode again

        // the log of a release build has the plan at the line and at half lap
        var buf = new DiagRecord[1 << 16];
        int n = log.DrainRecords(buf);
        var plans = buf.Take(n).Where(r => r.Event == DiagEvent.LapPlan).ToList();
        for (int lap = 5; lap <= 29; lap++)
        {
            var two = plans.Where(r => r.I0 == lap).ToList();
            Assert.Equal(2, two.Count);
            foreach (var r in two)
            {
                var (f, s) = d.Pubs.Single(x => x.F.SessionTime == r.SessionTime);
                Assert.Equal(DiagLevel.Info, r.Level);
                Assert.Equal(s.Stops.BoxLap, r.I1);
                Assert.Equal(f.FuelLevel, r.A, 6);
                double refL = Math.Round(double.IsNaN(s.LapProjectionL) ? s.LastLapL : s.LapProjectionL, 2);
                Assert.Equal(f.FuelLevel - 0.5 - s.LapsRemaining * refL, r.B, 6);
                Assert.Equal(s.Stops.Outlook.LapsToFlag, r.C, 6);
                Assert.Equal(-s.Stops.Outlook.NeedL, r.D, 6);
            }
        }
        Assert.Equal(-1, plans[^1].I1); // race mode: no box lap
        Assert.True(plans[^1].D > 0);

        // feedback 2026-12-22 (D6): each LapPlan has a LapGoal: the goal, the plan's L/lap and the NO BOX number (-1 CHEIO)
        var goals = buf.Take(n).Where(r => r.Event == DiagEvent.LapGoal).ToList();
        Assert.Equal(plans.Count, goals.Count);
        int liters = 0;
        foreach (var r in goals)
        {
            Assert.Contains(plans, x => x.SessionTime == r.SessionTime && x.I0 == r.I0);
            int k = d.Pubs.FindIndex(x => x.F.SessionTime == r.SessionTime);
            var (_, s) = d.Pubs[k];
            var v = d.Views[k];
            Assert.Equal(DiagLevel.Info, r.Level);
            Assert.Equal(s.Stops.GoalStops, r.I1);
            Assert.Equal(s.Stops.PlanFuelL, r.A, 6);
            double nextL = v.NoBox switch { NoBoxKind.Liters => v.NoBoxLiters, NoBoxKind.Full => -1, _ => double.NaN };
            Assert.Equal(nextL, r.B, 6);
            if (v.NoBox == NoBoxKind.Liters) liters++;
        }
        Assert.True(liters > 10, $"NO BOX liters logged {liters} times");
    }

    // ---- StintTracker: the previous stint's mean (DP3) and the last four stints (§6.4)

    static CompletedLap Lap(double start, double end, double fuelL, LapReasons reasons = LapReasons.None)
    {
        var l = new CompletedLap { StartTime = start, EndTime = end, FuelUsedL = fuelL, TimeS = end - start, Reasons = reasons };
        l.Stats.StartObserved = l.Stats.EndObserved = true;
        return l;
    }

    static void Frame(StintTracker s, double t, float fuel, bool pit = false)
    {
        var f = new TelemetryFrame { SessionTime = t, FuelLevel = fuel, OnPitRoad = pit, IsOnTrack = true };
        s.Update(in f);
    }

    /// <summary>One stint of valid laps of <paramref name="fuel"/> L from <paramref name="t"/>, then a pit stop.</summary>
    static double Stint(StintTracker s, double t, params double[] fuel)
    {
        foreach (var l in fuel)
        {
            var lap = Lap(t, t + 80, l);
            s.OnLapCompleted(in lap);
            t += 80;
        }
        Frame(s, t + 1, 50, pit: true);
        Frame(s, t + 2, 50, pit: false); // pit exit: the next stint
        return t + 3;
    }

    [Fact]
    public void Tracker_keeps_the_previous_stint_mean_and_the_last_four_stints()
    {
        var s = new StintTracker(2);
        Frame(s, 0, 100);
        Assert.True(double.IsNaN(s.PreviousStintMeanL));
        Assert.Equal(0, s.History.Count);

        double t = Stint(s, 1, 2.0, 2.2, 2.4); // the whole stint's valid laps, not the window of 2
        Assert.Equal(2.2, s.PreviousStintMeanL, 9);
        Assert.Equal(1, s.History.Count);
        Assert.False(s.History.LastIsCurrent);

        // a stint with fewer than 2 valid laps (a drive-through) is not a stint mean: the previous one stays
        var invalid = Lap(t, t + 80, 3.0, LapReasons.Pit);
        s.OnLapCompleted(in invalid);
        var one = Lap(t + 80, t + 160, 2.9);
        s.OnLapCompleted(in one);
        Frame(s, t + 161, 50, pit: true);
        Frame(s, t + 162, 50, pit: false);
        t += 163;
        Assert.Equal(2.2, s.PreviousStintMeanL, 9);
        Assert.Equal(1, s.History.Count);

        t = Stint(s, t, 2.5, 2.5);
        t = Stint(s, t, 2.6, 2.6);
        t = Stint(s, t, 2.7, 2.7);
        var h = s.History;
        Assert.Equal(4, h.Count);
        Assert.Equal(2.2f, h.S0, 5);
        Assert.Equal(2.7f, h.S3, 5);
        Assert.False(h.LastIsCurrent);
        Assert.Equal(2.7, s.PreviousStintMeanL, 9);

        // the stint in progress joins once it has 2 valid laps, as the newest, and the oldest leaves
        var a = Lap(t, t + 80, 2.8);
        s.OnLapCompleted(in a);
        Assert.False(s.History.LastIsCurrent);
        var b = Lap(t + 80, t + 160, 3.0);
        s.OnLapCompleted(in b);
        h = s.History;
        Assert.Equal(4, h.Count);
        Assert.True(h.LastIsCurrent);
        Assert.Equal(2.5f, h.S0, 5);
        Assert.Equal(2.9f, h.S3, 5);

        s.Reset(); // new session (Review Focus 3)
        Assert.True(double.IsNaN(s.PreviousStintMeanL));
        Assert.Equal(0, s.History.Count);
        Assert.True(float.IsNaN(s.History.S0));
    }
}
