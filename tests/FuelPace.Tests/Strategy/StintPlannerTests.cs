using FuelPace.Core.Strategy;

namespace FuelPace.Tests.Strategy;

/// <summary>PRD v3.1 §4.1, §4.3, §12 (V31-2, V31-5, V31-7) and DP7: the stops planner, driven with hand-made inputs.</summary>
public class StintPlannerTests
{
    /// <summary>The §12 fixture at (lap, pct) with C liters: res 0.5, U 99.5, MÉD = ref = 2.37, lim 2.23, the line as the
    /// pit entry, the flag out of reach (NOT FEASIBLE) and the shown state blue.</summary>
    static PlannerInput At(int lap, double pct, double fuelL, double t = 0) => new()
    {
        SessionTime = t == 0 ? 1000 + (lap + pct) * 100 : t,
        FuelL = fuelL, ReserveL = 0.5, LapDistPct = pct, PlanMeanL = 2.37, FeasibleMinL = 2.23, UsableTankL = 99.5,
        PitEntryPct = double.NaN, RefL = 2.37, Lap = lap,
        FlagRawState = SignalState.NotFeasible, ShownState = SignalState.Blue,
        Enabled = true,
    };

    static StopsState Run(StintPlanner p, in PlannerInput i)
    {
        var s = StopsState.None;
        p.Update(in i, ref s);
        return s;
    }

    /// <summary>A planner already in stops mode (one lap of NOT FEASIBLE from lap 89), with X chosen at lap 90 on 20 L.</summary>
    static StintPlanner InStops()
    {
        var p = new StintPlanner();
        Assert.Equal(PlanMode.Race, Run(p, At(89, 0, 22.4)).Mode);
        Assert.Equal(PlanMode.Race, Run(p, At(89, 0.5, 21.2)).Mode);
        var s = Run(p, At(90, 0, 20));
        Assert.Equal(PlanMode.Stops, s.Mode);
        Assert.Equal(97, s.BoxLap); // 90 + floor(19.5 / 2.37 − 1) = 90 + floor(7.23)
        return p;
    }

    /// <summary>From <see cref="InStops"/>: the box at lap 97, a refuel, and the first line crossing after the pit exit at
    /// lap 100 on 98 L (V31-2's fixture).</summary>
    static (StintPlanner Planner, StopsState State) AfterRefuelAtLap100()
    {
        var p = InStops();
        Run(p, At(97, 0.5, 3));
        var pit = At(97, 0.97, 2);
        pit.Inactive = pit.OnPitRoad = true;
        pit.FlagRawState = pit.ShownState = SignalState.Inactive;
        Run(p, pit);
        pit = At(98, 0.1, 98);
        pit.Inactive = pit.OnPitRoad = pit.RefuelledThisStop = pit.CrossedLine = true;
        pit.FlagRawState = pit.ShownState = SignalState.Inactive;
        Run(p, pit);
        var outLap = At(99, 0.5, 99.2);
        outLap.RefuelledThisStop = true;
        Run(p, outLap);
        var line = At(100, 0, 98);
        line.RefuelledThisStop = line.CrossedLine = true;
        return (p, Run(p, line));
    }

    [Fact]
    public void V31_2_auto_box_lap()
    {
        var (_, s) = AfterRefuelAtLap100();
        Assert.Equal(PlanMode.Stops, s.Mode);
        Assert.Equal(140, s.BoxLap); // 100 + floor(41.139 − 1)
        Assert.Equal(41, s.BoxLapsRemaining, 9);
        Assert.False(s.BoxLapManual);
        Assert.Equal(2.37, s.PlanMeanL);
        // "+1 v −0.05": 2.37 − 97.5 / 42 = 0.0486, and 97.5 / 42 = 2.32 ≥ 2.23
        Assert.Equal(2.37 - 97.5 / 42, s.PlusOneSaveL, 9);
        Assert.Equal(0.05, Math.Round(s.PlusOneSaveL, 2));
        Assert.Equal(StopsPills.None, s.Pills);
    }

    [Fact]
    public void V31_2_plus_one_until_max()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(+1);
        var s = Run(p, At(100, 0, 98, t: 5000));
        Assert.Equal(141, s.BoxLap);
        Assert.Equal(42, s.BoxLapsRemaining, 9);
        Assert.True(s.BoxLapManual);
        Assert.Equal(2.37 - 97.5 / 43, s.PlusOneSaveL, 9); // 97.5 / 43 = 2.27 ≥ 2.23

        p.Adjust(+1);
        s = Run(p, At(100, 0, 98, t: 5001));
        Assert.Equal(142, s.BoxLap);
        Assert.True(double.IsNaN(s.PlusOneSaveL)); // 97.5 / 44 = 2.22 < 2.23: no "+1 v"
        Assert.Equal(StopsPills.None, s.Pills);

        p.Adjust(+1); // round2(97.5 / 44) = 2.22 < round2(2.23): refused
        s = Run(p, At(100, 0, 98, t: 5002));
        Assert.Equal(142, s.BoxLap);
        Assert.True(s.Pills.HasFlag(StopsPills.Max));
        s = Run(p, At(100, 0, 98, t: 5003.9)); // DP7: 2 s of session time
        Assert.True(s.Pills.HasFlag(StopsPills.Max));
        s = Run(p, At(100, 0, 98, t: 5004));
        Assert.False(s.Pills.HasFlag(StopsPills.Max));
        Assert.Equal(142, s.BoxLap);
    }

    [Fact]
    public void A_net_plus_two_is_applied_one_lap_at_a_time()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(+1);
        p.Adjust(+2); // 141, 142, then 143 is refused
        var s = Run(p, At(100, 0, 98));
        Assert.Equal(142, s.BoxLap);
        Assert.True(s.Pills.HasFlag(StopsPills.Max));
    }

    [Fact]
    public void Minus_one_and_back_to_auto()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(-1);
        var s = Run(p, At(100, 0, 98));
        Assert.Equal(139, s.BoxLap);
        Assert.Equal(40, s.BoxLapsRemaining, 9);
        Assert.True(s.BoxLapManual);

        p.BackToAuto();
        s = Run(p, At(100, 0, 98));
        Assert.Equal(140, s.BoxLap);
        Assert.False(s.BoxLapManual);

        // The box lap never goes behind the car: −50 stops at this lap.
        p.Adjust(-50);
        s = Run(p, At(100, 0.5, 96.8));
        Assert.Equal(100, s.BoxLap);
        Assert.Equal(0.5, s.BoxLapsRemaining, 9);
    }

    [Fact]
    public void Back_to_auto_then_a_later_adjust_applies_both_in_order()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(-3);
        p.BackToAuto(); // drops the −3 asked before it
        p.Adjust(+1);
        var s = Run(p, At(100, 0, 98));
        Assert.Equal(141, s.BoxLap);
        Assert.True(s.BoxLapManual);
    }

    [Fact]
    public void V31_5_mode_switch_after_one_full_lap()
    {
        var p = new StintPlanner();
        // C 74 at lap 100 on the line, Lr 34: NOT FEASIBLE to the flag. One full lap of race mode first.
        Assert.Equal(PlanMode.Race, Run(p, At(100, 0, 74)).Mode);
        var s = Run(p, At(100, 0.99, 71.6));
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
        Assert.True(double.IsNaN(s.BoxLapsRemaining) && double.IsNaN(s.PlusOneSaveL));

        s = Run(p, At(101, 0, 74)); // the same LapDistPct one lap on
        Assert.Equal(PlanMode.Stops, s.Mode);
        Assert.Equal(101 + 30, s.BoxLap); // LapAtual + floor(31.01 − 1)
        Assert.Equal(31, s.BoxLapsRemaining, 9);

        // Back to race mode only after a whole lap of a feasible flag (blue or red), uninterrupted.
        var feasible = At(120, 0.5, 30);
        feasible.FlagRawState = SignalState.Blue;
        Assert.Equal(PlanMode.Stops, Run(p, feasible).Mode);
        Assert.Equal(PlanMode.Stops, Run(p, At(120, 0.8, 29)).Mode); // NOT FEASIBLE again: the count starts over
        feasible = At(121, 0, 28);
        feasible.FlagRawState = SignalState.Blue;
        Assert.Equal(PlanMode.Stops, Run(p, feasible).Mode);
        feasible = At(121, 0.5, 27);
        feasible.FlagRawState = SignalState.Red;
        Assert.Equal(PlanMode.Stops, Run(p, feasible).Mode);
        feasible = At(121, 0.99, 26);
        feasible.FlagRawState = SignalState.Blue;
        Assert.Equal(PlanMode.Stops, Run(p, feasible).Mode);
        feasible = At(122, 0, 25);
        feasible.FlagRawState = SignalState.Red;
        s = Run(p, feasible);
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
    }

    [Fact] // a pit road (INATIVO) or a missing baseline neither confirms nor keeps a pending switch
    public void A_non_colour_flag_state_restarts_the_lap_count()
    {
        var p = new StintPlanner();
        Run(p, At(100, 0, 74));
        var noBase = At(100, 0.5, 72.8);
        noBase.FlagRawState = SignalState.NoBaseline;
        Run(p, noBase);
        Assert.Equal(PlanMode.Race, Run(p, At(100, 0.6, 72.6)).Mode);
        Assert.Equal(PlanMode.Race, Run(p, At(101, 0, 71.6)).Mode); // only 0.4 lap since the restart
        Assert.Equal(PlanMode.Stops, Run(p, At(101, 0.6, 70.2)).Mode);
    }

    [Fact]
    public void V31_7_box_lap_drops_when_not_feasible()
    {
        var (p, _) = AfterRefuelAtLap100();
        // Lap 120 on 40 L: 39.5 / 21 = 1.88 < 2.23, and the shown state went NOT FEASIBLE (after its 1.5 s).
        var i = At(120, 0, 40);
        i.ShownState = SignalState.NotFeasible;
        var s = Run(p, i);
        // The largest feasible X: Lr_stint 17 → 39.5 / 17 = 2.32 ≥ 2.23; 18 → 2.19 is not.
        Assert.Equal(136, s.BoxLap);
        Assert.Equal(17, s.BoxLapsRemaining, 9);
        Assert.True(s.Pills.HasFlag(StopsPills.BoxDown));
        Assert.False(s.BoxLapManual);

        // DP7: BOX ↓ stays until the next line crossing, and X stays where it fell.
        s = Run(p, At(120, 0.5, 38.8));
        Assert.True(s.Pills.HasFlag(StopsPills.BoxDown));
        Assert.Equal(136, s.BoxLap);
        var line = At(121, 0, 37.6);
        line.CrossedLine = true;
        s = Run(p, line);
        Assert.False(s.Pills.HasFlag(StopsPills.BoxDown));
        // Feedback 2026-12-22 (D2): the crossing chooses the automatic X again, with MÉD: 121 + floor(37.1 / 2.37 − 1)
        Assert.Equal(135, s.BoxLap);
    }

    [Fact] // with nothing feasible the box lap falls to the next pit entry
    public void Nothing_feasible_drops_to_the_next_pit_entry()
    {
        var (p, _) = AfterRefuelAtLap100();
        var i = At(130, 0.5, 1);
        i.ShownState = SignalState.NotFeasible;
        var s = Run(p, i);
        Assert.Equal(130, s.BoxLap);
        Assert.Equal(0.5, s.BoxLapsRemaining, 9);
        Assert.True(s.Pills.HasFlag(StopsPills.BoxDown));
    }

    [Fact]
    public void Pit_entry_pct_shortens_the_stint()
    {
        var (p, _) = AfterRefuelAtLap100();
        var i = At(100, 0.5, 96.8);
        i.PitEntryPct = 0.97;
        var s = Run(p, i);
        Assert.Equal(140, s.BoxLap);
        Assert.Equal((140 - 100) + (0.97 - 0.5), s.BoxLapsRemaining, 9);

        // The automatic X counts to the pit entry too: 100 + floor(97.5 / 2.37 − (0.97 − 0)) = 100 + floor(40.17)
        p.BackToAuto();
        i = At(100, 0, 98);
        i.PitEntryPct = 0.97;
        s = Run(p, i);
        Assert.Equal(140, s.BoxLap);
        Assert.Equal(40.97, s.BoxLapsRemaining, 9);
        // past the pit entry on this lap, the box lap cannot be this one
        p.Adjust(-60);
        i = At(100, 0.98, 95.7);
        i.PitEntryPct = 0.97;
        s = Run(p, i);
        Assert.Equal(101, s.BoxLap);
        Assert.Equal(1 + (0.97 - 0.98), s.BoxLapsRemaining, 9);
    }

    [Fact] // Review Focus 2: a drive-through or a tyres-only stop leaves X alone
    public void Pit_stop_without_refuel_keeps_the_box_lap()
    {
        var (p, _) = AfterRefuelAtLap100();
        Run(p, At(110, 0.9, 74.3));
        var pit = At(110, 0.97, 74.1);
        pit.Inactive = pit.OnPitRoad = true;
        pit.FlagRawState = pit.ShownState = SignalState.Inactive;
        Run(p, pit);
        pit = At(111, 0.05, 73.9);
        pit.Inactive = pit.OnPitRoad = pit.CrossedLine = true;
        pit.FlagRawState = pit.ShownState = SignalState.Inactive;
        Assert.Equal(140, Run(p, pit).BoxLap);
        Run(p, At(111, 0.3, 73.3));
        // D2: the crossing chooses an automatic X again; at 2.37 L/lap since lap 100 it is the same lap
        var line = At(112, 0, 98 - 12 * 2.37);
        line.CrossedLine = true;
        var s = Run(p, line);
        Assert.Equal(140, s.BoxLap);
        Assert.Equal(PlanMode.Stops, s.Mode);
    }

    [Fact] // the box lap went by without a stop: it cannot stay behind the car
    public void A_box_lap_passed_without_stopping_is_recomputed()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(-30);
        Assert.Equal(110, Run(p, At(100, 0, 98)).BoxLap);
        var s = Run(p, At(111, 0.1, 72));
        Assert.Equal(111 + (int)Math.Floor(71.5 / 2.37 - 0.9), s.BoxLap);
        Assert.False(s.BoxLapManual);
    }

    [Fact] // the commands that arrive while the planner cannot use them never fire later
    public void Disabled_planner_stays_in_race_mode()
    {
        var p = new StintPlanner();
        var off = At(100, 0, 74);
        off.Enabled = false;
        Run(p, off);
        p.Adjust(+1);
        p.BackToAuto();
        off = At(101, 0.5, 70.4);
        off.Enabled = false;
        var s = Run(p, off);
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);

        // Enabled now: one lap of race mode, then the automatic X, without the +1 asked while off.
        Run(p, At(102, 0, 74));
        p.Adjust(-1); // race mode: nothing to adjust, and it is dropped
        Run(p, At(102, 0.5, 72.8));
        s = Run(p, At(103, 0, 74));
        Assert.Equal(PlanMode.Stops, s.Mode);
        Assert.Equal(133, s.BoxLap);
        Assert.False(s.BoxLapManual);

        // Turned off mid-stint: back to race mode at once.
        off = At(103, 0.5, 72.8);
        off.Enabled = false;
        s = Run(p, off);
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
    }

    [Fact] // Review Focus 4: without U the stops mode does not turn on
    public void Unknown_tank_keeps_race_mode()
    {
        var p = new StintPlanner();
        for (int lap = 100; lap < 104; lap++)
        {
            var i = At(lap, 0, 74);
            i.UsableTankL = double.NaN;
            var s = Run(p, i);
            Assert.Equal(PlanMode.Race, s.Mode);
            Assert.Equal(-1, s.BoxLap);
        }
    }

    [Fact] // Review Focus 3: a new session forgets the mode and X
    public void Reset_goes_back_to_race_mode_without_a_box_lap()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(+1);
        p.Reset();
        var s = Run(p, At(100, 0, 98));
        Assert.Equal(PlanMode.Race, s.Mode);
        Assert.Equal(-1, s.BoxLap);
        Assert.Equal(PlanMode.Race, Run(p, At(100, 0.5, 96.8)).Mode);
        s = Run(p, At(101, 0, 95.6));
        Assert.Equal(PlanMode.Stops, s.Mode);
        Assert.False(s.BoxLapManual); // the +1 asked before the reset is gone
    }

    [Fact] // §4.3: only a crossing after a refuelled stop chooses a manual X again; a plain crossing keeps it (D2)
    public void Only_a_refuelled_crossing_recomputes_the_box_lap()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(-5);
        Assert.Equal(135, Run(p, At(100, 0.5, 96.8)).BoxLap);
        var line = At(101, 0, 95.6);
        line.CrossedLine = true;
        Assert.Equal(135, Run(p, line).BoxLap);
        line = At(102, 0, 98);
        line.CrossedLine = line.RefuelledThisStop = true;
        var s = Run(p, line);
        Assert.Equal(142, s.BoxLap); // 102 + floor(41.139 − 1)
        Assert.False(s.BoxLapManual);
    }

    [Fact] // the out-lap of a refuelled stop: the X of the stint before must not survive it ("BOX esta volta" after the stop)
    public void After_a_refuelled_stop_X_follows_the_automatic_value_until_the_line()
    {
        var p = InStops(); // X = 97, chosen on 20 L
        var outLap = At(97, 0.2, 90); // refuelled, pit exit before the line
        outLap.RefuelledThisStop = true;
        var s = Run(p, outLap);
        Assert.Equal(97 + (int)Math.Floor(89.5 / 2.37 - 0.8), s.BoxLap); // the provisional automatic X, not 97
        Assert.True(s.BoxLapsRemaining > 30);

        var line = At(98, 0, 88);
        line.CrossedLine = line.RefuelledThisStop = true;
        s = Run(p, line);
        int x = 98 + (int)Math.Floor(87.5 / 2.37 - 1);
        Assert.Equal(x, s.BoxLap);
        // fixed mid-lap, even though the automatic value would move (D2: only the next crossing moves it)
        Assert.Equal(x, Run(p, At(98, 0.5, 80)).BoxLap);
    }

    // ---- Feedback 2026-12-22 (D2): an automatic X is chosen again at every line crossing ----

    static PlannerInput Line(int lap, double fuelL)
    {
        var i = At(lap, 0, fuelL);
        i.CrossedLine = true;
        return i;
    }

    [Fact]
    public void The_line_moves_an_automatic_box_lap_to_the_latest_lap()
    {
        var (p, _) = AfterRefuelAtLap100(); // X 140
        var s = Run(p, Line(101, 97));
        Assert.Equal(101 + (int)Math.Floor(96.5 / 2.37 - 1), s.BoxLap); // 140: the same lap
        Assert.Equal(140, s.BoxLap);
        Assert.False(p.NewPlan);

        s = Run(p, Line(101, 99)); // burnt less than planned: one lap more
        Assert.Equal(141, s.BoxLap); // 101 + floor(98.5 / 2.37 − 1) = 101 + floor(40.56)
        Assert.True(p.NewPlan);
        Assert.False(s.BoxLapManual);

        s = Run(p, Line(102, 96.63)); // the same X again
        Assert.Equal(141, s.BoxLap);
        Assert.False(p.NewPlan);
    }

    [Fact]
    public void Mid_lap_never_moves_the_box_lap()
    {
        var (p, _) = AfterRefuelAtLap100(); // X 140
        var s = Run(p, At(101, 0.5, 99));
        Assert.Equal(140, s.BoxLap);
        Assert.False(p.NewPlan);
    }

    [Fact]
    public void A_manual_box_lap_stays_at_the_line()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(+1);
        Assert.Equal(141, Run(p, At(100, 0, 98, t: 5000)).BoxLap);
        var s = Run(p, Line(101, 93.5)); // the automatic value would be 101 + floor(93 / 2.37 − 1) = 139
        Assert.Equal(141, s.BoxLap);
        Assert.True(s.BoxLapManual);

        p.BackToAuto();
        s = Run(p, At(101, 0.1, 93.3));
        Assert.Equal(101 + (int)Math.Floor(92.8 / 2.37 - 0.9), s.BoxLap);
        Assert.Equal(139, s.BoxLap);
        Assert.False(s.BoxLapManual);
    }

    [Fact] // Review Focus 1: a refuelled stop ends the driver's X
    public void A_manual_box_lap_ends_with_a_refuelled_stop()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(-10);
        Assert.True(Run(p, At(100, 0.1, 97.8)).BoxLapManual); // 130, manual
        var outLap = At(130, 0.3, 90);
        outLap.RefuelledThisStop = true;
        Run(p, outLap);
        var line = At(131, 0, 88);
        line.CrossedLine = line.RefuelledThisStop = true;
        var s = Run(p, line);
        Assert.Equal(131 + (int)Math.Floor(87.5 / 2.37 - 1), s.BoxLap);
        Assert.False(s.BoxLapManual);
    }

    // ---- Feedback 2026-12-22 (D3): one stop less when its burn is feasible ----

    /// <summary>Daytona at (lap, pct) with C liters and Lr to the flag: res 0.5, U 45.5, MÉD = ref = 2.63, the line as the
    /// pit entry, the flag out of reach (NOT FEASIBLE), the shown state blue.</summary>
    static PlannerInput Daytona(int lap, double pct, double fuelL, double lapsToFlag, double lim) => new()
    {
        SessionTime = 1000 + (lap + pct) * 100,
        FuelL = fuelL, ReserveL = 0.5, LapDistPct = pct, PlanMeanL = 2.63, FeasibleMinL = lim, UsableTankL = 45.5,
        PitEntryPct = double.NaN, RefL = 2.63, Lap = lap, LapsToFlag = lapsToFlag,
        FlagRawState = SignalState.NotFeasible, ShownState = SignalState.Blue,
        Enabled = true,
    };

    static PlannerInput DaytonaLine(int lap, double fuelL, double lapsToFlag, double lim)
    {
        var i = Daytona(lap, 0, fuelL, lapsToFlag, lim);
        i.CrossedLine = true;
        return i;
    }

    /// <summary>One lap of NOT FEASIBLE from lap 3; stops mode entered at lap 4 on 36.04 L with 32 laps to the flag.</summary>
    static (StintPlanner Planner, StopsState State) DaytonaInStops(double lim)
    {
        var p = new StintPlanner();
        Assert.Equal(PlanMode.Race, Run(p, Daytona(3, 0, 38.67, 33, lim)).Mode);
        var s = Run(p, DaytonaLine(4, 36.04, 32, lim));
        Assert.Equal(PlanMode.Stops, s.Mode);
        return (p, s);
    }

    [Fact]
    public void Stops_for_is_the_outlook_count()
    {
        Assert.Equal(2, StintPlanner.StopsFor(35.54, 32, 2.63, 45.5)); // ceil((84.16 − 35.54) / 45.5) = ceil(1.07)
        Assert.Equal(0, StintPlanner.StopsFor(50, 10, 2.63, 45.5));
        Assert.Equal(1, StintPlanner.StopsFor(0, 45.5 / 2.63, 2.63, 45.5)); // a whole tank stays one stop
    }

    [Fact]
    public void One_stop_less_when_its_burn_is_feasible()
    {
        var (_, s) = DaytonaInStops(lim: 2.4722);
        Assert.Equal(1, s.GoalStops);
        Assert.True(s.GoalIsMinusOne);
        Assert.Equal((35.54 + 45.5) / 32, s.PlanFuelL, 9); // 2.5325
        Assert.Equal(4 + (int)Math.Floor(35.54 / ((35.54 + 45.5) / 32) - 1), s.BoxLap);
        Assert.Equal(17, s.BoxLap);
        Assert.Equal(2.63, s.PlanMeanL); // MÉD is still MÉD
    }

    [Fact] // the Daytona replay, lap 9: the tank covers 8.957 laps at c, the box on lap 17 needs 8.959
    public void One_stop_less_boxes_at_the_window_opening_when_feasible()
    {
        // c = (22.6 + 45.5) / 26.99 = 2.5232; 22.6 / c − 0.9587 = 7.998: the floor would box on lap 16, a lap of fuel
        // the full tank cannot keep, and the goal is gone. The window for P − 1 opens on lap 17 (the outlook's ceil),
        // whose target 22.6 / 8.9587 = 2.5227 is feasible.
        var p = new StintPlanner();
        var before = Daytona(8, 0, 25.7, 27.99, 2.4722);
        before.PitEntryPct = 0.9587;
        Run(p, before);
        var line = DaytonaLine(9, 23.1, 26.99, 2.4722);
        line.PitEntryPct = 0.9587;
        var s = Run(p, line);
        Assert.Equal(1, s.GoalStops);
        Assert.Equal(17, s.BoxLap);
        Assert.Equal(8.9587, s.BoxLapsRemaining, 9);

        // at the start of the stint the window lap (18: 35.54 / 15 = 2.37) is not feasible: the last lap c covers, 17
        Assert.Equal(17, DaytonaInStops(lim: 2.4722).State.BoxLap);
    }

    [Fact] // the Daytona replay, lap 13: ALVO_{P−1} is still within the limit, but no whole box lap keeps both stints in it
    public void A_goal_no_box_lap_can_reach_drops()
    {
        var p = new StintPlanner();
        PlannerInput At9(PlannerInput i) { i.PitEntryPct = 0.9587; return i; }
        Run(p, At9(Daytona(8, 0, 25.7, 27.99, 2.4722)));
        Assert.Equal(1, Run(p, At9(DaytonaLine(9, 23.1, 26.99, 2.4722))).GoalStops); // X 17

        // Lap 13 on 12.3 L, 23 to go: c = (11.8 + 45.5) / 23 = 2.49 ≥ 2.47, but the window lap 17 asks 11.8 / 4.96 = 2.38
        // and boxing on 16 leaves 19.04 laps for 45.5 L = 2.39: the goal is out of reach, held for a lap.
        // The line is seen a little after it, not always by the same amount (13.02, then 14.01): still one lap.
        var line13 = At9(DaytonaLine(13, 12.3, 23, 2.4722));
        line13.LapDistPct = 0.02;
        var s = Run(p, line13);
        Assert.Equal(1, s.GoalStops);
        // Lap 14 on 9.7 L, 22 to go: still out of reach (2.32 on lap 17, 2.39 after lap 16): the goal drops
        var line14 = At9(DaytonaLine(14, 9.7, 22, 2.4722));
        line14.LapDistPct = 0.01;
        s = Run(p, line14);
        Assert.Equal(2, s.GoalStops);
        Assert.Equal(14 + (int)Math.Floor(9.2 / 2.63 - 0.9587), s.BoxLap); // 16, on MÉD
        Assert.True(s.Pills.HasFlag(StopsPills.BoxDown));
    }

    [Fact] // final review 3: the window lap only when it asks less of the worse stint than the floor lap
    public void One_stop_less_keeps_the_floor_lap_when_both_stints_stay_feasible()
    {
        // lim 2.30: the box on lap 18 is feasible (35.54 / 15 = 2.369) but leaves stint 2 at 45.5 / 17 = 2.676, no
        // saving, and asks 10% of stint 1; lap 17 asks 2.539 and 45.5 / 18 = 2.528, about 4% of each.
        var (_, s) = DaytonaInStops(lim: 2.30);
        Assert.Equal(1, s.GoalStops);
        Assert.Equal(17, s.BoxLap);
    }

    [Fact]
    public void Full_stops_when_one_less_is_not_feasible()
    {
        var (_, s) = DaytonaInStops(lim: 2.73);
        Assert.Equal(2, s.GoalStops);
        Assert.False(s.GoalIsMinusOne);
        Assert.Equal(2.63, s.PlanFuelL, 9);
        Assert.Equal(16, s.BoxLap); // 4 + floor(35.54 / 2.63 − 1)
    }

    [Fact]
    public void No_goal_without_laps_to_the_flag()
    {
        var p = InStops(); // the §12 fixture: LapsToFlag unknown
        var s = Run(p, At(90, 0.5, 18.8));
        Assert.Equal(-1, s.GoalStops);
        Assert.Equal(2.37, s.PlanFuelL, 9);
        Assert.Equal(97, s.BoxLap);
    }

    [Fact]
    public void Race_mode_has_no_goal()
    {
        var p = new StintPlanner();
        var s = Run(p, Daytona(3, 0, 38.67, 33, 2.4722));
        Assert.Equal(-1, s.GoalStops);
        Assert.True(double.IsNaN(s.PlanFuelL));
    }

    [Fact] // Review Focus 5
    public void Dropping_the_goal_moves_the_box_back_with_box_down()
    {
        var (p, _) = DaytonaInStops(lim: 2.4722); // goal 1, X 17
        // Lap 5: a heavy lap; one stop less now needs (29.5 + 45.5) / 31 = 2.42 < 2.47. Held for a lap (hysteresis).
        var s = Run(p, DaytonaLine(5, 30, 31, 2.4722));
        Assert.Equal(1, s.GoalStops);
        Assert.False(s.Pills.HasFlag(StopsPills.BoxDown));
        Assert.Equal(1, Run(p, Daytona(5, 0.5, 28.7, 30.5, 2.4722)).GoalStops);

        // Lap 6, one full lap later and still out of reach ((27.5 + 45.5) / 30 = 2.43): the goal drops.
        s = Run(p, DaytonaLine(6, 28, 30, 2.4722));
        Assert.Equal(2, s.GoalStops);
        Assert.Equal(2.63, s.PlanFuelL, 9);
        Assert.Equal(6 + (int)Math.Floor(27.5 / 2.63 - 1), s.BoxLap); // 15, back to MÉD
        Assert.True(s.BoxLap >= 6);
        Assert.True(s.Pills.HasFlag(StopsPills.BoxDown));
        Assert.True(p.NewPlan);
    }

    [Fact]
    public void A_goal_back_in_reach_cancels_the_drop()
    {
        var (p, _) = DaytonaInStops(lim: 2.4722);
        Assert.Equal(1, Run(p, DaytonaLine(5, 30, 31, 2.4722)).GoalStops); // out of reach: pending
        // (31 + 45.5) / 30 = 2.55, and boxing on lap 17 leaves 18 laps for 45.5 L (2.53): back in reach
        Assert.Equal(1, Run(p, DaytonaLine(6, 31.5, 30, 2.4722)).GoalStops);
        var s = Run(p, DaytonaLine(7, 29, 29, 2.4722)); // (28.5 + 45.5) / 29 = 2.55, lap 17 again: still in reach
        Assert.Equal(1, s.GoalStops);
        Assert.False(s.Pills.HasFlag(StopsPills.BoxDown));
    }

    [Fact]
    public void A_manual_box_lap_ignores_the_goal()
    {
        var (p, _) = DaytonaInStops(lim: 2.73); // goal 2, X 16
        p.Adjust(-1);
        Assert.Equal(15, Run(p, Daytona(4, 0.1, 35.78, 31.9, 2.73)).BoxLap);
        var s = Run(p, DaytonaLine(5, 33.49, 31, 2.4722)); // the race limit loosens: (32.99 + 45.5) / 31 = 2.53
        Assert.Equal(1, s.GoalStops);
        Assert.Equal(15, s.BoxLap);
        Assert.True(s.BoxLapManual);
    }

    [Fact] // the race start chooses X again (as a refuelled pit exit does)
    public void Race_start_recomputes_the_box_lap()
    {
        var (p, _) = AfterRefuelAtLap100();
        p.Adjust(+1);
        Assert.Equal(141, Run(p, At(100, 0, 98)).BoxLap);
        var start = At(100, 0.2, 98);
        start.RaceStart = true;
        Assert.Equal(140, Run(p, start).BoxLap);
    }

    [Fact] // fix round 1: a ±1 on the out-lap is the driver's X; neither the provisional value nor the line overrides it
    public void Plus_one_on_the_out_lap_sticks_through_the_line()
    {
        var p = InStops();
        var outLap = At(97, 0.2, 90);
        outLap.RefuelledThisStop = true;
        Run(p, outLap);

        p.Adjust(+1);
        outLap = At(97, 0.3, 89.76);
        outLap.RefuelledThisStop = true;
        var s = Run(p, outLap);
        Assert.Equal(97 + 36 + 1, s.BoxLap); // the provisional 97 + floor(89.26 / 2.37 − 0.7), plus one
        Assert.True(s.BoxLapManual);
        Assert.True(p.NewPlan);

        outLap = At(97, 0.5, 89.3);
        outLap.RefuelledThisStop = true;
        s = Run(p, outLap);
        Assert.Equal(134, s.BoxLap);
        Assert.False(p.NewPlan);

        var line = At(98, 0, 88);
        line.CrossedLine = line.RefuelledThisStop = true;
        s = Run(p, line);
        Assert.Equal(134, s.BoxLap);
        Assert.True(s.BoxLapManual);
        Assert.Equal(134, Run(p, At(98, 0.5, 86.8)).BoxLap);

        p.BackToAuto(); // only "auto" returns it to the automatic value
        s = Run(p, At(98, 0.6, 86.6));
        Assert.Equal(98 + (int)Math.Floor(86.1 / 2.37 - 0.4), s.BoxLap);
        Assert.False(s.BoxLapManual);
    }

    [Fact] // fix round 1: a +1 on the out-lap still respects MÁX
    public void Plus_one_on_the_out_lap_is_refused_past_the_limit()
    {
        var p = InStops();
        var outLap = At(97, 0.3, 89.76);
        outLap.RefuelledThisStop = true;
        Assert.Equal(133, Run(p, outLap).BoxLap);
        p.Adjust(+5); // 134 (2.368), 135 (2.305), 136 (2.245); 137: 89.26 / 40.7 = 2.19 < 2.23
        outLap = At(97, 0.3, 89.76, t: 7000);
        outLap.RefuelledThisStop = true;
        var s = Run(p, outLap);
        Assert.Equal(136, s.BoxLap);
        Assert.True(s.Pills.HasFlag(StopsPills.Max));
    }

    [Fact] // fix round 1: the provisional out-lap value is not a new plan (the shown hysteresis keeps its anti-flicker)
    public void Only_a_real_change_of_plan_is_a_new_plan()
    {
        var p = new StintPlanner();
        Run(p, At(89, 0, 22.4));
        Assert.False(p.NewPlan);
        Run(p, At(90, 0, 20)); // entering stops mode
        Assert.True(p.NewPlan);
        Run(p, At(90, 0.5, 18.8));
        Assert.False(p.NewPlan);

        var outLap = At(97, 0.2, 90);
        outLap.RefuelledThisStop = true;
        Run(p, outLap); // provisional
        Assert.False(p.NewPlan);
        var line = At(98, 0, 88);
        line.CrossedLine = line.RefuelledThisStop = true;
        Run(p, line); // the line fixes X
        Assert.True(p.NewPlan);
        p.Adjust(-1);
        Run(p, At(98, 0.1, 87.8));
        Assert.True(p.NewPlan);
        p.BackToAuto();
        Run(p, At(98, 0.2, 87.5));
        Assert.True(p.NewPlan);
        var drop = At(120, 0, 30);
        drop.ShownState = SignalState.NotFeasible;
        Run(p, drop);
        Assert.True(p.NewPlan);
    }

    [Fact] // fix round 1 (the user's decision): in the last stint "box em" never exceeds "faltam"; X stays
    public void Last_stint_box_lap_is_capped_at_the_flag()
    {
        var (p, _) = AfterRefuelAtLap100(); // X 140, Lr_stint 41
        var i = At(100, 0, 98);
        i.LapsToFlag = 30;
        var s = Run(p, i);
        Assert.Equal(140, s.BoxLap);
        Assert.Equal(30, s.BoxLapsRemaining, 9);
        Assert.True(double.IsNaN(s.PlusOneSaveL)); // no "+1 v" past the flag

        p.Adjust(+1); // the flag comes first: refused, MÁX
        i.SessionTime = 9000;
        s = Run(p, i);
        Assert.Equal(140, s.BoxLap);
        Assert.True(s.Pills.HasFlag(StopsPills.Max));

        // a box lap before the flag is not touched by the cap, and +1 works up to it
        p.Adjust(-15);
        s = Run(p, i);
        Assert.Equal(125, s.BoxLap);
        Assert.Equal(26, s.BoxLapsRemaining, 9);
        Assert.Equal(0, s.PlusOneSaveL); // 97.5 / 27 = 3.61: the pace already stretches it
        p.Adjust(+4); // 126 … 129: Lr_stint 30 = the flag; 130 would pass it
        s = Run(p, i);
        Assert.Equal(129, s.BoxLap);
        Assert.Equal(30, s.BoxLapsRemaining, 9);
        p.Adjust(+1);
        i.SessionTime = 9100;
        s = Run(p, i);
        Assert.Equal(129, s.BoxLap);
        Assert.True(s.Pills.HasFlag(StopsPills.Max));

        // the V31-7 drop judges the capped Lr_stint: 29.5 L to X (15 laps) is 1.97 < 2.23, but to the flag (13) it is 2.27
        var (q, _) = AfterRefuelAtLap100();
        var late = At(126, 0, 30);
        late.LapsToFlag = 13;
        late.ShownState = SignalState.NotFeasible;
        s = Run(q, late);
        Assert.Equal(140, s.BoxLap);
        Assert.Equal(13, s.BoxLapsRemaining, 9);
        Assert.False(s.Pills.HasFlag(StopsPills.BoxDown));
    }

    // ---- the pills that depend on the race outlook (§5)

    static StopsState WithOutlook(PlanMode mode, double boxLapsRemaining, int stops, int opensIn)
    {
        var s = StopsState.None;
        s.Mode = mode;
        s.BoxLapsRemaining = boxLapsRemaining;
        s.Outlook = RaceOutlook.None;
        s.Outlook.Available = true;
        s.Outlook.Stops = stops;
        s.Outlook.WindowOpensIn = opensIn;
        s.Outlook.WindowClosesIn = 40;
        s.Outlook.WindowOpen = opensIn <= 0;
        return s;
    }

    [Fact]
    public void Outlook_pills_window_caution_and_extra_stop()
    {
        Assert.Equal(StopsPills.Window, StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 20, 2, 0), caution: false));
        Assert.Equal(StopsPills.Window | StopsPills.PitCaution,
            StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 20, 2, -3), caution: true));
        Assert.Equal(StopsPills.None, StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 20, 2, 7), caution: true));
        // X before the opening: stopping there adds a stop
        Assert.Equal(StopsPills.ExtraStop, StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 6.5, 2, 7), caution: false));
        Assert.Equal(StopsPills.None, StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 7, 2, 7), caution: false));
        // race mode or no stop: none of them
        Assert.Equal(StopsPills.None, StintPlanner.OutlookPills(WithOutlook(PlanMode.Race, 6.5, 2, -1), caution: true));
        Assert.Equal(StopsPills.None, StintPlanner.OutlookPills(WithOutlook(PlanMode.Stops, 6.5, 0, -1), caution: true));
        var blank = WithOutlook(PlanMode.Stops, 6.5, 2, -1);
        blank.Outlook.Available = false;
        Assert.Equal(StopsPills.None, StintPlanner.OutlookPills(blank, caution: true));
    }
}
