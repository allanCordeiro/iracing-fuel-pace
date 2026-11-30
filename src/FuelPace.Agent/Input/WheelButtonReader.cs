using System.Diagnostics;
using FuelPace.App.Host;
using FuelPace.Core.Diagnostics;
using SharpGen.Runtime;
using Vortice.DirectInput;

namespace FuelPace.Agent.Input;

/// <summary>The game controllers the reader sees (DirectInput; a fake in the tests). Used on the reader thread only.</summary>
internal interface IWheelBackend : IDisposable
{
    /// <summary>The instance GUIDs of the attached game controllers, at most <c>into.Length</c>. Called at each rescan
    /// (every <see cref="WheelButtonReader.RescanSteps"/> steps); DirectInput's enumeration allocates its list there.</summary>
    int Enumerate(Span<Guid> into);

    /// <summary>The device opened read-only, without exclusive access, or null when it cannot be opened now.</summary>
    IWheelDevice? Open(Guid instance);
}

/// <summary>An open controller.</summary>
internal interface IWheelDevice : IDisposable
{
    /// <summary>Its buttons now (true = down) into <paramref name="pressed"/>. False when the device is lost (unplugged):
    /// the reader drops it and opens it again once it is attached. Allocation-free.</summary>
    bool Read(Span<bool> pressed);
}

/// <summary>
/// PRD v3.1 §7.2 / DP6: the wheel's (and button boxes') buttons, read with DirectInput in
/// <c>Background | NonExclusive</c> mode (read-only: no effects, no exclusive access, nothing iRacing would notice) on a
/// thread of its own at most 60 times a second. <see cref="IWheelButtons.Pressed"/> fires on that thread on a released →
/// pressed edge, with the device instance GUID and the 0-based button index. The loop allocates nothing: the button
/// buffers are preallocated and swapped. Every <see cref="RescanSteps"/> steps the attached devices are listed again, so a
/// wheel unplugged mid-race is read again once it is back (Review Focus 5); a failure is logged, never thrown.
/// </summary>
public sealed class WheelButtonReader : IWheelButtons, IDisposable
{
    public const int MaxDevices = 16, MaxButtons = 128;

    /// <summary>About 5 s at 60 Hz: how often the attached devices are listed again.</summary>
    public const int RescanSteps = 300;

    private static readonly long PeriodTicks = Stopwatch.Frequency / 60;
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<IWheelBackend> _createBackend;
    private readonly Func<DiagLog> _log;
    private readonly Slot[] _slots = new Slot[MaxDevices];
    private readonly Guid[] _found = new Guid[MaxDevices];
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly Lock _gate = new();
    private IWheelBackend? _backend;
    private Thread? _thread;
    private long _steps;
    private bool _enumerateFailed;

    public event Action<Guid, int>? Pressed;

    /// <param name="hwnd">A top-level window of this process (the Agent's hidden message window), which DirectInput's
    /// cooperative level needs.</param>
    public WheelButtonReader(nint hwnd, Func<DiagLog>? log = null) : this(() => new DirectInputBackend(hwnd), log) { }

    internal WheelButtonReader(Func<IWheelBackend> backend, Func<DiagLog>? log = null)
    {
        _createBackend = backend;
        _log = log ?? (() => DiagLog.Null);
        for (int i = 0; i < _slots.Length; i++) _slots[i] = new Slot();
    }

    public void Start()
    {
        using (_gate.EnterScope())
        {
            if (_thread is not null) return;
            _thread = new Thread(Run) { Name = "FuelPace.Wheel", IsBackground = true, Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
    }

    public void Stop()
    {
        Thread? t;
        using (_gate.EnterScope()) t = _thread;
        _stop.Set();
        if (t is not null && t != Thread.CurrentThread && !t.Join(StopTimeout))
            _log().Text(DiagLevel.Warn, "input", "the wheel button reader did not stop in time");
    }

    public void Dispose() => Stop();

    private void Run()
    {
        try
        {
            Attach();
            long next = Stopwatch.GetTimestamp();
            while (!_stop.IsSet)
            {
                Step();
                next += PeriodTicks;
                long now = Stopwatch.GetTimestamp();
                if (next < now) next = now; // behind (a slow rescan): no burst to catch up
                int waitMs = (int)Math.Ceiling((next - now) * 1000.0 / Stopwatch.Frequency);
                if (_stop.Wait(Math.Max(1, waitMs))) break;
            }
        }
        catch (Exception e)
        {
            _log().Text(DiagLevel.Warn, "input", "wheel buttons unavailable");
            _log().Exception("input", e);
        }
        finally { Detach(); }
    }

    /// <summary>Creates the backend on the calling thread (the reader's; the tests call it directly).</summary>
    internal void Attach() => _backend = _createBackend();

    /// <summary>One pass: a rescan when due, then every open device read and its new presses raised.</summary>
    internal void Step()
    {
        var backend = _backend;
        if (backend is null) return;
        if (_steps++ % RescanSteps == 0) Rescan(backend);
        for (int i = 0; i < _slots.Length; i++)
        {
            var s = _slots[i];
            if (s.Device is null) continue;
            bool ok;
            try { ok = s.Device.Read(s.Now); }
            catch (Exception e)
            {
                _log().Exception("input", e);
                ok = false;
            }
            if (!ok)
            {
                Drop(s, "lost");
                continue;
            }
            if (s.Fresh) s.Fresh = false; // the first read is the baseline: a button held at open is not a press
            else
                for (int b = 0; b < MaxButtons; b++)
                    if (s.Now[b] && !s.Before[b]) Raise(s.Id, b);
            (s.Before, s.Now) = (s.Now, s.Before);
        }
    }

    private void Raise(Guid device, int button)
    {
        try { Pressed?.Invoke(device, button); }
        catch (Exception e) { _log().Exception("input", e); }
    }

    /// <summary>Opens each attached device not open yet. Devices that went away are dropped by their failing reads.</summary>
    private void Rescan(IWheelBackend backend)
    {
        int n;
        try
        {
            n = backend.Enumerate(_found);
            _enumerateFailed = false;
        }
        catch (Exception e)
        {
            if (!_enumerateFailed) _log().Exception("input", e); // once until it works again
            _enumerateFailed = true;
            return;
        }
        for (int f = 0; f < n; f++)
        {
            var id = _found[f];
            if (IsOpen(id)) continue;
            var free = FreeSlot();
            if (free is null) return;
            IWheelDevice? d;
            try { d = backend.Open(id); }
            catch (Exception e)
            {
                _log().Exception("input", e);
                d = null;
            }
            if (d is null) continue; // tried again at the next rescan
            free.Id = id;
            free.Device = d;
            free.Fresh = true;
            _log().Text(DiagLevel.Info, "input", "wheel device opened: " + id.ToString("D"));
        }
    }

    private bool IsOpen(Guid id)
    {
        foreach (var s in _slots)
            if (s.Device is not null && s.Id == id) return true;
        return false;
    }

    private Slot? FreeSlot()
    {
        foreach (var s in _slots)
            if (s.Device is null) return s;
        return null;
    }

    private void Drop(Slot s, string why)
    {
        var d = s.Device;
        s.Device = null;
        try { d?.Dispose(); }
        catch (Exception e) { _log().Exception("input", e); }
        _log().Text(DiagLevel.Info, "input", "wheel device " + why + ": " + s.Id.ToString("D"));
    }

    private void Detach()
    {
        foreach (var s in _slots)
            if (s.Device is not null) Drop(s, "closed");
        try { _backend?.Dispose(); }
        catch (Exception e) { _log().Exception("input", e); }
        _backend = null;
    }

    private sealed class Slot
    {
        public Guid Id;
        public IWheelDevice? Device;
        public bool Fresh;
        public bool[] Before = new bool[MaxButtons], Now = new bool[MaxButtons];
    }
}

/// <summary>DirectInput 8 through Vortice: game controllers only, data format "joystick", <c>Background | NonExclusive</c>.</summary>
internal sealed class DirectInputBackend(nint hwnd) : IWheelBackend
{
    private readonly IDirectInput8 _di = DInput.DirectInput8Create();

    public int Enumerate(Span<Guid> into)
    {
        int n = 0;
        foreach (var d in _di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly))
        {
            if (n == into.Length) break;
            into[n++] = d.InstanceGuid;
        }
        return n;
    }

    public IWheelDevice? Open(Guid instance)
    {
        IDirectInputDevice8? dev = null;
        try
        {
            dev = _di.CreateDevice(instance);
            dev.SetDataFormat<RawJoystickState>().CheckError();
            dev.SetCooperativeLevel(hwnd, CooperativeLevel.Background | CooperativeLevel.NonExclusive).CheckError();
            dev.Acquire(); // may fail now: the first read acquires again
            return new DirectInputDevice(dev);
        }
        catch (SharpGenException)
        {
            dev?.Dispose();
            return null;
        }
    }

    public void Dispose() => _di.Dispose();
}

/// <summary>One open controller. <see cref="Read"/> reuses one <see cref="JoystickState"/> (no allocation); a failing
/// acquire or state read means the device is lost.</summary>
internal sealed class DirectInputDevice(IDirectInputDevice8 dev) : IWheelDevice
{
    private JoystickState _state = new();

    public bool Read(Span<bool> pressed)
    {
        if (dev.Poll().Failure)
        {
            if (dev.Acquire().Failure) return false;
            dev.Poll();
        }
        try { dev.GetCurrentJoystickState(ref _state); }
        catch (SharpGenException) { return false; }
        var buttons = _state.Buttons;
        buttons.AsSpan(0, Math.Min(buttons.Length, pressed.Length)).CopyTo(pressed);
        return true;
    }

    public void Dispose()
    {
        try { dev.Unacquire(); }
        catch (SharpGenException) { }
        dev.Dispose();
    }
}
