using System.Text.Json.Serialization;
using FuelPace.App.Settings;

namespace FuelPace.App.Host;

/// <summary>PRD v3.1 §7.2: the overlay commands a hotkey or a wheel button can trigger.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<OverlayCommand>))]
public enum OverlayCommand : byte { None, TogglePage, StintPlus, StintMinus, StintAuto }

/// <summary>A learned wheel button: the DirectInput device instance GUID and the button index.</summary>
public readonly record struct WheelBinding(Guid Device, int Button);

/// <summary>
/// PRD v3.1 §7.2 / V31-9: maps a hotkey id or a wheel button to its <see cref="OverlayCommand"/>, so both produce the same
/// effect. Pure and immutable once built (the host builds a new one when the bindings change), so the wheel thread may call
/// <see cref="FromWheel"/> while the UI thread calls <see cref="FromHotkey"/>. Lookups allocate nothing.
/// </summary>
public sealed class CommandRouter
{
    private readonly Dictionary<WheelBinding, OverlayCommand> _wheel = [];

    /// <summary>A binding to <see cref="OverlayCommand.None"/> or to a value outside the enum is ignored; with two commands on
    /// the same button the first one seen wins (the Settings window keeps one command per button).</summary>
    public CommandRouter(IReadOnlyDictionary<OverlayCommand, WheelBinding> bindings)
    {
        foreach (var (command, binding) in bindings)
            if (command is > OverlayCommand.None and <= OverlayCommand.StintAuto) _wheel.TryAdd(binding, command);
    }

    public OverlayCommand FromHotkey(int hotkeyId) => hotkeyId switch
    {
        AgentHost.HotkeyTogglePage => OverlayCommand.TogglePage,
        AgentHost.HotkeyStintPlus => OverlayCommand.StintPlus,
        AgentHost.HotkeyStintMinus => OverlayCommand.StintMinus,
        AgentHost.HotkeyStintAuto => OverlayCommand.StintAuto,
        _ => OverlayCommand.None,
    };

    public OverlayCommand FromWheel(Guid device, int button) =>
        _wheel.TryGetValue(new WheelBinding(device, button), out var c) ? c : OverlayCommand.None;
}
