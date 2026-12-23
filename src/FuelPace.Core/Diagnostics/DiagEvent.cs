namespace FuelPace.Core.Diagnostics;

/// <summary>Values 1-999 are reserved for Core; the App registers its own from 1000.</summary>
public enum DiagEvent : ushort
{
    SourceOpened = 1,
    SourceEnded,
    LayoutResolved,
    SessionInfoChanged,
    TornRead,
    FrameGap,
    LapBoundary,
    LapTimeResolved,
    LapReasonTriggered,
    LapCompleted,
    StintStarted,
    LeaderChanged,
    LeaderLapAccepted,
    LeaderLapRejected,
    LeaderPaceSource,
    StateChanged,
    InsightChanged,
    OverlayVersion,
    StrategyTrace,
    CaptureStarted,
    CaptureLap,
    CaptureStopped,
    ProfileSaved,
    ProfileSaveFailed,
    ProfileQuarantined,
    PerfMinute,
    UserMark,
    /// <summary>Feedback 2026-12-19: what page 1 counts, at the line and at half lap: the fuel, the margin to its target (the
    /// box lap, or the flag with boxLap -1) and the margin to the flag. Info, so a release build's bundle has it.</summary>
    LapPlan,
    /// <summary>Feedback 2026-12-22 (D6): with each <see cref="LapPlan"/>, the planner's goal in stops (-1 unknown), the plan's
    /// L/lap c and the number of page 1's NO BOX line (-1 = CHEIO, NaN = no line). Info.</summary>
    LapGoal,
}
