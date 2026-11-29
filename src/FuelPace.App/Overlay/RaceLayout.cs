using FuelPace.Core.Display;

namespace FuelPace.App.Overlay;

/// <summary>
/// PRD v3.1 §6: lays page 2 (Prova) out as a <see cref="DrawList"/> from a <see cref="RaceView"/>: the same ~300 × 120 px
/// panel, fonts, palette and opacity as page 1, and the P2 pill. Zero allocation once warmed up. Wave 0 skeleton: an empty
/// list (front B).
/// </summary>
public static class RaceLayout
{
    public static void Build(in RaceView v, OverlayViewOptions o, ITextMeasurer m, DrawList dest) => dest.Clear();
}
