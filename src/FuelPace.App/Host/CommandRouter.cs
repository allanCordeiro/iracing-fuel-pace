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
/// effect. Pure. Wave 0 skeleton: maps nothing (front C).
/// </summary>
public sealed class CommandRouter
{
    public CommandRouter(IReadOnlyDictionary<OverlayCommand, WheelBinding> bindings) { }

    public OverlayCommand FromHotkey(int hotkeyId) => OverlayCommand.None;

    public OverlayCommand FromWheel(Guid device, int button) => OverlayCommand.None;
}
