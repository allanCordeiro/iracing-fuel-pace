using FuelPace.App.Host;

namespace FuelPace.App.Tests.Host;

public sealed class CommandRouterTests
{
    static readonly Guid Wheel = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");
    static readonly Guid ButtonBox = new("0a1b2c3d-0000-1111-2222-333344445555");

    static CommandRouter Router() => new(new Dictionary<OverlayCommand, WheelBinding>
    {
        [OverlayCommand.TogglePage] = new(Wheel, 7),
        [OverlayCommand.StintPlus] = new(Wheel, 12),
        [OverlayCommand.StintMinus] = new(Wheel, 13),
        [OverlayCommand.StintAuto] = new(ButtonBox, 0),
    });

    [Fact] // PRD v3.1 V31-9: a hotkey and its wheel button give the same command
    public void V31_9_hotkey_and_wheel_give_the_same_command()
    {
        var r = Router();
        Assert.Equal(OverlayCommand.TogglePage, r.FromHotkey(AgentHost.HotkeyTogglePage));
        Assert.Equal(OverlayCommand.StintPlus, r.FromHotkey(AgentHost.HotkeyStintPlus));
        Assert.Equal(OverlayCommand.StintMinus, r.FromHotkey(AgentHost.HotkeyStintMinus));
        Assert.Equal(OverlayCommand.StintAuto, r.FromHotkey(AgentHost.HotkeyStintAuto));
        Assert.Equal((4, 5, 6, 7), (AgentHost.HotkeyTogglePage, AgentHost.HotkeyStintPlus, AgentHost.HotkeyStintMinus,
            AgentHost.HotkeyStintAuto));

        Assert.Equal(r.FromHotkey(AgentHost.HotkeyTogglePage), r.FromWheel(Wheel, 7));
        Assert.Equal(r.FromHotkey(AgentHost.HotkeyStintPlus), r.FromWheel(Wheel, 12));
        Assert.Equal(r.FromHotkey(AgentHost.HotkeyStintMinus), r.FromWheel(Wheel, 13));
        Assert.Equal(r.FromHotkey(AgentHost.HotkeyStintAuto), r.FromWheel(ButtonBox, 0));
    }

    [Fact]
    public void Unknown_button_is_none()
    {
        var r = Router();
        Assert.Equal(OverlayCommand.None, r.FromWheel(Wheel, 0));          // a button nobody bound
        Assert.Equal(OverlayCommand.None, r.FromWheel(ButtonBox, 7));      // the right index on another device
        Assert.Equal(OverlayCommand.None, r.FromWheel(Guid.Empty, 7));
        Assert.Equal(OverlayCommand.None, r.FromWheel(Wheel, -1));

        // The v3 hotkeys are not overlay commands, nor any other id.
        Assert.Equal(OverlayCommand.None, r.FromHotkey(AgentHost.HotkeyToggleEdit));
        Assert.Equal(OverlayCommand.None, r.FromHotkey(AgentHost.HotkeyToggleVisible));
        Assert.Equal(OverlayCommand.None, r.FromHotkey(AgentHost.HotkeyDebugMark));
        Assert.Equal(OverlayCommand.None, r.FromHotkey(0));
        Assert.Equal(OverlayCommand.None, r.FromHotkey(8));

        // Without bindings every button is unknown; a binding to None is not a command.
        var empty = new CommandRouter(new Dictionary<OverlayCommand, WheelBinding>());
        Assert.Equal(OverlayCommand.None, empty.FromWheel(Wheel, 7));
        Assert.Equal(OverlayCommand.StintPlus, empty.FromHotkey(AgentHost.HotkeyStintPlus));
        var none = new CommandRouter(new Dictionary<OverlayCommand, WheelBinding> { [OverlayCommand.None] = new(Wheel, 1) });
        Assert.Equal(OverlayCommand.None, none.FromWheel(Wheel, 1));
    }

    [Fact] // the wheel thread calls FromWheel on every press: no allocation
    public void From_wheel_allocates_nothing()
    {
        var r = Router();
        r.FromWheel(Wheel, 12);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (int i = 0; i < 10_000; i++)
            if (r.FromWheel(Wheel, i & 15) != OverlayCommand.None) hits++;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1875, hits); // 7, 12 and 13 of every 16
    }
}
