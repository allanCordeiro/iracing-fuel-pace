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

    [Fact] // Review Focus 5: a device lost mid-race is dropped and opened again when it comes back; nothing escapes
    public void Unplugged_device_is_retried_without_throwing()
    {
        var (r, b, p) = Rig();
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(wheel);
        b.Plug(box);
        r.Step();

        // The wheel is unplugged: its reads fail, the box keeps working.
        wheel.Lost = true;
        b.Unplug(WheelId);
        r.Step();
        Assert.True(wheel.Disposed);
        box.Buttons[2] = true;
        r.Step();
        Assert.Equal([(BoxId, 2)], p.All);

        // Reads that throw, a failing open and a failing enumeration are survived too.
        box.Throws = true;
        r.Step();
        Assert.True(box.Disposed);
        b.OpenThrows = true;
        b.EnumerateThrows = true;
        for (int i = 0; i < 2 * WheelButtonReader.RescanSteps; i++) r.Step();
        b.EnumerateThrows = false;
        for (int i = 0; i < WheelButtonReader.RescanSteps; i++) r.Step();
        Assert.True(b.Opens > 0);
        b.OpenThrows = false;

        // Plugged back: the next scan opens it again and its presses count again.
        b.Plug(wheel);
        int opens = b.Opens;
        for (int i = 0; i < WheelButtonReader.RescanSteps; i++) r.Step();
        Assert.True(b.Opens > opens);
        Assert.False(wheel.Disposed);
        wheel.Buttons[9] = true;
        r.Step();
        Assert.Equal((WheelId, 9), p.All[^1]);
        Assert.Equal(1, p.All.Count(x => x == (WheelId, 9)));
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

    [Fact] // PRD v3.1 §7.2 / V31-9: no allocation in the loop, rescans included
    public void Reader_loop_allocates_nothing()
    {
        var (r, b, p) = Rig();
        p.All.Capacity = 100_000;
        var wheel = new FakeDevice(WheelId);
        var box = new FakeDevice(BoxId);
        b.Plug(wheel);
        b.Plug(box);
        for (int i = 0; i < 2 * WheelButtonReader.RescanSteps; i++) r.Step(); // warm up, a rescan included

        int steps = 10 * WheelButtonReader.RescanSteps, enumerations = b.Enumerations;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < steps; i++)
        {
            wheel.Buttons[i % 7] = (i & 1) == 0; // presses and releases all along
            box.Buttons[100] = (i & 2) == 0;
            r.Step();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(b.Enumerations - enumerations >= 9, "the measured steps include rescans");
        Assert.True(p.All.Count > steps / 2);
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
