using FuelPace.Agent.Input;

namespace FuelPace.Windows.Tests.Input;

/// <summary>PRD v3.1 §7.2 / DP6 / V31-9: the wheel reader over a fake DirectInput (no real device on CI).</summary>
public sealed class WheelButtonReaderTests
{
    static readonly Guid WheelId = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");
    static readonly Guid BoxId = new("0a1b2c3d-0000-1111-2222-333344445555");

    /// <summary>A device whose buttons the test sets. <see cref="Lost"/>: reads fail (unplugged); <see cref="Throws"/>: they throw.</summary>
    sealed class FakeDevice(Guid id) : IWheelDevice
    {
        public readonly Guid Id = id;
        public readonly bool[] Buttons = new bool[WheelButtonReader.MaxButtons];
        public bool Lost, Throws, Disposed;
        public int Reads;

        public bool Read(Span<bool> pressed)
        {
            Reads++;
            if (Throws) throw new InvalidOperationException("device gone (fake)");
            if (Lost) return false;
            Buttons.AsSpan(0, pressed.Length).CopyTo(pressed);
            return true;
        }

        public void Dispose() => Disposed = true;
    }

    /// <summary>The attached devices; <see cref="Open"/> hands out the device for a GUID while it is plugged.</summary>
    sealed class FakeBackend : IWheelBackend
    {
        public readonly Dictionary<Guid, FakeDevice> Plugged = [];
        public readonly Guid[] Order = new Guid[8];
        public int Count, Enumerations, Opens;
        public bool OpenThrows, EnumerateThrows;

        public void Plug(FakeDevice d)
        {
            Plugged[d.Id] = d;
            Order[Count++] = d.Id;
        }

        public void Unplug(Guid id)
        {
            Plugged.Remove(id);
            int j = 0;
            for (int i = 0; i < Count; i++) if (Order[i] != id) Order[j++] = Order[i];
            Count = j;
        }

        public int Enumerate(Span<Guid> into)
        {
            Enumerations++;
            if (EnumerateThrows) throw new InvalidOperationException("enumeration failed (fake)");
            int n = Math.Min(Count, into.Length);
            Order.AsSpan(0, n).CopyTo(into);
            return n;
        }

        public IWheelDevice? Open(Guid instance)
        {
            Opens++;
            if (OpenThrows) throw new InvalidOperationException("open failed (fake)");
            if (!Plugged.TryGetValue(instance, out var d)) return null;
            d.Lost = d.Throws = d.Disposed = false;
            return d;
        }

        public void Dispose() { }
    }

    sealed class Presses
    {
        public readonly List<(Guid, int)> All = [];
        public void On(Guid d, int b) => All.Add((d, b));
    }

    static (WheelButtonReader R, FakeBackend B, Presses P) Rig()
    {
        var b = new FakeBackend();
        var r = new WheelButtonReader(() => b);
        var p = new Presses();
        r.Pressed += p.On;
        r.Attach();
        return (r, b, p);
    }

    [Fact] // DP6: an edge released → pressed fires once; holding or releasing does not
    public void A_press_fires_once_on_the_released_to_pressed_edge()
    {
        var (r, b, p) = Rig();
        var wheel = new FakeDevice(WheelId);
        wheel.Buttons[4] = true; // held before the reader saw the device: not a press
        b.Plug(wheel);
        r.Step(); // the first step scans
        r.Step();
        Assert.Empty(p.All);

        wheel.Buttons[4] = false;
        r.Step();
        wheel.Buttons[4] = true;
        wheel.Buttons[11] = true;
        r.Step();
        r.Step(); // still held
        wheel.Buttons[11] = false;
        r.Step();
        Assert.Equal([(WheelId, 4), (WheelId, 11)], p.All);
    }

    static void Steps(WheelButtonReader r, int n)
    {
        for (int i = 0; i < n; i++) r.Step();
    }

    [Fact] // Review Focus 5: a device lost mid-race is dropped and opened again when it comes back; nothing escapes
    public void Unplugged_device_is_retried_without_throwing()
    {
        var (r, b, p) = Rig();
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(wheel);
        b.Plug(box);
        r.SetBoundDevices([BoxId]); // the box is bound: while it is not open the fallback looks for it
        r.Step();

        // The wheel is unplugged: its reads fail, the box keeps working.
        wheel.Lost = true;
        b.Unplug(WheelId);
        r.DevicesChanged();
        r.Step();
        Assert.True(wheel.Disposed);
        box.Buttons[2] = true;
        r.Step();
        Assert.Equal([(BoxId, 2)], p.All);

        // Reads that throw, a failing enumeration and a failing open are survived, and retried on the slow timer.
        box.Throws = true;
        r.Step();
        Assert.True(box.Disposed);
        b.EnumerateThrows = true;
        r.DevicesChanged();
        int enumerations = b.Enumerations;
        Steps(r, 2 * WheelButtonReader.FallbackSteps);
        Assert.InRange(b.Enumerations - enumerations, 2, 3);
        b.EnumerateThrows = false;
        b.OpenThrows = true;
        int opens = b.Opens;
        Steps(r, 2 * WheelButtonReader.FallbackSteps);
        Assert.InRange(b.Opens - opens, 1, 3);
        b.OpenThrows = false;
        Steps(r, WheelButtonReader.FallbackSteps);
        box.Buttons[2] = false;
        r.Step();
        box.Buttons[2] = true;
        r.Step();
        Assert.Equal([(BoxId, 2), (BoxId, 2)], p.All);

        // Plugged back: the device-change notification opens it again and its presses count again.
        b.Plug(wheel);
        r.DevicesChanged();
        r.Step();
        Assert.False(wheel.Disposed);
        wheel.Buttons[9] = true;
        r.Step();
        Assert.Equal((WheelId, 9), p.All[^1]);
        Assert.Equal(1, p.All.Count(x => x == (WheelId, 9)));
    }

    [Fact] // fix round 1: DirectInput's enumeration allocates and probes every controller, so it runs at start and on a
           // device change only
    public void Devices_are_listed_at_start_and_on_device_change_only()
    {
        var (r, b, _) = Rig();
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(wheel);
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.Equal(1, b.Enumerations);

        b.Plug(box); // no notification: not seen
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.Equal(1, b.Enumerations);
        Assert.Equal(0, box.Reads);

        r.DevicesChanged();
        r.DevicesChanged(); // two notifications before the next step: one scan
        r.Step();
        Assert.Equal(2, b.Enumerations);
        Assert.Equal(1, box.Reads);
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.Equal(2, b.Enumerations);

        // An attached device nobody bound that cannot be opened is not probed again and again.
        b.OpenThrows = true;
        b.Plug(new FakeDevice(Guid.NewGuid()));
        r.DevicesChanged();
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.Equal(3, b.Enumerations);
    }

    [Fact] // fix round 1: the slow fallback runs only while a bound device is not open (a missed notification)
    public void A_missing_bound_device_is_looked_for_slowly()
    {
        var (r, b, p) = Rig();
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(box);
        r.SetBoundDevices([WheelId]);
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.InRange(b.Enumerations, 3, 4); // the start, then one per fallback period

        b.Plug(wheel); // plugged without a notification: found by the fallback
        Steps(r, WheelButtonReader.FallbackSteps);
        int enumerations = b.Enumerations;
        wheel.Buttons[1] = true;
        r.Step();
        Assert.Equal((WheelId, 1), p.All[^1]);
        Steps(r, 3 * WheelButtonReader.FallbackSteps); // open now: no more scans
        Assert.Equal(enumerations, b.Enumerations);

        r.SetBoundDevices([]); // a lost unbound device waits for the notification
        wheel.Lost = true;
        b.Unplug(WheelId);
        Steps(r, 3 * WheelButtonReader.FallbackSteps);
        Assert.Equal(enumerations, b.Enumerations);
    }

    [Fact] // a handler that throws does not stop the reader
    public void A_throwing_handler_does_not_stop_the_reader()
    {
        var b = new FakeBackend();
        var r = new WheelButtonReader(() => b);
        int calls = 0;
        r.Pressed += (_, _) => { calls++; throw new InvalidOperationException("handler (fake)"); };
        r.Attach();
        var wheel = new FakeDevice(WheelId);
        b.Plug(wheel);
        r.Step();
        wheel.Buttons[0] = true;
        r.Step();
        wheel.Buttons[1] = true;
        r.Step();
        Assert.Equal(2, calls);
    }

    [Fact] // PRD v3.1 §7.2 / V31-9: no allocation in the loop. The real DirectInput enumeration allocates its list, which
           // is why it runs only at start and on a device change; with the fake backend those rescans are measured too.
    public void Reader_loop_allocates_nothing()
    {
        var (r, b, p) = Rig();
        p.All.Capacity = 100_000;
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(wheel);
        b.Plug(box);
        r.SetBoundDevices([WheelId, BoxId]);
        r.DevicesChanged();
        Steps(r, 2 * WheelButtonReader.FallbackSteps); // a rescan included
        int steps = 10 * WheelButtonReader.FallbackSteps;
        Loop(r, wheel, box, steps); // warm up the same path, presses and their handler included (first calls jit)

        int enumerations = b.Enumerations, presses = p.All.Count;
        long before = GC.GetAllocatedBytesForCurrentThread();
        Loop(r, wheel, box, steps);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(6, b.Enumerations - enumerations); // the device-change rescans, and no other
        Assert.True(p.All.Count - presses > steps / 2);

        static void Loop(WheelButtonReader r, FakeDevice wheel, FakeDevice box, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                wheel.Buttons[i % 7] = (i & 1) == 0; // presses and releases all along
                box.Buttons[100] = (i & 2) == 0;
                if (i % 1000 == 0) r.DevicesChanged(); // a device-change rescan now and then (fake backend: allocation-free)
                r.Step();
            }
        }
    }

    [Fact] // DP6: its own thread, started and stopped; at most 60 Hz
    public void Runs_on_its_own_thread_at_most_60_hz_and_stops()
    {
        var b = new FakeBackend();
        var wheel = new FakeDevice(WheelId);
        b.Plug(wheel);
        int thread = -1;
        using var pressed = new ManualResetEventSlim();
        var r = new WheelButtonReader(() => b);
        r.Pressed += (_, _) =>
        {
            thread = Environment.CurrentManagedThreadId;
            pressed.Set();
        };
        r.Start();
        r.Start(); // once
        Thread.Sleep(200);
        wheel.Buttons[3] = true;
        Assert.True(pressed.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.NotEqual(Environment.CurrentManagedThreadId, thread);
        int reads = wheel.Reads;
        Thread.Sleep(1000);
        int perSecond = wheel.Reads - reads;
        Assert.InRange(perSecond, 10, 62);
        r.Stop();
        int after = wheel.Reads;
        Thread.Sleep(100);
        Assert.Equal(after, wheel.Reads);
        Assert.True(wheel.Disposed);
        r.Dispose();
    }
}
