namespace FuelPace.App.Host;

/// <summary>PRD v3.1 §5 and §6: page 1 (Stint) or page 2 (Prova).</summary>
public enum OverlayPage : byte { Stint, Race }

/// <summary>
/// PRD v3.1 §7.1 / V31-8: which page is on screen. Manual toggles hold until the next automatic trigger (pit road in/out,
/// caution start / green), each of which can be turned off (CFG-V31-02). UI state, pure. Wave 0 skeleton: always page 1
/// (front C).
/// </summary>
public sealed class PageController
{
    public OverlayPage Page { get; private set; } = OverlayPage.Stint;

    public void Toggle() { }

    /// <summary>Called on every render with the latest <c>Stops.OnPitRoad</c> / <c>Stops.Caution</c> and the two CFG-V31-02 toggles.</summary>
    public void Observe(bool onPitRoad, bool caution, bool autoOnPit, bool autoOnCaution) { }
}
