namespace FuelPace.Core.Strategy;

/// <summary>PRD v3.1 §4.1: race mode (the v3 behaviour, to the flag without stopping) or stops mode (the stint to the box lap).</summary>
public enum PlanMode : byte { Race, Stops }

/// <summary>PRD v3.1 §6.3: what the next stop should take: a full tank (P ≥ 2) or the final splash in liters (P = 1).</summary>
public enum NextFill : byte { None, Full, Liters }

/// <summary>PRD v3.1 §5: the stops-mode status pills (JANELA, PIT? AMARELA, +1 PARADA, BOX ↓, MÁX; DP7 for their durations).</summary>
[Flags]
public enum StopsPills : byte { None = 0, Window = 1, PitCaution = 2, ExtraStop = 4, BoxDown = 8, Max = 16 }

/// <summary>PRD v3.1 §6.4: the mean L/lap of the valid laps of the last 4 stints of this session, oldest → newest (S0 the
/// oldest of the <see cref="Count"/> used). NaN = "—". Kept in memory only.</summary>
public struct StintHistory
{
    public float S0, S1, S2, S3;
    public byte Count;
    /// <summary>The newest entry is the stint in progress (drawn with "*").</summary>
    public bool LastIsCurrent;

    public static StintHistory None => new() { S0 = float.NaN, S1 = float.NaN, S2 = float.NaN, S3 = float.NaN };
}

/// <summary>PRD v3.1 §6: the race page as raw values (the <see cref="Display.RaceViewBuilder"/> rounds them). NaN = unknown;
/// an int of -1 = unknown.</summary>
public struct RaceOutlook
{
    /// <summary>Lr (laps to the flag), Need (L still to buy), P_exato, the spare fuel with P = 0, ALVO_{P−1} and its percent
    /// of MÉD, the "vale a pena?" gain (pit loss, s) and cost (s), and the liters of the final splash.</summary>
    public double LapsToFlag, NeedL, StopsExact, SpareL, MinusOneTargetL, MinusOnePct, GainS, CostS, NextLiters;

    /// <summary>The profile's learned pit loss (s, §9), passed through for page 2 whatever else is known; NaN = not learned.</summary>
    public double PitLossS;

    /// <summary>2026-12-01: the next stop predicted from the learned split: the whole stop over two green laps and the
    /// time stopped in the stall (s). NaN = some piece not learned, or no stop ahead.</summary>
    public double NextStopS, NextBoxS;

    /// <summary>P (minimum stops) and the pit window in laps from now (§6.3). -1 = unknown.</summary>
    public int Stops, WindowOpensIn, WindowClosesIn;
    /// <summary>Final review 1: the stops of the planner's goal for this P (page 2's PRÓX and page 1's NO BOX count them):
    /// never above P, never below P − 1, P − 1 only when the planner's goal is one stop less.</summary>
    public int GoalStops;

    public bool MinusOneFeasible, WindowOpen;
    /// <summary>Feedback 2026-12-22 (D5): the planner's goal is P − 1: L2 is the plan ("META"), not only a note.</summary>
    public bool MinusOneIsGoal;
    /// <summary>The numbers that depend on Lr rest on an estimated lap time (caution): drawn with "~".</summary>
    public bool IsEstimate;
    /// <summary>False: nothing to show (no Lr, no MÉD or no usable tank); every number is "—".</summary>
    public bool Available;
    public NextFill Next;
    public StintHistory Stints;

    public static RaceOutlook None => new()
    {
        LapsToFlag = double.NaN, NeedL = double.NaN, StopsExact = double.NaN, SpareL = double.NaN, MinusOneTargetL = double.NaN,
        MinusOnePct = double.NaN, GainS = double.NaN, CostS = double.NaN, NextLiters = double.NaN,
        PitLossS = double.NaN, NextStopS = double.NaN, NextBoxS = double.NaN,
        Stops = -1, GoalStops = -1, WindowOpensIn = -1, WindowClosesIn = -1,
        Next = NextFill.None, Stints = StintHistory.None,
    };
}

/// <summary>PRD v3.1 §4–§6: what the stops planner and the race outlook computed this strategy run. Travels in
/// <see cref="OverlayState.Stops"/>; the engine leaves it at <c>default</c> and the pipeline fills it.</summary>
public struct StopsState
{
    public PlanMode Mode;

    /// <summary>DP3: the planner's MÉD; the box lap's Lr_stint; the "+1 v −{d}" saving per lap. NaN = none.</summary>
    public double PlanMeanL, BoxLapsRemaining, PlusOneSaveL;

    /// <summary>The box lap X (§4.3); -1 = none.</summary>
    public int BoxLap;

    /// <summary>Feedback 2026-12-22 (D3): the stops the plan makes, P or P − 1 (one stop less when its burn is feasible);
    /// -1 = unknown (race mode, no laps to the flag).</summary>
    public int GoalStops;

    /// <summary>Final review 1: <see cref="GoalStops"/> is one stop less than the P seen when it was decided.</summary>
    public bool GoalIsMinusOne;

    /// <summary>Feedback 2026-12-22 (D3): the plan's L/lap c, the one X is chosen with: ALVO_{P−1} with the goal P − 1,
    /// else MÉD. NaN in race mode.</summary>
    public double PlanFuelL;

    /// <summary>X was moved by ±1 (§7.2) rather than chosen automatically.</summary>
    public bool BoxLapManual;

    /// <summary>For the UI's page controller (§7.1): the car is on pit road / a caution is out.</summary>
    public bool OnPitRoad, Caution;

    /// <summary>DP4: the driver is in the car (<c>IsOnTrack</c> and not watching a replay). While a teammate drives,
    /// <see cref="OnPitRoad"/> may follow the car into the pits: without this, nothing about the page changes.</summary>
    public bool InCar;

    public StopsPills Pills;
    public RaceOutlook Outlook;

    /// <summary>Race mode with nothing planned: every number NaN or -1.</summary>
    public static StopsState None => new()
    {
        Mode = PlanMode.Race, PlanMeanL = double.NaN, BoxLapsRemaining = double.NaN, PlusOneSaveL = double.NaN,
        BoxLap = -1, GoalStops = -1, PlanFuelL = double.NaN, Outlook = RaceOutlook.None,
    };
}
