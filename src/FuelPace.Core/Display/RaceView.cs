using FuelPace.Core.Strategy;

namespace FuelPace.Core.Display;

/// <summary>PRD v3.1 §6.1: the L1 headline: "PARADAS P (P_exato)", "SEM PARADA · sobra x L", or nothing known.</summary>
public enum RaceHeadline : byte { None, Stops, NoStop }

/// <summary>
/// PRD v3.1 §6: everything page 2 (Prova) shows, already rounded as displayed, no strings. Value equality is the redraw
/// dirty flag, as for <see cref="GlanceView"/>. Conventions: a NaN float or a -1 integer is shown as "—".
/// </summary>
public record struct RaceView
{
    public RaceHeadline Headline;

    /// <summary>L1: P; P_exato rounded up to 0.1; "faltam {Need} L" rounded up; the spare liters with P = 0.</summary>
    public short Stops;
    public float StopsExact;
    public short NeedL;
    public float SpareL;

    /// <summary>L2 (§6.2): shown with P ≥ 1; ALVO_{P−1} (2 decimals), its percent of MÉD, ✓/✗, and the "vale a pena?"
    /// seconds (-1 = no data).</summary>
    public bool ShowMinusOne;
    public float MinusOneTarget;
    public sbyte MinusOnePct;
    public bool MinusOneFeasible;
    /// <summary>Feedback 2026-12-22 (D5): one stop less is the plan: L2 reads "META −1 PARADA".</summary>
    public bool MinusOneIsGoal;
    public short GainS, CostS;

    /// <summary>L3 (§6.3): the pit window in laps from now (-1 = "—") and the next fill.</summary>
    public short WindowOpensIn, WindowClosesIn;
    public bool WindowOpen;
    public NextFill Next;
    public short NextLiters;

    /// <summary>L4 (§6.4): the per-stint L/lap, oldest → newest; the newest is the current stint when <see cref="LastIsCurrent"/>.</summary>
    public float Stint0, Stint1, Stint2, Stint3;
    public byte StintCount;
    public bool LastIsCurrent;

    /// <summary>The learned pit loss in whole seconds ("PARADA +35 s" under the panel); ≤ 0 = not learned, not shown.</summary>
    public short PitLossS;

    /// <summary>The next stop predicted from the learned split ("PARADA ~+52 s · box 32 s"), whole seconds; ≤ 0 = none,
    /// and the tag falls back to <see cref="PitLossS"/>.</summary>
    public short NextStopS, NextBoxS;

    /// <summary>"~" on the numbers that depend on Lr (caution). The P2 pill is drawn by the RaceLayout whenever page 2 is on screen.</summary>
    public bool IsEstimate;

    /// <summary>Only <see cref="StatusPills.Window"/> and <see cref="StatusPills.PitCaution"/>: a caution switches to this page, so the
    /// "PIT? AMARELA" pill has to show here too, next to P2 (the same Stops pills as page 1).</summary>
    public StatusPills Pills;
}
