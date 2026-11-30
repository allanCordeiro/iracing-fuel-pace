using System.Text.Json;
using System.Text.Json.Serialization;
using FuelPace.App.Host;
using FuelPace.Core.Display;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Settings;

/// <summary>
/// camelCase string enums ("auto", "layered") for settings.json, read leniently: any case is accepted, and a value that is
/// not a name of <typeparamref name="T"/> (a typo, a number, another JSON type) reads as an undefined value that
/// <c>Normalize</c> replaces with the property's default. One bad value never makes the whole file corrupt (quarantined).
/// </summary>
public sealed class CamelCaseEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    /// <summary>Not a value of any enum here: <c>Normalize</c> turns it into the default.</summary>
    private static readonly T Undefined = (T)Enum.ToObject(typeof(T), -1);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString();
            // Names only: Enum.TryParse would also take "1" or "-5".
            if (text is { Length: > 0 } && !char.IsAsciiDigit(text[0]) && text[0] != '-' && text[0] != '+'
                && Enum.TryParse<T>(text, ignoreCase: true, out var v) && Enum.IsDefined(v))
                return v;
            return Undefined;
        }
        reader.Skip(); // a number, a bool, an object or an array: ignored, whole
        return Undefined;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
}

[JsonConverter(typeof(CamelCaseEnumConverter<RenderBackend>))]
public enum RenderBackend { Auto, Composition, Layered }

/// <summary>PRD v3 CFG-V3-03: the red decision block's complement, "pct" (−3%) or "seconds" (+0.9 s, needs a fuel-vs-time fit).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<RedComplement>))]
public enum RedComplement { Pct, Seconds }

/// <summary>PRD v3.1 CFG-V31-01: stops mode turns itself on ("auto") or never ("off": the v3 behaviour).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<StopsMode>))]
public enum StopsMode { Auto, Off }

/// <summary>PRD v3.1 CFG-V31-05: the tank capacity from the session YAML ("auto") or typed in ("manual").</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<TankMode>))]
public enum TankMode { Auto, Manual }

// Settings records use set (not init): the System.Text.Json source generator leaves init-only properties absent from the file at default(T) instead of their initializer.
public sealed record OverlaySettings
{
    public const double MinScale = 0.5, MaxScale = 2.5, MinContentOpacity = 0.3, MinDeltaBarScale = 0.05, MaxDeltaBarScale = 0.50;

    /// <summary>GDI device name of the monitor (e.g. <c>\\.\DISPLAY1</c>); null = primary.</summary>
    public string? MonitorDeviceName { get; set; }

    /// <summary>Physical pixels from the top-left corner of the monitor's work area.</summary>
    public int OffsetX { get; set; } = 40;
    public int OffsetY { get; set; } = 40;

    /// <summary>0.5–2.5.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>0–1.</summary>
    public double BackgroundOpacity { get; set; } = 0.6;

    /// <summary>0.3–1.</summary>
    public double ContentOpacity { get; set; } = 1.0;

    public bool ShowPaceLine { get; set; }
    public bool AutoHide { get; set; } = true;
    public RenderBackend RenderBackend { get; set; } = RenderBackend.Auto;

    // PRD v3 §7 (Onda 0 contract; front D adds the normalization, the schema 2 migration and the Settings UI).
    /// <summary>CFG-V3-01: the F2 delta bar.</summary>
    public bool ShowDeltaBar { get; set; } = true;

    /// <summary>CFG-V3-02: the bar's half-range S in L/lap, 0.05–0.50.</summary>
    public double DeltaBarScaleLpl { get; set; } = 0.20;

    /// <summary>CFG-V3-03.</summary>
    public RedComplement RedComplement { get; set; } = RedComplement.Pct;

    /// <summary>CFG-V3-04: MÉD in the F3 support row.</summary>
    public bool ShowAvgInSupport { get; set; } = true;

    internal OverlaySettings Normalize() => this with
    {
        Scale = Clamp(Scale, MinScale, MaxScale, 1.0),
        BackgroundOpacity = Clamp(BackgroundOpacity, 0, 1, 0.6),
        ContentOpacity = Clamp(ContentOpacity, MinContentOpacity, 1, 1.0),
        RenderBackend = Enum.IsDefined(RenderBackend) ? RenderBackend : RenderBackend.Auto,
        DeltaBarScaleLpl = Math.Round(Clamp(DeltaBarScaleLpl, MinDeltaBarScale, MaxDeltaBarScale, 0.20), 2),
        RedComplement = Enum.IsDefined(RedComplement) ? RedComplement : RedComplement.Pct,
    };

    internal static double Clamp(double v, double min, double max, double fallback)
        => double.IsNaN(v) ? fallback : Math.Min(max, Math.Max(min, v));
}

public sealed record HotkeySettings
{
    public const string DefaultToggleEdit = "Ctrl+Shift+F", DefaultToggleVisible = "Ctrl+Shift+H", DefaultDebugMark = "Ctrl+Shift+M";

    /// <summary>PRD v3.1 §7.2 (CFG-V31-03). The arrows need the key names front D adds to <see cref="Hotkey.TryParse"/>.</summary>
    public const string DefaultTogglePage = "Ctrl+Shift+P", DefaultStintPlus = "Ctrl+Shift+Up", DefaultStintMinus = "Ctrl+Shift+Down",
        DefaultStintAuto = "Ctrl+Shift+0";

    public string ToggleEdit { get; set; } = DefaultToggleEdit;
    public string ToggleVisible { get; set; } = DefaultToggleVisible;
    public string DebugMark { get; set; } = DefaultDebugMark;
    public string TogglePage { get; set; } = DefaultTogglePage;
    public string StintPlus { get; set; } = DefaultStintPlus;
    public string StintMinus { get; set; } = DefaultStintMinus;
    public string StintAuto { get; set; } = DefaultStintAuto;

    // A default the parser does not know yet ("Ctrl+Shift+Up") passes through unchanged: Valid falls back to the default text.
    internal HotkeySettings Normalize() => new()
    {
        ToggleEdit = Valid(ToggleEdit, DefaultToggleEdit),
        ToggleVisible = Valid(ToggleVisible, DefaultToggleVisible),
        DebugMark = Valid(DebugMark, DefaultDebugMark),
        TogglePage = Valid(TogglePage, DefaultTogglePage),
        StintPlus = Valid(StintPlus, DefaultStintPlus),
        StintMinus = Valid(StintMinus, DefaultStintMinus),
        StintAuto = Valid(StintAuto, DefaultStintAuto),
    };

    static string Valid(string? text, string fallback) => Hotkey.TryParse(text, out var k) ? k.ToString() : fallback;
}

public sealed record DebugSettings
{
    public bool Enabled { get; set; }
    public bool RecordTelemetry { get; set; } = true;
    public double MaxRecordingsGB { get; set; } = 2;
}

/// <summary>PRD v3.1 §8: the stops-mode settings (CFG-V31-01, 02, 04, 05, 06).</summary>
public sealed record StopsSettings
{
    public const double MinSplashMargin = 0, MaxSplashMargin = 5, MinTankL = 1, MaxTankL = 500, MinBoxLaps = 0.5, MaxBoxLaps = 10,
        DefaultTankManualL = 100, DefaultBoxAmberLaps = 3, DefaultBoxRedLaps = 1;

    /// <summary>CFG-V31-01.</summary>
    public StopsMode Mode { get; set; } = StopsMode.Auto;

    /// <summary>CFG-V31-02: page 2 on pit road / under caution.</summary>
    public bool AutoPageOnPit { get; set; } = true;
    public bool AutoPageOnCaution { get; set; } = true;

    /// <summary>CFG-V31-04: the final splash's margin, in laps.</summary>
    public double SplashMarginLaps { get; set; } = 1;

    /// <summary>CFG-V31-05: the tank capacity from the YAML or <see cref="TankManualL"/>.</summary>
    public TankMode Tank { get; set; } = TankMode.Auto;
    public double TankManualL { get; set; } = 100;

    /// <summary>CFG-V31-06: the BOX chip's amber and red limits, in laps.</summary>
    public double BoxAmberLaps { get; set; } = 3;
    public double BoxRedLaps { get; set; } = 1;

    /// <summary>Margin 0–5 laps, manual tank 1–500 L, BOX limits 0.5–10 laps with amber above red (the red limit stays and the
    /// amber moves up by half a lap; at the top of the range the red moves down instead). A value that is not a number or an
    /// enum that is not a name falls back to the default.</summary>
    internal StopsSettings Normalize()
    {
        double amber = OverlaySettings.Clamp(BoxAmberLaps, MinBoxLaps, MaxBoxLaps, DefaultBoxAmberLaps);
        double red = OverlaySettings.Clamp(BoxRedLaps, MinBoxLaps, MaxBoxLaps, DefaultBoxRedLaps);
        if (amber <= red)
        {
            amber = Math.Min(MaxBoxLaps, red + 0.5);
            red = Math.Min(red, amber - 0.5);
        }
        return this with
        {
            Mode = Enum.IsDefined(Mode) ? Mode : StopsMode.Auto,
            Tank = Enum.IsDefined(Tank) ? Tank : TankMode.Auto,
            SplashMarginLaps = OverlaySettings.Clamp(SplashMarginLaps, MinSplashMargin, MaxSplashMargin, 1),
            TankManualL = OverlaySettings.Clamp(TankManualL, MinTankL, MaxTankL, DefaultTankManualL),
            BoxAmberLaps = amber,
            BoxRedLaps = red,
        };
    }
}

/// <summary>PRD v3.1 CFG-V31-03: a wheel button learned for a command (DirectInput device instance GUID, button index).</summary>
public sealed record WheelBindingSettings
{
    public OverlayCommand Command { get; set; }
    public Guid Device { get; set; }
    public int Button { get; set; }
}

public sealed record AppSettings
{
    /// <summary>2 since v3 (the delta bar, red complement and MÉD settings; the insight line is gone); 3 since v3.1 (stops
    /// mode, the page and stint commands, the wheel buttons).</summary>
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public OverlaySettings Overlay { get; set; } = new();

    [JsonConverter(typeof(StrategyConfigJsonConverter))]
    public StrategyConfig Strategy { get; set; } = new();

    public HotkeySettings Hotkeys { get; set; } = new();
    public DebugSettings Debug { get; set; } = new();
    public bool StartWithWindows { get; set; }

    /// <summary>PRD v3.1 §8.</summary>
    public StopsSettings Stops { get; set; } = new();

    /// <summary>PRD v3.1 CFG-V31-03: at most one binding per command (front D enforces it).</summary>
    public List<WheelBindingSettings> WheelButtons { get; set; } = [];

    // Value equality like the other settings records (the host compares settings, the tests compare loads): a List would
    // compare by reference, so the bindings compare item by item. A new property must be added here too.
    public bool Equals(AppSettings? other) =>
        other is not null && (ReferenceEquals(this, other) || (SchemaVersion == other.SchemaVersion && Overlay == other.Overlay
            && Strategy == other.Strategy && Hotkeys == other.Hotkeys && Debug == other.Debug && StartWithWindows == other.StartWithWindows
            && Stops == other.Stops && SameBindings(WheelButtons, other.WheelButtons)));

    public override int GetHashCode() => HashCode.Combine(SchemaVersion, Overlay, Strategy, Hotkeys, Debug, StartWithWindows, Stops,
        WheelButtons?.Count ?? -1);

    static bool SameBindings(List<WheelBindingSettings>? a, List<WheelBindingSettings>? b) =>
        ReferenceEquals(a, b) || (a is not null && b is not null && a.SequenceEqual(b));

    /// <summary>PRD v3 §8.4: the display settings of the v3 view. The reserve is the strategy's, so "dá N v" and the folga /
    /// faltam numbers use the same one as the engine.</summary>
    public GlanceConfig ToGlanceConfig() => new(Strategy.ReserveL, Overlay.DeltaBarScaleLpl, Overlay.RedComplement == RedComplement.Seconds,
        Overlay.ShowDeltaBar, Overlay.ShowAvgInSupport, Stops.BoxAmberLaps, Stops.BoxRedLaps);

    /// <summary>PRD v3.1 §8: what the strategy thread needs of the stops settings. A manual tank only counts in
    /// <see cref="TankMode.Manual"/>.</summary>
    public StopsConfig ToStopsConfig() => new()
    {
        Auto = Stops.Mode == StopsMode.Auto,
        SplashMarginLaps = Stops.SplashMarginLaps,
        TankOverrideL = Stops.Tank == TankMode.Manual ? Stops.TankManualL : double.NaN,
        BoxAmberLaps = Stops.BoxAmberLaps,
        BoxRedLaps = Stops.BoxRedLaps,
    };

    /// <summary>Clamps every range and replaces unparsable hotkeys with the defaults. Tolerates nulls from a hand-edited file.</summary>
    public AppSettings Normalize() => this with
    {
        Overlay = (Overlay ?? new()).Normalize(),
        Strategy = StrategyDto.From(Strategy ?? new()).ToConfig(),
        Hotkeys = (Hotkeys ?? new()).Normalize(),
        Debug = NormalizeDebug(Debug ?? new()),
        Stops = (Stops ?? new()).Normalize(),
        WheelButtons = NormalizeBindings(WheelButtons),
    };

    /// <summary>Copies the items (no aliasing with the previous settings), drops a binding that cannot work (no command, a
    /// command that is not one, no device, a negative button) and keeps one per command: the later one, the one learned last.</summary>
    static List<WheelBindingSettings> NormalizeBindings(List<WheelBindingSettings>? list)
    {
        var result = new List<WheelBindingSettings>();
        if (list is null) return result;
        foreach (var b in list)
        {
            if (b is null || b.Command == OverlayCommand.None || !Enum.IsDefined(b.Command) || b.Device == Guid.Empty || b.Button < 0) continue;
            result.RemoveAll(x => x.Command == b.Command);
            result.Add(b with { });
        }
        return result;
    }

    static DebugSettings NormalizeDebug(DebugSettings d) => d with { MaxRecordingsGB = OverlaySettings.Clamp(d.MaxRecordingsGB, 0.1, 100, 2) };
}

/// <summary>Plain mirror of <see cref="StrategyConfig"/> whose setters do not validate, so an out-of-range value in a hand-edited file is clamped instead of throwing.</summary>
internal sealed class StrategyDto
{
    public double ReserveL { get; set; } = 0.5;
    public int MeanWindow { get; set; } = 5;
    public double MaxSavingFraction { get; set; } = 0.06;
    public double ExtraLaps { get; set; }
    [JsonConverter(typeof(CamelCaseEnumConverter<LapsMode>))]
    public LapsMode Mode { get; set; } = LapsMode.Auto;
    public int StintLaps { get; set; } = 25;
    public bool PracticeLapsFromTime { get; set; } = true;

    public static StrategyDto From(StrategyConfig c) => new()
    {
        ReserveL = c.ReserveL, MeanWindow = c.MeanWindow, MaxSavingFraction = c.MaxSavingFraction, ExtraLaps = c.ExtraLaps,
        Mode = c.Mode, StintLaps = c.StintLaps, PracticeLapsFromTime = c.PracticeLapsFromTime,
    };

    public StrategyConfig ToConfig() => new()
    {
        ReserveL = OverlaySettings.Clamp(ReserveL, 0, 20, 0.5),
        MeanWindow = Math.Clamp(MeanWindow, StrategyConfig.MinMeanWindow, StrategyConfig.MaxMeanWindow),
        MaxSavingFraction = OverlaySettings.Clamp(MaxSavingFraction, 0, 0.5, 0.06),
        ExtraLaps = OverlaySettings.Clamp(ExtraLaps, 0, 10, 0),
        Mode = Enum.IsDefined(Mode) ? Mode : LapsMode.Auto,
        StintLaps = Math.Clamp(StintLaps, 1, 500),
        PracticeLapsFromTime = PracticeLapsFromTime,
    };
}

internal sealed class StrategyConfigJsonConverter : JsonConverter<StrategyConfig>
{
    public override StrategyConfig Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => (JsonSerializer.Deserialize(ref reader, AppSettingsJsonContext.Default.StrategyDto) ?? new StrategyDto()).ToConfig();

    public override void Write(Utf8JsonWriter writer, StrategyConfig value, JsonSerializerOptions options)
        => JsonSerializer.Serialize(writer, StrategyDto.From(value), AppSettingsJsonContext.Default.StrategyDto);
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = false, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(StrategyDto))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
