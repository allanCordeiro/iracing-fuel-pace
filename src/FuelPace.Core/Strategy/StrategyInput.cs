namespace FuelPace.Core.Strategy;

/// <summary>Per-tick inputs to <see cref="FuelStrategyEngine"/>. A NaN double means "unavailable".</summary>
public struct StrategyInput
{
    /// <summary>Every field zero except <see cref="LapsRemainingOverride"/> and <see cref="PreviousStintMeanL"/>, which
    /// start as NaN ("none"), so an input built with <c>new()</c> keeps the v3 behaviour.</summary>
    public StrategyInput() { }

    public double SessionTime, FuelL, LapDistPct, LapProjectionL, LastLapL, StintMeanL, StintMeanLapS, LastLapTimeS,
        SessionTimeRemain, LeaderPaceS, LeaderLapDistPct, EstLapTimeS;
    public bool LastLapInvalid, Inactive, IsElectric, Caution, IsRaceSession, LeaderFinished, IFinished, IAmLeader, BopMismatch, Recording;
    public int StintLapsDone, SessionLapsRemainEx, RecValid, RecTotal, LeaderCarIdx;
    public RaceKind Race;

    /// <summary>PRD v3.1 §4.3 / DP1: the L_rest the stops planner chose (laps to the box lap), used instead of the auto
    /// count after the <see cref="IFinished"/> check. NaN = none (the pipeline always fills it). A configured stint mode
    /// (<see cref="LapsMode.Stint"/>) wins over it.</summary>
    public double LapsRemainingOverride = double.NaN;

    /// <summary>Feedback 2026-12-22 (D1): the valid laps of the stint in progress (<see cref="StintMeanL"/>'s sample).</summary>
    public int StintValidLaps;

    /// <summary>Feedback 2026-12-22 (D1): the mean of the previous stint of this session; NaN = none.</summary>
    public double PreviousStintMeanL = double.NaN;
}
