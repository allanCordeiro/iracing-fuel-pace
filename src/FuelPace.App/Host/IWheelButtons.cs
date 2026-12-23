namespace FuelPace.App.Host;

/// <summary>
/// PRD v3.1 §7.2 / DP6: the wheel's buttons, read without exclusive access on a thread of their own (at most 60 Hz, no
/// allocation in the loop). <see cref="Pressed"/> fires on that thread on a released → pressed edge, with the device
/// instance GUID and the button index.
/// </summary>
public interface IWheelButtons
{
    event Action<Guid, int>? Pressed;
    void Start();
    void Stop();

    /// <summary>The devices of the learned bindings (CFG-V31-03). While one of them is not open the reader looks for it on a
    /// slow timer, in case a device-change notification was missed. Any thread; rare (start, settings change).</summary>
    void SetBoundDevices(IReadOnlyCollection<Guid> devices);
}
