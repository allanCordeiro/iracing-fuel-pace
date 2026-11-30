using FuelPace.App.Host;

namespace FuelPace.App.Tests.Fakes;

/// <summary>A wheel whose buttons the test presses: <see cref="Press"/> raises <see cref="Pressed"/> on the calling thread,
/// as the reader raises it on its own thread.</summary>
public sealed class FakeWheelButtons : IWheelButtons
{
    public int Starts, Stops;
    /// <summary>The reader failed to start (no DirectInput, say).</summary>
    public bool ThrowOnStart;

    public event Action<Guid, int>? Pressed;

    public bool HasSubscriber => Pressed is not null;

    public void Start()
    {
        Interlocked.Increment(ref Starts);
        if (ThrowOnStart) throw new InvalidOperationException("no DirectInput (fake)");
    }

    public void Stop() => Interlocked.Increment(ref Stops);

    /// <summary>The last devices the host said are bound.</summary>
    public volatile Guid[] Bound = [];

    public void SetBoundDevices(IReadOnlyCollection<Guid> devices) => Bound = [.. devices];

    public void Press(Guid device, int button) => Pressed?.Invoke(device, button);
}
