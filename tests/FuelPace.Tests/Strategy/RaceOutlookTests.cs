using FuelPace.Core.Strategy;

namespace FuelPace.Tests.Strategy;

/// <summary>PRD v3.1 §4.2, §6.1–6.3 and §12 (V31-3, V31-4): the race page's raw numbers (the RaceViewBuilder rounds them).</summary>
public class RaceOutlookTests
{
    /// <summary>The §12 fixture: res 0.5, cap 100 → U 99.5, MÉD 2.37, lim 2.23, on the line.</summary>
    static OutlookInput Fixture(double fuelL, double lapsToFlag) => new()
    {
        FuelL = fuelL, ReserveL = 0.5, UsableTankL = 99.5, LapsToFlag = lapsToFlag, MeanL = 2.37, LapDistPct = 0,
        FeasibleMinL = 2.23, FuelVsTimeB = double.NaN, PitLossS = double.NaN, SplashMarginLaps = 1,
        FreeTankAtBoxL = double.NaN, PitLaneLossS = double.NaN, PitServiceS = double.NaN, RefuelLps = double.NaN,
        Stints = StintHistory.None,
    };

    /// <summary>The learned split: lane 13 s, service 5 s, 2.5 L/s.</summary>
    static OutlookInput Learned(OutlookInput i)
    {
        i.PitLaneLossS = 13; i.PitServiceS = 5; i.RefuelLps = 2.5;
        return i;
    }

    [Fact] // 2026-12-01: a full fill takes the room in the tank at the box lap: box = service + L / rate, stop = lane + box
    public void Next_stop_full_fill_is_lane_plus_service_plus_the_free_tank_over_the_rate()
    {
        var i = Learned(Fixture(60, 300));
        i.FreeTankAtBoxL = 80;
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(NextFill.Full, o.Next);
        Assert.Equal(5 + 80 / 2.5, o.NextBoxS, 9);
        Assert.Equal(13 + 5 + 80 / 2.5, o.NextStopS, 9);
    }

    [Fact] // the final splash: its own liters
    public void Next_stop_splash_uses_the_splash_liters()
    {
        var i = Learned(Fixture(81, 60));
        i.FreeTankAtBoxL = 80;
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.Equal(5 + 64.07 / 2.5, o.NextBoxS, 9);
        Assert.Equal(13 + 5 + 64.07 / 2.5, o.NextStopS, 9);
    }

    [Fact] // any piece missing (or no stop at all) → no prediction
    public void Next_stop_needs_every_piece()
    {
        var full = Learned(Fixture(60, 300)); // FreeTankAtBoxL unknown: a full fill has no liters
        Assert.True(double.IsNaN(RaceOutlookCalculator.Compute(full).NextStopS));
        var noRate = Learned(Fixture(81, 60)); noRate.FreeTankAtBoxL = 80; noRate.RefuelLps = double.NaN;
        var noLane = Learned(Fixture(81, 60)); noLane.FreeTankAtBoxL = 80; noLane.PitLaneLossS = double.NaN;
        var noService = Learned(Fixture(81, 60)); noService.FreeTankAtBoxL = 80; noService.PitServiceS = double.NaN;
        var zeroRate = Learned(Fixture(81, 60)); zeroRate.FreeTankAtBoxL = 80; zeroRate.RefuelLps = 0;
        var noStop = Learned(Fixture(98, 20)); noStop.FreeTankAtBoxL = 80;
        foreach (var i in new[] { noRate, noLane, noService, zeroRate, noStop })
        {
            var o = RaceOutlookCalculator.Compute(i);
            Assert.True(double.IsNaN(o.NextStopS) && double.IsNaN(o.NextBoxS));
        }
        Assert.True(double.IsNaN(RaceOutlook.None.NextStopS) && double.IsNaN(RaceOutlook.None.NextBoxS));
    }

    [Fact] // skipping a stop saves the lane and the service; the fuel is added anyway in the other stops
    public void Gain_is_lane_plus_service_once_the_split_is_learned()
    {
        var i = Learned(Fixture(98, 42.5));
        i.FuelVsTimeB = -11.4;
        i.PitLossS = 62;
        var o = RaceOutlookCalculator.Compute(i);
        Assert.True(o.MinusOneFeasible);
        Assert.Equal(13 + 5, o.GainS, 9);
    }

    [Fact]
    public void V31_3_many_stops()
    {
        var o = RaceOutlookCalculator.Compute(Fixture(60, 300));
        Assert.True(o.Available);
        Assert.Equal(300, o.LapsToFlag, 9);
        Assert.Equal(651.5, o.NeedL, 9);
        Assert.Equal(6.548, o.StopsExact, 3);
        Assert.Equal(7, o.Stops);
        Assert.True(double.IsNaN(o.SpareL));
        Assert.Equal(2.188, o.MinusOneTargetL, 3);
        Assert.Equal(7.7, o.MinusOnePct, 1);
        Assert.False(o.MinusOneFeasible);
        Assert.Equal(7, o.WindowOpensIn);
        Assert.Equal(25, o.WindowClosesIn);
        Assert.False(o.WindowOpen);
        Assert.Equal(NextFill.Full, o.Next);
        Assert.True(double.IsNaN(o.NextLiters));
    }

    [Fact]
    public void V31_4_final_splash()
    {
        var o = RaceOutlookCalculator.Compute(Fixture(81, 60));
        Assert.Equal(61.7, o.NeedL, 9);
        Assert.Equal(0.620, o.StopsExact, 3);
        Assert.Equal(1, o.Stops);
        Assert.Equal(1.342, o.MinusOneTargetL, 3);
        Assert.Equal(43.4, o.MinusOnePct, 1);
        Assert.False(o.MinusOneFeasible);
        Assert.Equal(19, o.WindowOpensIn);
        Assert.Equal(33, o.WindowClosesIn);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.Equal(64.07, o.NextLiters, 9);
    }

    [Fact] // V31-5's page 2: C 74, Lr 34 → PARADAS 1 (0.1), PRÓX 9.45 → 10 L
    public void V31_5_one_short_stop()
    {
        var o = RaceOutlookCalculator.Compute(Fixture(74, 34));
        Assert.Equal(7.08, o.NeedL, 9);
        Assert.Equal(0.0712, o.StopsExact, 4);
        Assert.Equal(1, o.Stops);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.Equal(9.45, o.NextLiters, 9);
    }

    [Fact] // §6.1: P = 0 → SEM PARADA, sobra (C − res) − Lr × MÉD; no −1 parada, no window, no next fill
    public void No_stop_reports_spare()
    {
        var o = RaceOutlookCalculator.Compute(Fixture(98, 40));
        Assert.True(o.Available);
        Assert.Equal(0, o.Stops);
        Assert.Equal(0, o.NeedL);
        Assert.Equal(0, o.StopsExact);
        Assert.Equal(97.5 - 40 * 2.37, o.SpareL, 9);
        Assert.True(double.IsNaN(o.MinusOneTargetL));
        Assert.True(double.IsNaN(o.MinusOnePct));
        Assert.False(o.MinusOneFeasible);
        Assert.True(double.IsNaN(o.GainS) && double.IsNaN(o.CostS));
        Assert.Equal(-1, o.WindowOpensIn);
        Assert.Equal(-1, o.WindowClosesIn);
        Assert.False(o.WindowOpen);
        Assert.Equal(NextFill.None, o.Next);
    }

    [Fact] // §6.3: an opening at or below zero means the window is already open
    public void Window_open_when_opening_is_due()
    {
        // Lr 50, C 60: Need 118.5 − 59.5 = 59 → P 1; opens in ceil(50 − 99.5 / 2.37) = ceil(8.02) = 9
        Assert.False(RaceOutlookCalculator.Compute(Fixture(60, 50)).WindowOpen);
        // Lr 40: opens in ceil(40 − 41.98) = −1 → open; still closes in floor(25.105 − 1) + 1 = 25
        var o = RaceOutlookCalculator.Compute(Fixture(60, 40));
        Assert.True(o.WindowOpensIn <= 0);
        Assert.True(o.WindowOpen);
        Assert.Equal(25, o.WindowClosesIn);
        Assert.Equal(1, o.Stops);
    }

    [Fact] // §6.3 and feedback 2026-12-22 (D5): a splash the free tank at the box lap cannot take is a full fill
    public void Splash_capped_by_the_tank_is_full()
    {
        var i = Fixture(81, 60);
        i.FreeTankAtBoxL = 50;
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(NextFill.Full, o.Next);
        Assert.True(double.IsNaN(o.NextLiters));

        i.FreeTankAtBoxL = 80; // room for the whole splash: its liters
        o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.Equal(64.07, o.NextLiters, 9);
    }

    /// <summary>Daytona: res 0.5, U 45.5, MÉD 2.63, lim 2.4722, margin 1, free tank at the box 43, on the line.</summary>
    static OutlookInput Daytona(double fuelL, double lapsToFlag, int goalStops, double meanL = 2.63, bool? minusOne = null) => new()
    {
        FuelL = fuelL, ReserveL = 0.5, UsableTankL = 45.5, LapsToFlag = lapsToFlag, MeanL = meanL, LapDistPct = 0,
        FeasibleMinL = 2.4722, FuelVsTimeB = double.NaN, PitLossS = double.NaN, SplashMarginLaps = 1,
        FreeTankAtBoxL = 43, PitLaneLossS = double.NaN, PitServiceS = double.NaN, RefuelLps = double.NaN,
        Stints = StintHistory.None, GoalStops = goalStops,
        // the planner's goal at the line: one stop less than the P it saw there (by default, the goal below this P)
        GoalIsMinusOne = minusOne ?? goalStops == StintPlanner.StopsFor(fuelL - 0.5, lapsToFlag, meanL, 45.5) - 1,
    };

    [Fact] // final review 1: a goal decided at the line with P 1 is no META when a heavier lap makes P 2 mid-lap
    public void A_goal_decided_at_a_lower_p_follows_the_new_p()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(36.04, 32, goalStops: 1, minusOne: false));
        Assert.Equal(2, o.Stops);
        Assert.Equal(2, o.GoalStops);
        Assert.False(o.MinusOneIsGoal);
    }

    [Fact] // final review 1: one stop less stays one less than the P of now, never fewer stops than P − 1
    public void A_minus_one_goal_follows_a_higher_p()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(20, 45, goalStops: 1, minusOne: true)); // 45 × 2.63 − 19.5 = 98.85: P 3 now
        Assert.Equal(3, o.Stops);
        Assert.Equal(2, o.GoalStops);
        Assert.True(o.MinusOneIsGoal);
    }

    [Fact] // final review 1: a lighter lap that brings P down to the goal leaves the goal at P, no META
    public void A_minus_one_goal_at_a_lower_p_is_p()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(36.04, 32, goalStops: 2, minusOne: true)); // the line saw P 3
        Assert.Equal(2, o.Stops);
        Assert.Equal(2, o.GoalStops);
        Assert.False(o.MinusOneIsGoal);
    }

    [Fact] // D5: the next fill follows the planner's goal, and L2 says the plan is already one stop less
    public void Next_fill_follows_the_goal()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(36.04, 32, goalStops: 1));
        Assert.Equal(2, o.Stops);
        Assert.Equal(48.62, o.NeedL, 9);
        Assert.Equal(NextFill.Full, o.Next); // 48.62 + 2.63 does not fit in 43: the tank fills
        Assert.True(o.MinusOneIsGoal);

        o = RaceOutlookCalculator.Compute(Daytona(36.04, 32, goalStops: 2));
        Assert.Equal(NextFill.Full, o.Next);
        Assert.False(o.MinusOneIsGoal);

        o = RaceOutlookCalculator.Compute(Daytona(36.04, 32, goalStops: -1)); // no goal: P, as before
        Assert.Equal(NextFill.Full, o.Next);
        Assert.False(o.MinusOneIsGoal);
    }

    [Fact] // D5: a goal above P (one decided before a lighter lap) never asks for more stops than P
    public void A_goal_above_p_follows_p()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(2.53, 2.04, goalStops: 2, meanL: 2.56));
        Assert.Equal(1, o.Stops);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.False(o.MinusOneIsGoal);
    }

    [Fact] // the stop at the end of Daytona's lap 33: 2.53 L, 2.04 laps to go at 2.56 → PÔR 6 L
    public void Daytona_last_splash_is_six_liters()
    {
        var o = RaceOutlookCalculator.Compute(Daytona(2.53, 2.04, goalStops: 1, meanL: 2.56));
        Assert.Equal(1, o.Stops);
        Assert.Equal(NextFill.Liters, o.Next);
        Assert.Equal(2.04 * 2.56 - 2.03 + 2.56, o.NextLiters, 9); // need 3.19 + one lap of margin = 5.75
        Assert.Equal(6, (int)Math.Ceiling(o.NextLiters));
    }

    [Fact] // the learned pit loss goes to page 2 as it is, with or without the rest of the outlook
    public void Pit_loss_passes_through_whatever_else_is_known()
    {
        var i = Fixture(60, 300);
        i.PitLossS = 34.6;
        Assert.Equal(34.6, RaceOutlookCalculator.Compute(i).PitLossS, 9);

        i.UsableTankL = double.NaN; // nothing else available
        var o = RaceOutlookCalculator.Compute(i);
        Assert.False(o.Available);
        Assert.Equal(34.6, o.PitLossS, 9);

        Assert.True(double.IsNaN(RaceOutlook.None.PitLossS));
    }

    [Fact] // §6.2: "vale a pena?" needs the fuel-vs-time fit, the learned pit loss and a feasible −1 parada
    public void Gain_and_cost_need_fit_and_pit_loss()
    {
        var i = Fixture(98, 42.5); // Need 100.725 − 97.5 = 3.225 → P 1; ALVO_0 = 97.5 / 42.5 = 2.294 ≥ 2.23 ✓
        i.FuelVsTimeB = -11.4;
        i.PitLossS = 62;
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(1, o.Stops);
        Assert.True(o.MinusOneFeasible);
        Assert.Equal(62, o.GainS, 9);
        // the time the saving costs: −b × (MÉD − ALVO_0) × Lr (b is s/L, negative: less fuel, slower)
        Assert.Equal(11.4 * (2.37 - 97.5 / 42.5) * 42.5, o.CostS, 9);

        var noFit = i;
        noFit.FuelVsTimeB = double.NaN;
        o = RaceOutlookCalculator.Compute(noFit);
        Assert.True(o.MinusOneFeasible);
        Assert.True(double.IsNaN(o.GainS) && double.IsNaN(o.CostS));

        var noLoss = i;
        noLoss.PitLossS = double.NaN;
        o = RaceOutlookCalculator.Compute(noLoss);
        Assert.True(double.IsNaN(o.GainS) && double.IsNaN(o.CostS));

        var infeasible = Fixture(60, 300);
        infeasible.FuelVsTimeB = -11.4;
        infeasible.PitLossS = 62;
        o = RaceOutlookCalculator.Compute(infeasible);
        Assert.False(o.MinusOneFeasible);
        Assert.True(double.IsNaN(o.GainS) && double.IsNaN(o.CostS));
    }

    [Fact] // §6.2: the ✓ compares the values rounded to 0.01 (V31-R3: in decimal, not on the double)
    public void Minus_one_feasibility_compares_rounded_values()
    {
        var i = Fixture(98, 43.7); // ALVO_0 = 97.5 / 43.7 = 2.2311 → 2.23 ≥ 2.23
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(1, o.Stops);
        Assert.True(o.MinusOneFeasible);
        i.LapsToFlag = 43.8; // 2.2260 → 2.23 too
        Assert.True(RaceOutlookCalculator.Compute(i).MinusOneFeasible);
        i.LapsToFlag = 43.9; // 2.2210 → 2.22
        Assert.False(RaceOutlookCalculator.Compute(i).MinusOneFeasible);
    }

    [Fact] // Review Focus 4: no usable tank → nothing on page 2 depends on a division by zero
    public void Unknown_tank_keeps_race_mode_and_blank_outlook()
    {
        var stints = new StintHistory { S0 = 2.37f, S1 = float.NaN, S2 = float.NaN, S3 = float.NaN, Count = 1 };
        foreach (double u in new[] { double.NaN, 0, -3 })
        {
            var i = Fixture(60, 300);
            i.UsableTankL = u;
            i.Stints = stints;
            var o = RaceOutlookCalculator.Compute(i);
            Assert.False(o.Available);
            Assert.Equal(-1, o.Stops);
            Assert.True(double.IsNaN(o.NeedL) && double.IsNaN(o.StopsExact) && double.IsNaN(o.MinusOneTargetL));
            Assert.Equal(-1, o.WindowOpensIn);
            Assert.Equal(NextFill.None, o.Next);
            Assert.Equal(stints, o.Stints); // §6.5: the page stays reachable; the stint history does not need U
        }
    }

    [Fact] // §6.5: no Lr or no MÉD → "—"
    public void Missing_laps_or_mean_is_blank()
    {
        var i = Fixture(60, double.NaN);
        Assert.False(RaceOutlookCalculator.Compute(i).Available);
        i = Fixture(60, 0);
        Assert.False(RaceOutlookCalculator.Compute(i).Available);
        i = Fixture(60, 300);
        i.MeanL = double.NaN;
        Assert.False(RaceOutlookCalculator.Compute(i).Available);
        i = Fixture(double.NaN, 300);
        Assert.False(RaceOutlookCalculator.Compute(i).Available);
    }

    [Fact] // §6.5: the "~" of a caution estimate passes straight through, and so does the stint history
    public void Estimate_and_stints_pass_through()
    {
        var i = Fixture(60, 300);
        i.IsEstimate = true;
        i.Stints = new StintHistory { S0 = 2.41f, S1 = 2.39f, S2 = float.NaN, S3 = float.NaN, Count = 2, LastIsCurrent = true };
        var o = RaceOutlookCalculator.Compute(i);
        Assert.True(o.IsEstimate);
        Assert.Equal(i.Stints, o.Stints);
    }

    [Fact] // V31-R3: a whole number of tanks that floating point puts a hair above does not add a stop
    public void Stops_ceiling_tolerates_floating_point()
    {
        // Need exactly one tank: Lr × MÉD − usable = 99.5 with Lr = (99.5 + 59.5) / 2.37
        var i = Fixture(60, (99.5 + 59.5) / 2.37);
        var o = RaceOutlookCalculator.Compute(i);
        Assert.Equal(1, o.Stops);
    }
}
