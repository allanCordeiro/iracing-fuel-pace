using FuelPace.Core.Display;
using FuelPace.Core.Strategy;
using FuelPace.Tests.Support;

namespace FuelPace.Tests.Display;

/// <summary>PRD v3.1 §6 and V31-3 / V31-4: page 2 (Prova) as the builder rounds it.</summary>
[Collection(FuelPace.Tests.Perf.PerfCollection.Name)]
public sealed class RaceViewBuilderTests
{
    static readonly double N = double.NaN;

    static OverlayState WithOutlook(RaceOutlook o) => new() { Stops = new StopsState { Mode = PlanMode.Stops, Outlook = o } };

    /// <summary>V31-3: Lr = 300, C = 60.0, MÉD 2.37 → 7 stops (6.548), need 651.5 L, ALVO_6 2.188 (−7.7%).</summary>
    static RaceOutlook Many() => new()
    {
        LapsToFlag = 300, NeedL = 651.5, StopsExact = 6.548, SpareL = N, MinusOneTargetL = 2.188, MinusOnePct = 7.68, GainS = N, CostS = N,
        NextLiters = N, Stops = 7, WindowOpensIn = 7, WindowClosesIn = 25, MinusOneFeasible = false, WindowOpen = false,
        Available = true, Next = NextFill.Full, Stints = StintHistory.None,
    };

    /// <summary>V31-4: Lr = 60, C = 81.0 → 1 stop (0.620), need 61.7 L, ALVO_0 1.342 (−43%), splash 64.07 L.</summary>
    static RaceOutlook Splash() => new()
    {
        LapsToFlag = 60, NeedL = 61.7, StopsExact = 0.620, SpareL = N, MinusOneTargetL = 1.342, MinusOnePct = 43.4, GainS = N, CostS = N,
        NextLiters = 64.07, Stops = 1, WindowOpensIn = 19, WindowClosesIn = 33, MinusOneFeasible = false, WindowOpen = false,
        Available = true, Next = NextFill.Liters, Stints = StintHistory.None,
    };

    [Fact]
    public void V31_3_many_stops()
    {
        var v = RaceViewBuilder.Build(WithOutlook(Many()));
        Assert.Equal(RaceHeadline.Stops, v.Headline);
        Assert.Equal((short)7, v.Stops);
        Assert.Equal(6.6f, v.StopsExact); // 6.548 up to 0.1
        Assert.Equal((short)652, v.NeedL); // 651.5 up
        Assert.True(v.ShowMinusOne);
        Assert.Equal(2.19f, v.MinusOneTarget);
        Assert.Equal((sbyte)-8, v.MinusOnePct);
        Assert.False(v.MinusOneFeasible);
        Assert.Equal((short)7, v.WindowOpensIn);
        Assert.Equal((short)25, v.WindowClosesIn);
        Assert.False(v.WindowOpen);
        Assert.Equal(NextFill.Full, v.Next);
    }

    [Fact] // feedback 2026-12-22 (D5): L2 says when one stop less is already the plan
    public void Minus_one_line_carries_the_goal()
    {
        var o = Many(); o.MinusOneFeasible = true; o.MinusOneIsGoal = true;
        Assert.True(RaceViewBuilder.Build(WithOutlook(o)).MinusOneIsGoal);
        o.MinusOneIsGoal = false;
        Assert.False(RaceViewBuilder.Build(WithOutlook(o)).MinusOneIsGoal);
    }

    [Fact] // Daytona's last stop: 5.75 L → PRÓX 6 L
    public void Daytona_last_splash_shows_six_liters()
    {
        var o = Many(); o.Stops = 1; o.Next = NextFill.Liters; o.NextLiters = 5.7524;
        Assert.Equal((short)6, RaceViewBuilder.Build(WithOutlook(o)).NextLiters);
    }

    [Fact] // the learned pit loss, whole seconds, shown even without the rest of the outlook; unknown → -1
    public void Pit_loss_is_whole_seconds_and_needs_nothing_else()
    {
        var o = Many(); o.PitLossS = 34.5;
        Assert.Equal((short)35, RaceViewBuilder.Build(WithOutlook(o)).PitLossS);

        var none = RaceOutlook.None; none.PitLossS = 61.2;
        Assert.Equal((short)61, RaceViewBuilder.Build(WithOutlook(none)).PitLossS);

        o.PitLossS = N;
        Assert.Equal((short)-1, RaceViewBuilder.Build(WithOutlook(o)).PitLossS);
        o.PitLossS = 0.2; // rounds to 0: nothing worth showing
        Assert.Equal((short)-1, RaceViewBuilder.Build(WithOutlook(o)).PitLossS);
        Assert.Equal((short)-1, RaceViewBuilder.Build(new OverlayState { Stops = StopsState.None }).PitLossS);
    }

    [Fact] // the next stop's prediction, whole seconds; ≤ 0 or unknown → -1, and it needs the outlook
    public void Next_stop_prediction_is_whole_seconds()
    {
        var o = Many(); o.NextStopS = 51.6; o.NextBoxS = 32.4;
        var v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal(((short)52, (short)32), (v.NextStopS, v.NextBoxS));

        o.NextStopS = N; o.NextBoxS = N;
        v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal(((short)-1, (short)-1), (v.NextStopS, v.NextBoxS));

        var none = RaceOutlook.None; none.NextStopS = 51.6; none.NextBoxS = 32.4; // not available: nothing to predict from
        v = RaceViewBuilder.Build(WithOutlook(none));
        Assert.Equal(((short)-1, (short)-1), (v.NextStopS, v.NextBoxS));
    }

    [Fact]
    public void V31_4_final_splash()
    {
        var v = RaceViewBuilder.Build(WithOutlook(Splash()));
        Assert.Equal((short)1, v.Stops);
        Assert.Equal(0.7f, v.StopsExact); // 0.620 up
        Assert.Equal((short)62, v.NeedL);
        Assert.Equal(1.34f, v.MinusOneTarget);
        Assert.Equal((sbyte)-43, v.MinusOnePct);
        Assert.Equal((short)19, v.WindowOpensIn);
        Assert.Equal((short)33, v.WindowClosesIn);
        Assert.Equal(NextFill.Liters, v.Next);
        Assert.Equal((short)65, v.NextLiters); // 61.7 + 2.37 = 64.07 up
    }

    [Fact]
    public void Exact_boundaries_do_not_round_up_on_noise()
    {
        var o = Many();
        o.StopsExact = 6.5000000001; // noise on 6.5
        o.NeedL = 652.0000000001;
        o.NextLiters = 65.0000000001; o.Next = NextFill.Liters;
        var v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal(6.5f, v.StopsExact);
        Assert.Equal((short)652, v.NeedL);
        Assert.Equal((short)65, v.NextLiters);
    }

    [Fact]
    public void No_stop_headline()
    {
        var o = RaceOutlook.None;
        o.Available = true; o.Stops = 0; o.StopsExact = 0; o.NeedL = 0; o.SpareL = 3.46; o.LapsToFlag = 30;
        o.WindowOpensIn = 1; o.WindowClosesIn = 31; o.Stints = new StintHistory { S0 = 2.37f, S1 = N_f, S2 = N_f, S3 = N_f, Count = 1, LastIsCurrent = true };
        var v = RaceViewBuilder.Build(new OverlayState { Stops = new StopsState { Mode = PlanMode.Race, Outlook = o } });
        Assert.Equal(RaceHeadline.NoStop, v.Headline);
        Assert.Equal((short)0, v.Stops);
        Assert.Equal(3.5f, v.SpareL);
        Assert.False(v.ShowMinusOne); // L2 goes away with P = 0
        Assert.Equal((byte)1, v.StintCount); // L3 and L4 stay
        Assert.Equal((short)31, v.WindowClosesIn);
    }

    const float N_f = float.NaN;

    [Fact]
    public void Negative_spare_shows_zero()
    {
        var o = RaceOutlook.None;
        o.Available = true; o.Stops = 0; o.SpareL = -0.2;
        Assert.Equal(0f, RaceViewBuilder.Build(WithOutlook(o)).SpareL);
    }

    [Fact]
    public void Race_view_without_tank_is_all_dashes()
    {
        // Review Focus 4: no usable tank → no U → every number that depends on it is "—", and nothing divides by zero
        var s = new OverlayState { Stops = StopsState.None };
        var v = RaceViewBuilder.Build(s);
        Assert.Equal(RaceHeadline.None, v.Headline);
        Assert.Equal((short)-1, v.Stops);
        Assert.True(float.IsNaN(v.StopsExact));
        Assert.Equal((short)-1, v.NeedL);
        Assert.True(float.IsNaN(v.SpareL));
        Assert.False(v.ShowMinusOne);
        Assert.True(float.IsNaN(v.MinusOneTarget));
        Assert.Equal((short)-1, v.WindowOpensIn);
        Assert.Equal((short)-1, v.WindowClosesIn);
        Assert.Equal(NextFill.None, v.Next);
        Assert.Equal((short)-1, v.NextLiters);
        Assert.Equal((byte)0, v.StintCount);
        Assert.True(float.IsNaN(v.Stint0) && float.IsNaN(v.Stint3));
        // the default state (the engine's output before the pipeline fills Stops) reads as nothing known too
        var d = RaceViewBuilder.Build(default);
        Assert.Equal(RaceHeadline.None, d.Headline);
        Assert.Equal((short)-1, d.Stops);
        // an outlook marked unavailable ignores whatever numbers it carries
        var o = Many(); o.Available = false;
        Assert.Equal(RaceHeadline.None, RaceViewBuilder.Build(WithOutlook(o)).Headline);
        Assert.Equal((short)-1, RaceViewBuilder.Build(WithOutlook(o)).Stops);
    }

    [Fact]
    public void Open_window_and_the_vale_a_pena_numbers()
    {
        var o = Many();
        o.WindowOpen = true; o.WindowOpensIn = -3;
        var v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.True(v.WindowOpen);
        Assert.Equal((short)0, v.WindowOpensIn); // opening ≤ 0: already open
        Assert.Equal((short)-1, v.GainS);

        // ✓ with data: ganha 30 s · custa ~12 s
        o.MinusOneFeasible = true; o.GainS = 30.4; o.CostS = 11.6;
        v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.True(v.MinusOneFeasible);
        Assert.Equal((short)30, v.GainS);
        Assert.Equal((short)12, v.CostS);
        // ✗ never shows them
        o.MinusOneFeasible = false;
        v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal((short)-1, v.GainS);
        Assert.Equal((short)-1, v.CostS);
        // ✓ without a learned pit loss: only the mark
        o.MinusOneFeasible = true; o.GainS = N;
        v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal((short)-1, v.GainS);
        Assert.Equal((short)-1, v.CostS);
    }

    [Fact]
    public void Stints_mark_the_current_one()
    {
        var o = Many();
        o.Stints = new StintHistory { S0 = 2.371f, S1 = 2.41f, S2 = 2.386f, S3 = N_f, Count = 3, LastIsCurrent = true };
        var v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal((byte)3, v.StintCount);
        Assert.True(v.LastIsCurrent);
        Assert.Equal((2.37f, 2.41f, 2.39f), (v.Stint0, v.Stint1, v.Stint2));
        Assert.True(float.IsNaN(v.Stint3));
        o.Stints.LastIsCurrent = false;
        Assert.False(RaceViewBuilder.Build(WithOutlook(o)).LastIsCurrent);
    }

    [Fact]
    public void Estimate_passes_through_and_the_view_is_a_value()
    {
        var o = Many(); o.IsEstimate = true;
        Assert.True(RaceViewBuilder.Build(WithOutlook(o)).IsEstimate);
        var a = RaceViewBuilder.Build(WithOutlook(Many()));
        var o2 = Many(); o2.NeedL = 651.52; // sub-display noise: the same picture
        Assert.Equal(a, RaceViewBuilder.Build(WithOutlook(o2)));
    }

    [Fact]
    public void Huge_values_are_capped()
    {
        var o = Many();
        o.Stops = 500; o.StopsExact = 499.5; o.NeedL = 1e7; o.WindowOpensIn = 5000; o.WindowClosesIn = 5000;
        var v = RaceViewBuilder.Build(WithOutlook(o));
        Assert.Equal((short)99, v.Stops);
        Assert.Equal(99.9f, v.StopsExact);
        Assert.Equal((short)9999, v.NeedL);
        Assert.Equal((short)999, v.WindowOpensIn);
        Assert.Equal((short)999, v.WindowClosesIn);
    }

    [Fact]
    public void Build_allocates_nothing_after_warmup()
    {
        var a = WithOutlook(Many());
        var b = WithOutlook(Splash());
        var c = new OverlayState { Stops = StopsState.None };
        for (int i = 0; i < 20; i++) { RaceViewBuilder.Build(in a); RaceViewBuilder.Build(in b); RaceViewBuilder.Build(in c); }
        var m = AllocationMeasure.Start();
        for (int i = 0; i < 10_000; i++) { RaceViewBuilder.Build(in a); RaceViewBuilder.Build(in b); RaceViewBuilder.Build(in c); }
        m.AssertNone();
    }

    [Fact] // final review: the JANELA and PIT? AMARELA pills of page 1 also show next to P2 (a caution switches to page 2)
    public void Window_and_pit_caution_pills_travel_to_page_2()
    {
        var s = WithOutlook(Many());
        s.Stops.Pills = StopsPills.Window | StopsPills.PitCaution | StopsPills.ExtraStop | StopsPills.Max;
        Assert.Equal(StatusPills.Window | StatusPills.PitCaution, RaceViewBuilder.Build(in s).Pills);
        s.Stops.Pills = StopsPills.PitCaution;
        Assert.Equal(StatusPills.PitCaution, RaceViewBuilder.Build(in s).Pills);
        s.Stops.Mode = PlanMode.Race; // race mode: page 1 draws no stops pills either
        Assert.Equal(StatusPills.None, RaceViewBuilder.Build(in s).Pills);
    }
}
