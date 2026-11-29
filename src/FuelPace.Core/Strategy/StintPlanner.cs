namespace FuelPace.Core.Strategy;

/// <summary>What the <see cref="StintPlanner"/> reads each strategy run (PRD v3.1 §4). A NaN double means "unavailable".</summary>
public struct PlannerInput
{
    /// <summary>C, res, the box-lap position, DP3's MÉD, the feasible limit, U (usable full tank), the learned pit entry
    /// (NaN = the line, §9) and the reference L/lap of the colour.</summary>
    public double SessionTime, FuelL, ReserveL, LapDistPct, PlanMeanL, FeasibleMinL, UsableTankL, PitEntryPct, RefL;

    /// <summary>LapAtual.</summary>
    public int Lap;

    /// <summary>DP2: the raw state with L_rest to the flag (engine call 1) and the displayed state of engine call 2.</summary>
    public SignalState FlagRawState, ShownState;

    /// <summary>Enabled: CFG-V31-01 automatic and no manual stint mode. RefuelledThisStop: the fuel rose more than 0.05 L
    /// on pit road. CrossedLine: this run saw the start/finish line. RaceStart: the green flag of a race.</summary>
    public bool Enabled, Inactive, OnPitRoad, RefuelledThisStop, CrossedLine, RaceStart;
}

/// <summary>
/// PRD v3.1 §4.1 and §4.3: chooses race or stops mode (one-lap hysteresis), the box lap X and the Lr_stint the engine gets
/// in stops mode. Strategy thread, zero allocation. Wave 0 skeleton: always race mode, nothing planned (front A).
/// </summary>
public sealed class StintPlanner
{
    /// <summary>New session or connection: race mode, no X, no stint history.</summary>
    public void Reset() { }

    /// <summary>+1 / −1 lap on X (§7.2), applied on the next <see cref="Update"/>.</summary>
    public void Adjust(int delta) { }

    /// <summary>X back to the automatic value, on the next <see cref="Update"/>.</summary>
    public void BackToAuto() { }

    /// <summary>Writes the mode, X, Lr_stint, the "+1 v" saving and the pills; <see cref="StopsState.Outlook"/>,
    /// <see cref="StopsState.OnPitRoad"/> and <see cref="StopsState.Caution"/> are the pipeline's, filled after this call.</summary>
    public void Update(in PlannerInput p, ref StopsState s) => s = StopsState.None;
}
