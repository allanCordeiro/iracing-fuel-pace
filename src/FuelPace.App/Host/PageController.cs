namespace FuelPace.App.Host;

/// <summary>PRD v3.1 §5 and §6: page 1 (Stint) or page 2 (Prova).</summary>
public enum OverlayPage : byte { Stint, Race }

/// <summary>
/// PRD v3.1 §7.1 / V31-8: which page is on screen. The automatic triggers are edges: pit road in → Race, out → Stint;
/// caution start → Race, green → Stint, each of which can be turned off (CFG-V31-02). A manual <see cref="Toggle"/> holds
/// until the next trigger. UI state, pure, allocation-free.
/// </summary>
public sealed class PageController
{
    private bool _onPitRoad, _caution;

    public OverlayPage Page { get; private set; } = OverlayPage.Stint;

    public void Toggle() => Page = Page == OverlayPage.Stint ? OverlayPage.Race : OverlayPage.Stint;

    /// <summary>
    /// Called on every render with the latest <c>Stops.OnPitRoad</c> / <c>Stops.Caution</c> (only while the driver is in the
    /// car) and the two CFG-V31-02 toggles. The edges are tracked with a rule turned off too: turning it on later is not an
    /// edge by itself. An edge back to page 1 waits for the other trigger: leaving pit road under a caution keeps page 2 until
    /// the green (Allan's decision), and the green on pit road keeps it until the exit. So the order of two edges on the same
    /// render does not matter.
    /// </summary>
    public void Observe(bool onPitRoad, bool caution, bool autoOnPit, bool autoOnCaution)
    {
        bool holdByPit = onPitRoad && autoOnPit, holdByCaution = caution && autoOnCaution;
        if (onPitRoad != _onPitRoad)
        {
            _onPitRoad = onPitRoad;
            if (autoOnPit) Page = onPitRoad || holdByCaution ? OverlayPage.Race : OverlayPage.Stint;
        }
        if (caution != _caution)
        {
            _caution = caution;
            if (autoOnCaution) Page = caution || holdByPit ? OverlayPage.Race : OverlayPage.Stint;
        }
    }
}
