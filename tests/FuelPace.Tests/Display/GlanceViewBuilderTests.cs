using FuelPace.Core.Baselines;
using FuelPace.Core.Display;
using FuelPace.Core.Strategy;
using FuelPace.Tests.Baselines;

namespace FuelPace.Tests.Display;

public class GlanceViewBuilderTests
{
    static readonly GlanceConfig Cfg = GlanceConfig.Default; // res 0.5, S 0.20
    static readonly double N = double.NaN;

    static readonly Baseline FixtureBaseline =
        BaselineCalculator.Compute(BaselineCalculatorTests.Fixture6, 100, [], new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero))!;

    /// <summary>A hand-made engine output with everything unavailable except what the case sets.</summary>
    static OverlayState St(SignalState state, double fuel = double.NaN, double lr = double.NaN, double proj = double.NaN, double last = double.NaN, double mean = double.NaN,
        double target = double.NaN, double lim = double.NaN, double pace = double.NaN, double b = double.NaN) => new()
    {
        State = state, FuelL = fuel, LapsRemaining = lr, LapProjectionL = proj, LastLapL = last, MeanL = mean, TargetL = target,
        FeasibleMinL = lim, PaceS = pace, FuelVsTimeB = b, AutonomyLaps = N, AutonomyMin = N,
        LastLapTimeS = N, MeanLapTimeS = N, BaselineLapTimeS = N,
    };

    static GlanceView Build(in OverlayState s, GlanceConfig? cfg = null) => GlanceViewBuilder.Build(in s, cfg ?? Cfg);

    // ---- final review: no garbage target at the pit entry (Lr_stint -> 0) ----

    [Fact]
    public void Target_explosion_near_pit_entry_is_dash_in_blue()
    {
        // usable 49.5 / Lr 0.35 = 141: not a target
        var v = Build(St(SignalState.Blue, fuel: 50, lr: 0.35, proj: 2.38, last: 2.38, mean: 2.37, target: 49.5 / 0.35, lim: 2.23));
        Assert.True(float.IsNaN(v.Target));
    }

    [Fact]
    public void Target_below_reserve_is_dash_in_pit()
    {
        var v = Build(St(SignalState.NotFeasible, fuel: 0.4, lr: 5, proj: 2.38, last: 2.38, mean: 2.37, target: (0.4 - 0.5) / 5 * -100, lim: 2.23));
        Assert.Equal(DecisionKind.Pit, v.Decision);
        Assert.True(float.IsNaN(v.Target));
        Assert.Equal(2.23f, v.FeasibleMin);
        var neg = Build(St(SignalState.NotFeasible, fuel: 0.1, lr: 0.01, proj: 2.38, last: 2.38, mean: 2.37, target: -40 / 0.01, lim: 2.23));
        Assert.True(float.IsNaN(neg.Target));
    }

    [Fact]
    public void Target_ulp_garbage_is_dash()
    {
        var v = Build(St(SignalState.NotFeasible, fuel: 0.5, lr: 1e-7, proj: 2.38, last: 2.38, mean: 2.37, target: -2.0971520e7, lim: 2.23));
        Assert.True(float.IsNaN(v.Target));
    }

    // ---- V3-1, by hand (state coherent with each row) ----

    [Fact]
    public void V3_1_blue_L19_slack_saturated_left()
    {
        var v = Build(St(SignalState.Blue, fuel: 50, lr: 19, proj: 2.38, last: 2.38, mean: 2.37, target: 49.5 / 19, lim: 2.23));
        Assert.Equal(GlanceMode.Full, v.Mode);
        Assert.Equal(DecisionKind.Ok, v.Decision);
        Assert.Equal(4.3f, v.DecisionValue);
        Assert.Equal(0, v.ComplementPct);
        Assert.True(v.ShowBar);
        Assert.Equal(20, v.BarSteps);
        Assert.Equal(-20, v.BarMarkerQ);
        Assert.Equal(-20, v.BarGhostQ); // ÚLT 2.38 − 2.61 = −23 → saturated at −Q
        Assert.Equal(TargetLabel.Ate, v.TargetLabel);
        Assert.Equal(2.61f, v.Target);
    }

    [Fact]
    public void V3_1_red_L22_save_013_5pct_marker_plus13()
    {
        var v = Build(St(SignalState.Red, fuel: 50, lr: 22, proj: 2.38, last: 2.38, mean: 2.37, target: 49.5 / 22, lim: 2.23));
        Assert.Equal(DecisionKind.Economize, v.Decision);
        Assert.Equal(0.13f, v.DecisionValue);
        Assert.Equal(-5, v.ComplementPct);
        Assert.True(float.IsNaN(v.ComplementSec));
        Assert.Equal(13, v.BarMarkerQ);
        Assert.Equal(TargetLabel.Alvo, v.TargetLabel);
        Assert.Equal(2.25f, v.Target);
    }

    [Fact]
    public void V3_1_not_feasible_L23_no_bar_pit_faltam_1_8()
    {
        var v = Build(St(SignalState.NotFeasible, fuel: 50, lr: 23, proj: 2.38, last: 2.38, mean: 2.37, target: 49.5 / 23, lim: 2.2325));
        Assert.Equal(DecisionKind.Pit, v.Decision);
        Assert.Equal(1.8f, v.DecisionValue);
        Assert.False(v.ShowBar);
        Assert.Equal(GlanceView.BarAbsent, v.BarMarkerQ);
        Assert.Equal(GlanceView.BarAbsent, v.BarGhostQ);
        Assert.Equal(TargetLabel.PitMin, v.TargetLabel);
        Assert.Equal(2.15f, v.Target);
        Assert.Equal(2.23f, v.FeasibleMin);
    }

    // ---- V3-1 / V3-2 through the real engine ----

    static StrategyInput Input(double fuel, double lRest, double lastL, double t) => new()
    {
        SessionTime = t, FuelL = fuel, LapDistPct = 0, LapProjectionL = N, LastLapL = lastL, StintMeanL = N, StintMeanLapS = N,
        LastLapTimeS = N, SessionTimeRemain = N, LeaderPaceS = N, LeaderLapDistPct = N, EstLapTimeS = N,
        IsRaceSession = true, SessionLapsRemainEx = (int)lRest - 1, Race = RaceKind.Laps,
    };

    static OverlayState Engine(in StrategyInput i, ref SignalHysteresis h) =>
        FuelStrategyEngine.Compute(in i, FixtureBaseline, new StrategyConfig(), ref h);

    [Fact]
    public void V3_1_through_the_engine()
    {
        var h = new SignalHysteresis();
        var i = Input(50, 19, 2.38, 100);
        var blue = Engine(in i, ref h);
        Assert.Equal(2.23, Math.Round(blue.FeasibleMinL, 2));
        var vb = Build(blue);
        Assert.Equal((SignalState.Blue, DecisionKind.Ok, 4.3f, 2.61f), (blue.State, vb.Decision, vb.DecisionValue, vb.Target));
        Assert.Equal(-20, vb.BarGhostQ);

        h = new SignalHysteresis();
        i = Input(50, 22, 2.38, 100);
        var red = Engine(in i, ref h);
        var vr = Build(red);
        Assert.Equal((SignalState.Red, DecisionKind.Economize, 0.13f, -5), (red.State, vr.Decision, vr.DecisionValue, (int)vr.ComplementPct));
        Assert.Equal(13, vr.BarGhostQ);
        Assert.Equal(2.25f, vr.Target);

        h = new SignalHysteresis();
        i = Input(50, 23, 2.38, 100);
        var pit = Engine(in i, ref h);
        var vp = Build(pit);
        Assert.Equal((SignalState.NotFeasible, DecisionKind.Pit, 1.8f), (pit.State, vp.Decision, vp.DecisionValue));
        Assert.False(vp.ShowBar);
        Assert.Equal((2.15f, 2.23f), (vp.Target, vp.FeasibleMin));
    }

    [Fact]
    public void V3_2_equality_and_zero_slack_through_the_engine()
    {
        var h = new SignalHysteresis();
        var i = Input(48.1, 20, 2.384, 100);
        var s = Engine(in i, ref h);
        var v = Build(s);
        Assert.Equal(SignalState.Blue, s.State);
        Assert.Equal(DecisionKind.Ok, v.Decision);
        Assert.Equal(0.0f, v.DecisionValue); // max(0, …) keeps it from showing −0.1
        Assert.Equal(2.38f, v.Target);
        Assert.Equal(TargetLabel.Ate, v.TargetLabel);
        Assert.Equal(0, v.BarGhostQ);
    }

    [Fact]
    public void V3_2_hand_made_zero_slack()
    {
        var v = Build(St(SignalState.Blue, fuel: 48.1, lr: 20, last: 2.384, mean: 2.37, target: 47.6 / 20));
        Assert.Equal(0.0f, v.DecisionValue);
        Assert.Equal(2.38f, v.Target);
        Assert.Equal(0, v.BarGhostQ);
    }

    // ---- V3-3 ----

    [Fact]
    public void V3_3_red_mock()
    {
        var v = Build(St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23));
        Assert.Equal(GlanceMode.Full, v.Mode);
        Assert.Equal(DecisionKind.Economize, v.Decision);
        Assert.Equal(0.08f, v.DecisionValue);
        Assert.Equal(-3, v.ComplementPct);
        Assert.Equal(31, v.LapsPossible);
        Assert.Equal(32, v.LapsRemaining);
        Assert.Equal(74.0f, v.Fuel);
        Assert.Equal(2.30f, v.Target);
        Assert.Equal(8, v.BarMarkerQ);
        Assert.Equal(9, v.BarGhostQ);
        Assert.Equal((2.38f, 2.39f, 2.37f), (v.LapProj, v.LapLast, v.LapAvg));
    }

    [Fact]
    public void V3_3_blue_mock()
    {
        var v = Build(St(SignalState.Blue, fuel: 74, lr: 30, proj: 2.36, last: 2.37, mean: 2.37, target: 73.5 / 30, lim: 2.23));
        Assert.Equal(DecisionKind.Ok, v.Decision);
        Assert.Equal(2.7f, v.DecisionValue);
        Assert.Equal(2.45f, v.Target);
        Assert.Equal(-9, v.BarMarkerQ);
        Assert.Equal(-8, v.BarGhostQ);
        Assert.Equal(30, v.LapsRemaining);
    }

    [Fact]
    public void V3_3_pit_mock()
    {
        var v = Build(St(SignalState.NotFeasible, fuel: 74, lr: 34, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 34, lim: 2.23));
        Assert.Equal(DecisionKind.Pit, v.Decision);
        Assert.Equal(2.3f, v.DecisionValue);
        Assert.Equal(2.16f, v.Target);
        Assert.Equal(2.23f, v.FeasibleMin);
        Assert.False(v.ShowBar);
        Assert.Equal(34, v.LapsRemaining);
    }

    [Fact]
    public void V3_3_no_baseline_is_compact()
    {
        var v = Build(St(SignalState.NoBaseline, fuel: 74, lr: 30, proj: 2.91, last: 2.91, mean: 2.92, pace: 108));
        Assert.Equal(GlanceMode.Compact, v.Mode);
        Assert.Equal(25.1f, v.LapsPossible); // floor to 0.1 of 73.5 / 2.92 = 25.17
        Assert.Equal(45, v.MinutesPossible); // 25 × 108 s = 45 min
        Assert.Equal(DecisionKind.None, v.Decision);
        Assert.True(float.IsNaN(v.DecisionValue));
        Assert.False(v.ShowBar);
        Assert.Equal(TargetLabel.None, v.TargetLabel);
        Assert.True(float.IsNaN(v.Target));
    }

    [Fact]
    public void No_target_is_compact_and_inactive_is_inactive()
    {
        Assert.Equal(GlanceMode.Compact, Build(St(SignalState.NoTarget, fuel: 74, mean: 2.92)).Mode);
        var v = Build(St(SignalState.Inactive, fuel: 74));
        Assert.Equal(GlanceMode.Inactive, v.Mode);
        Assert.Equal(DecisionKind.None, v.Decision);
        Assert.True(float.IsNaN(v.LapsPossible));
        Assert.Equal(-1, v.MinutesPossible);
        Assert.True(float.IsNaN(v.LapsRemaining));
    }

    [Fact]
    public void Inactive_through_the_engine_keeps_laps_and_minutes_possible()
    {
        // PRD v3 §6.5: pit lane / box / garage keep COMB and the autonomy. Stint mean 2.37 L at 80.14 s:
        // floor(73.5 / 2.37) = 31 laps, round(31 × 80.14 / 60) = 41 min.
        var h = new SignalHysteresis();
        var i = Input(74, 20, 2.38, 100);
        i.Inactive = true;
        i.StintMeanL = 2.37;
        i.StintMeanLapS = 80.14;
        var v = Build(Engine(in i, ref h));
        Assert.Equal(GlanceMode.Inactive, v.Mode);
        Assert.Equal((74.0f, (short)31, (short)41), (v.Fuel, v.LapsPossible, v.MinutesPossible));

        // no stint laps yet: the baseline's mean and pace
        i.StintMeanL = N;
        i.StintMeanLapS = N;
        h = new SignalHysteresis();
        v = Build(Engine(in i, ref h));
        short laps = (short)Math.Floor(73.5 / FixtureBaseline.FuelMeanL);
        Assert.Equal(Math.Floor(73.5 / FixtureBaseline.FuelMeanL * 10) / 10, v.LapsPossible, 0.0001);
        Assert.Equal((short)Math.Round(laps * FixtureBaseline.LapMeanS / 60, MidpointRounding.AwayFromZero), v.MinutesPossible);
    }

    [Fact]
    public void Minutes_possible_only_outside_full()
    {
        var s = St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23, pace: 108);
        Assert.Equal(-1, Build(s).MinutesPossible);
    }

    // ---- V3-4 ----

    [Fact]
    public void V3_4_no_projection_marker_absent_ghost_present()
    {
        var v = Build(St(SignalState.Red, fuel: 74, lr: 32, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23));
        Assert.Equal(GlanceView.BarAbsent, v.BarMarkerQ);
        Assert.Equal(9, v.BarGhostQ);
    }

    [Fact]
    public void V3_4_no_last_lap_ghost_absent()
    {
        var v = Build(St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, mean: 2.37, target: 73.5 / 32, lim: 2.23));
        Assert.Equal(8, v.BarMarkerQ);
        Assert.Equal(GlanceView.BarAbsent, v.BarGhostQ);
    }

    [Fact]
    public void V3_4_marker_exactly_on_target_is_step_zero()
    {
        var v = Build(St(SignalState.Blue, fuel: 74, lr: 30, proj: 2.45, last: 2.37, mean: 2.37, target: 73.5 / 30, lim: 2.23));
        Assert.Equal(0, v.BarMarkerQ); // the layout colours q <= 0 blue
    }

    [Fact]
    public void V3_4_half_cent_rounds_up_to_plus_one()
    {
        // VOLTA 2.385 rounds (away from zero) to 2.39; A = 2.38 → +1 (the layout colours q > 0 red, by position).
        var v = Build(St(SignalState.Blue, fuel: 74, lr: 30, proj: 2.385, last: 2.38, mean: 2.37, target: 2.38, lim: 2.23));
        Assert.Equal(1, v.BarMarkerQ);
        Assert.Equal(0, v.BarGhostQ);
    }

    [Fact]
    public void Bar_scale_clamp_and_switch()
    {
        var s = St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23);
        Assert.Equal(5, Build(s, Cfg with { BarScaleL = 0.01 }).BarSteps);
        Assert.Equal(50, Build(s, Cfg with { BarScaleL = 0.9 }).BarSteps);
        var tight = Build(s, Cfg with { BarScaleL = 0.05 });
        Assert.Equal(5, tight.BarSteps);
        Assert.Equal(5, tight.BarMarkerQ); // +8 saturates at +Q
        var off = Build(s, Cfg with { ShowBar = false });
        Assert.False(off.ShowBar);
        Assert.Equal(GlanceView.BarAbsent, off.BarMarkerQ);
        Assert.Equal(GlanceView.BarAbsent, off.BarGhostQ);
    }

    // ---- V3-5: hysteresis x marker ----

    [Fact]
    public void V3_5_marker_sign_flips_same_tick_decision_after_1_5s()
    {
        var h = new SignalHysteresis();
        var i = Input(74, 32, 2.39, 100);
        i.LapProjectionL = 2.39;
        var first = Engine(in i, ref h);
        Assert.Equal(SignalState.Red, first.State);
        Assert.True(Build(first).BarMarkerQ > 0);

        // Lr 30 and a lower projection: raw is blue, the held state is still red.
        i = Input(74, 30, 2.37, 101);
        i.LapProjectionL = 2.36;
        var held = Engine(in i, ref h);
        var vHeld = Build(held);
        Assert.Equal(SignalState.Red, held.State);
        Assert.Equal(DecisionKind.Economize, vHeld.Decision);
        Assert.True(vHeld.BarMarkerQ < 0); // the marker already follows the position (blue side)
        Assert.Equal(0.0f, vHeld.DecisionValue);   // no "ECONOMIZE 0.00 −1%" during the hold
        Assert.Equal(0, vHeld.ComplementPct);

        i.SessionTime = 102.6;
        var done = Engine(in i, ref h);
        Assert.Equal(SignalState.Blue, done.State);
        Assert.Equal(DecisionKind.Ok, Build(done).Decision);
    }

    // ---- V3-6 ----

    [Fact]
    public void V3_6_caution_estimate()
    {
        var s = St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23);
        s.TargetIsEstimate = true;
        var v = Build(s);
        Assert.True(v.IsEstimate);
        Assert.True(v.Pills.HasFlag(StatusPills.Caution));
        Assert.False(Build(St(SignalState.Red, fuel: 74, lr: 32, target: 2.3)).Pills.HasFlag(StatusPills.Caution));
    }

    [Fact]
    public void V3_6_through_the_engine_frozen_leader_pace()
    {
        var i = Input(18, 7, 2.38, 100);
        i.Race = RaceKind.Time; i.SessionTimeRemain = 600; i.LeaderLapDistPct = 0.30; i.LeaderPaceS = 100;
        i.LapDistPct = 0.80; i.StintMeanLapS = 102; i.SessionLapsRemainEx = 32767; i.Caution = true;
        var h = new SignalHysteresis();
        var s = Engine(in i, ref h);
        Assert.True(s.TargetIsEstimate);
        var v = Build(s);
        Assert.True(v.IsEstimate);
        Assert.True(v.Pills.HasFlag(StatusPills.Caution));
    }

    // ---- other rules ----

    [Fact]
    public void Complement_in_seconds_uses_fuel_vs_time_slope()
    {
        // −B × saving: B −11.4 s/L × 0.08 L → +0.9 s ("Save" insight of the engine).
        var s = St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23, b: -11.4);
        var sec = Cfg with { ComplementSeconds = true };
        Assert.Equal(0.9f, Build(s, sec).ComplementSec);
        Assert.True(float.IsNaN(Build(s).ComplementSec)); // option off
        s.FuelVsTimeB = N;
        Assert.True(float.IsNaN(Build(s, sec).ComplementSec)); // no fit → falls back to %
    }

    [Fact]
    public void Complement_in_seconds_that_rounds_to_zero_falls_back_to_pct()
    {
        // ref 2.38, A 2.37 → 0.01 L × 2 s/L = 0.02 s → "+0.0 s" says nothing: the % complement (−1%) shows instead
        var s = St(SignalState.Red, fuel: 74, lr: 30, proj: 2.38, last: 2.38, mean: 2.37, target: 2.37, lim: 2.23, b: -2);
        var v = Build(s, Cfg with { ComplementSeconds = true });
        Assert.True(float.IsNaN(v.ComplementSec));
        Assert.Equal(-1, v.ComplementPct);
        s.FuelVsTimeB = -5; // 0.05 s rounds half away from zero to 0.1 s: seconds again
        Assert.Equal(0.1f, Build(s, Cfg with { ComplementSeconds = true }).ComplementSec);
    }

    [Fact]
    public void Complement_pct_is_at_least_one()
    {
        // ref 2.38, A 2.37 → 0.01 → 0.42% → minimum 1
        var v = Build(St(SignalState.Red, fuel: 74, lr: 30, proj: 2.38, last: 2.38, mean: 2.37, target: 2.37, lim: 2.23));
        Assert.Equal(-1, v.ComplementPct);
    }

    [Fact]
    public void No_reference_shows_dash_and_no_complement()
    {
        var v = Build(St(SignalState.Red, fuel: 74, lr: 32, mean: 2.37, target: 73.5 / 32, lim: 2.23, b: -11.4), Cfg with { ComplementSeconds = true });
        Assert.Equal(DecisionKind.Economize, v.Decision);
        Assert.True(float.IsNaN(v.DecisionValue));
        Assert.Equal(0, v.ComplementPct);
        Assert.True(float.IsNaN(v.ComplementSec));
    }

    [Fact]
    public void Laps_clamps_and_noise()
    {
        Assert.True(float.IsNaN(Build(St(SignalState.NoBaseline, fuel: 74, mean: 0)).LapsPossible)); // infinity
        Assert.Equal(0, Build(St(SignalState.NoBaseline, fuel: 0.2, mean: 2.4)).LapsPossible);      // below the reserve: 0, not "—"
        Assert.Equal(0, Build(St(SignalState.NotFeasible, fuel: 0.3, lr: 2, last: 2.38, mean: 2.37, target: N, lim: 2.23)).LapsPossible);
        Assert.True(float.IsNaN(Build(St(SignalState.NoBaseline, fuel: 0.2)).LapsPossible));         // unknown mean stays "—"
        Assert.True(float.IsNaN(Build(St(SignalState.NoBaseline, mean: 2.4)).LapsPossible));         // unknown fuel too
        Assert.Equal(999.9f, Build(St(SignalState.NoBaseline, fuel: 74, mean: 0.01)).LapsPossible);
        Assert.Equal(20.0f, Build(St(SignalState.NoBaseline, fuel: 74, lr: 20.0000000001, mean: 2.4)).LapsRemaining); // fp noise
        Assert.Equal(20.1f, Build(St(SignalState.NoBaseline, fuel: 74, lr: 20.01, mean: 2.4)).LapsRemaining);
        Assert.Equal(999.9f, Build(St(SignalState.NoBaseline, fuel: 74, lr: 5000, mean: 2.4)).LapsRemaining);
    }

    [Fact]
    public void Support_row_pills_and_pace_line_pass_through()
    {
        var s = St(SignalState.Blue, fuel: 74, lr: 30, proj: 2.36, last: 2.37, mean: 2.374, target: 2.45, lim: 2.23);
        s.LastLapInvalid = true; s.MeanFromBaseline = true; s.IsStintMode = true; s.Recording = true; s.BopMismatch = true;
        s.RecValid = 4; s.RecTotal = 9; s.LastLapTimeS = 108.456; s.MeanLapTimeS = N; s.BaselineLapTimeS = 107.1;
        var v = Build(s, Cfg with { ShowAvg = false });
        Assert.True(v.LapLastInvalid);
        Assert.True(v.LapAvgFromBaseline);
        Assert.True(v.IsStint);
        Assert.False(v.ShowAvg);
        Assert.Equal(StatusPills.Rec | StatusPills.BopMismatch, v.Pills);
        Assert.Equal((4, 9), (v.RecValid, v.RecTotal));
        Assert.Equal(2.37f, v.LapAvg);
        Assert.Equal(108.46f, v.LastLapTimeS);
        Assert.True(float.IsNaN(v.MeanLapTimeS));
        Assert.Equal(107.1f, v.BaselineLapTimeS);
    }

    [Fact]
    public void Sub_display_noise_does_not_dirty_the_view()
    {
        var a = St(SignalState.Red, fuel: 74.001, lr: 32, proj: 2.3801, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23);
        var b = St(SignalState.Red, fuel: 74.002, lr: 32, proj: 2.3802, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23);
        Assert.Equal(Build(a), Build(b));
    }

    // ---- PRD v3.1 §3: laps with one decimal ----

    [Fact]
    public void V31_1_decimals()
    {
        // C = 74.0, MÉD 2.37 → 73.5 / 2.37 = 31.01 → down to 31.0; Lr 31.02 → up to 31.1
        var v = Build(St(SignalState.Blue, fuel: 74, lr: 31.02, proj: 2.36, last: 2.37, mean: 2.37, target: 73.5 / 31.02, lim: 2.23));
        Assert.Equal(31.0f, v.LapsPossible);
        Assert.Equal(31.1f, v.LapsRemaining);
        // the updated V3-3: Lr = 32 → "faltam 32.0"
        var w = Build(St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23));
        Assert.Equal(32.0f, w.LapsRemaining);
        Assert.Equal(31.0f, w.LapsPossible);
    }

    [Fact]
    public void Floor_and_ceil_are_exact_at_the_boundary()
    {
        // (73.97 − 0.5) / 2.37 is exactly 31 on paper but 30.999999999999996 in a double: still 31.0, never 30.9
        var s = St(SignalState.Blue, fuel: 0.5 + 31 * 2.37, lr: 31.0000000001, proj: 2.37, last: 2.37, mean: 2.37, target: 2.4, lim: 2.23);
        var v = Build(s);
        Assert.Equal(31.0f, v.LapsPossible);
        Assert.Equal(31.0f, v.LapsRemaining); // noise above 31 is not 31.1
        s.LapsRemaining = 31.05;
        Assert.Equal(31.1f, Build(s).LapsRemaining);
    }

    // ---- PRD v3.1 §5: stops mode, page 1 ----

    /// <summary>V31-2: C = 98.0, stint Lr 41, MÉD 2.37 → X = 140, ALVO 97.5 / 41.</summary>
    static OverlayState StopsPageOne(double boxLaps = 41)
    {
        var s = St(SignalState.Blue, fuel: 98.0, lr: boxLaps, proj: 2.37, last: 2.37, mean: 2.37, target: 97.5 / boxLaps, lim: 2.23);
        s.Stops = new StopsState
        {
            Mode = PlanMode.Stops, PlanMeanL = 2.37, BoxLapsRemaining = boxLaps, PlusOneSaveL = 0.0505, BoxLap = 140,
            Outlook = RaceOutlook.None,
        };
        return s;
    }

    [Fact]
    public void V31_2_stops_page_one()
    {
        var v = Build(StopsPageOne());
        Assert.True(v.IsStops);
        Assert.Equal(41.0f, v.BoxIn);
        Assert.Equal(BoxLevel.Neutral, v.Box);
        Assert.Equal(DecisionKind.Ok, v.Decision);
        Assert.Equal(41.0f, v.DecisionValue); // feedback 2026-12-22 (D4): BOX EM 41.0 v, not the spare liters
        Assert.True(v.DecisionIsBoxLaps);
        Assert.Equal(2.38f, v.Target);
        Assert.Equal(TargetLabel.Ate, v.TargetLabel);
        Assert.Equal(0.05f, v.PlusOneSave);
        Assert.Equal(41.1f, v.LapsPossible); // (98.0 − 0.5) / 2.37 = 41.139 with the planner's MÉD
    }

    /// <summary>Daytona, end of lap 32 (feedback 2026-12-22): the box at the end of lap 33, the last stop: 2.04 laps to the
    /// flag, PRÓX 5.75 L.</summary>
    static OverlayState LastStop(NextFill next = NextFill.Liters, double nextL = 5.75, int goal = 1, int stops = 1)
    {
        var s = St(SignalState.Blue, fuel: 5.1, lr: 1.0, proj: 2.55, last: 2.55, mean: 2.56, target: 4.6, lim: 2.40);
        s.Stops = new StopsState
        {
            Mode = PlanMode.Stops, PlanMeanL = 2.56, PlanFuelL = 2.56, BoxLapsRemaining = 1.0, PlusOneSaveL = double.NaN,
            BoxLap = 33, GoalStops = goal,
            Outlook = RaceOutlook.None with
            {
                Available = true, Stops = stops, GoalStops = goal >= 1 ? goal : stops, NeedL = 3.19, LapsToFlag = 3.04, Next = next,
                NextLiters = next == NextFill.Liters ? nextL : double.NaN,
            },
        };
        return s;
    }

    [Fact] // feedback 2026-12-22 (D4)
    public void Blue_in_stops_mode_says_laps_to_the_box()
    {
        var v = Build(StopsPageOne(boxLaps: 3.37));
        Assert.Equal(DecisionKind.Ok, v.Decision);
        Assert.Equal(3.4f, v.DecisionValue); // the chip's 3.37 up to 0.1
        Assert.True(v.DecisionIsBoxLaps);

        var race = StopsPageOne(); race.Stops = StopsState.None;
        var r = Build(race);
        Assert.False(r.DecisionIsBoxLaps);
        Assert.Equal(0.3f, r.DecisionValue); // race mode: FOLGA 97.5 − 41 × 2.37, as before

        var red = StopsPageOne(); red.State = SignalState.Red;
        Assert.False(Build(red).DecisionIsBoxLaps);
    }

    [Theory]
    [InlineData(SignalState.Blue)]
    [InlineData(SignalState.Red)]
    public void No_box_line_with_the_last_splash(SignalState state)
    {
        var s = LastStop();
        s.State = state;
        var v = Build(s);
        Assert.Equal(NoBoxKind.Liters, v.NoBox);
        Assert.Equal(6f, v.NoBoxLiters); // the page 2 PRÓX, whole liters up
        Assert.Equal((sbyte)0, v.NoBoxMore);
        Assert.False(v.NoBoxIsEstimate);
    }

    [Fact]
    public void No_box_line_full_with_more_stops()
    {
        var v = Build(LastStop(next: NextFill.Full, goal: 3, stops: 3));
        Assert.Equal(NoBoxKind.Full, v.NoBox);
        Assert.Equal((sbyte)2, v.NoBoxMore);

        v = Build(LastStop(next: NextFill.Full, goal: 1, stops: 2)); // one stop less: this stop fills, and it is the last
        Assert.Equal(NoBoxKind.Full, v.NoBox);
        Assert.Equal((sbyte)0, v.NoBoxMore);

        v = Build(LastStop(next: NextFill.Full, goal: -1, stops: 4)); // no goal known: P
        Assert.Equal((sbyte)3, v.NoBoxMore);
    }

    [Fact] // final review 1: the count follows the outlook's goal for this P, not the planner's from the line
    public void No_box_line_counts_the_outlook_goal()
    {
        var s = LastStop(next: NextFill.Full, goal: 1, stops: 2);
        s.Stops.Outlook.GoalStops = 2; // P rose to 2 mid-lap with a goal of P decided at the line
        Assert.Equal((sbyte)1, Build(s).NoBoxMore);
    }

    [Fact] // final review 2: a box before the window opens is one stop more (the +1 PARADA pill): never ÚLTIMA PARADA
    public void No_box_line_counts_the_extra_stop()
    {
        var s = LastStop(next: NextFill.Full, goal: 1, stops: 1);
        s.Stops.Pills = StopsPills.ExtraStop;
        var v = Build(s);
        Assert.Equal(NoBoxKind.Full, v.NoBox);
        Assert.Equal((sbyte)1, v.NoBoxMore);
    }

    [Fact] // Review Focus 2
    public void No_box_line_is_an_estimate_under_caution()
    {
        var s = LastStop();
        s.Stops.Outlook.IsEstimate = true;
        Assert.True(Build(s).NoBoxIsEstimate);
    }

    [Fact]
    public void No_line_out_of_stops_mode_or_not_feasible_or_inactive()
    {
        var race = LastStop(); race.Stops.Mode = PlanMode.Race;
        Assert.Equal(NoBoxKind.None, Build(race).NoBox);
        var pit = LastStop(); pit.State = SignalState.NotFeasible;
        Assert.Equal(NoBoxKind.None, Build(pit).NoBox);
        var inactive = LastStop(); inactive.State = SignalState.Inactive;
        Assert.Equal(NoBoxKind.None, Build(inactive).NoBox);
        var unknown = LastStop(); unknown.Stops.Outlook.Available = false;
        Assert.Equal(NoBoxKind.None, Build(unknown).NoBox);
        var noStop = LastStop(); noStop.Stops.Outlook.Stops = 0; noStop.Stops.Outlook.Next = NextFill.None;
        Assert.Equal(NoBoxKind.None, Build(noStop).NoBox);
    }

    [Fact]
    public void Stops_dá_uses_the_planner_mean_not_the_engine_one()
    {
        var s = StopsPageOne();
        s.MeanL = 2.50; // the engine's MÉD (e.g. a baseline) differs from the planner's
        Assert.Equal(41.1f, Build(s).LapsPossible);
        s.Stops.PlanMeanL = double.NaN; // no planner mean: fall back to the engine's
        Assert.Equal(39.0f, Build(s).LapsPossible); // 97.5 / 2.50
    }

    [Fact]
    public void Plus_one_complement_is_only_for_the_blue_state_and_race_mode_has_none()
    {
        var red = StopsPageOne();
        red.State = SignalState.Red;
        Assert.True(float.IsNaN(Build(red).PlusOneSave));
        var blue = StopsPageOne();
        blue.Stops.PlusOneSaveL = double.NaN;
        Assert.True(float.IsNaN(Build(blue).PlusOneSave));
        blue.Stops.Mode = PlanMode.Race; // race mode: the stops fields are ignored
        blue.Stops.PlusOneSaveL = 0.05;
        var v = Build(blue);
        Assert.False(v.IsStops);
        Assert.True(float.IsNaN(v.BoxIn));
        Assert.Equal(BoxLevel.None, v.Box);
        Assert.True(float.IsNaN(v.PlusOneSave));
    }

    [Theory] // V31-6 (limits from the GlanceConfig: 3 and 1)
    [InlineData(3.5, BoxLevel.Neutral)]
    [InlineData(3.0, BoxLevel.Amber)]
    [InlineData(1.5, BoxLevel.Amber)]
    [InlineData(1.0, BoxLevel.Red)]
    [InlineData(0.4, BoxLevel.Red)]
    public void V31_6_box_levels(double lrStint, BoxLevel level)
    {
        Assert.Equal(level, Build(StopsPageOne(lrStint)).Box);
    }

    [Fact]
    public void Box_levels_follow_the_configured_limits_and_box_in_rounds_up()
    {
        var s = StopsPageOne(4.0);
        Assert.Equal(BoxLevel.Neutral, Build(s).Box);
        Assert.Equal(BoxLevel.Amber, Build(s, Cfg with { BoxAmberLaps = 4 }).Box);
        Assert.Equal(BoxLevel.Red, Build(s, Cfg with { BoxAmberLaps = 5, BoxRedLaps = 4 }).Box);
        Assert.Equal(40.1f, Build(StopsPageOne(40.02)).BoxIn); // up to 0.1
        Assert.Equal(40.0f, Build(StopsPageOne(40.0000000001)).BoxIn);
        var nan = StopsPageOne(); nan.Stops.BoxLapsRemaining = double.NaN;
        var v = Build(nan);
        Assert.True(float.IsNaN(v.BoxIn));
        Assert.Equal(BoxLevel.None, v.Box);
    }

    [Fact]
    public void Stops_pills_map()
    {
        var pairs = new (StopsPills In, StatusPills Out)[]
        {
            (StopsPills.Window, StatusPills.Window), (StopsPills.PitCaution, StatusPills.PitCaution),
            (StopsPills.ExtraStop, StatusPills.ExtraStop), (StopsPills.BoxDown, StatusPills.BoxDown), (StopsPills.Max, StatusPills.Max),
        };
        foreach (var (inp, outp) in pairs)
        {
            var s = StopsPageOne();
            s.Stops.Pills = inp;
            Assert.Equal(outp, Build(s).Pills);
        }
        var all = StopsPageOne();
        all.Recording = true;
        all.Stops.Pills = StopsPills.Window | StopsPills.Max;
        Assert.Equal(StatusPills.Rec | StatusPills.Window | StatusPills.Max, Build(all).Pills);
    }

    [Fact]
    public void Race_mode_is_the_v3_screen()
    {
        // With Mode = Race the only difference from the v3 view is the decimals (and the stops fields stay "none")
        var s = St(SignalState.Red, fuel: 74, lr: 32, proj: 2.38, last: 2.39, mean: 2.37, target: 73.5 / 32, lim: 2.23);
        s.Stops = StopsState.None;
        var v = Build(s);
        Assert.Equal(DecisionKind.Economize, v.Decision);
        Assert.Equal(0.08f, v.DecisionValue);
        Assert.Equal(-3, v.ComplementPct);
        Assert.Equal(2.30f, v.Target);
        Assert.False(v.IsStops);
        Assert.True(float.IsNaN(v.BoxIn));
        Assert.True(float.IsNaN(v.PlusOneSave));
        Assert.Equal(BoxLevel.None, v.Box);
        Assert.Equal((31.0f, 32.0f), (v.LapsPossible, v.LapsRemaining));
    }
}
