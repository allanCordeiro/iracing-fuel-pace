using CommunityToolkit.Mvvm.ComponentModel;
using FuelPace.App.Settings;

namespace FuelPace.App.SettingsUi.ViewModels;

/// <summary>PRD v3.1 §8 "Provas com paradas": CFG-V31-01 (stops mode), 02 (automatic page 2), 04 (splash margin), 05 (tank
/// capacity) and 06 (BOX chip limits).</summary>
public sealed partial class StopsViewModel : SettingsSectionViewModel
{
    public const string Title = "Provas com paradas";
    public const string LimitsOrderWarning = "O âmbar precisa ser maior que o vermelho; o valor será ajustado.";

    internal StopsViewModel(AgentSender sender, ISynchronizationContext ui, IDelayScheduler scheduler) : base(sender, ui, scheduler) => Initialize();

    public string PageTitle => Title;

    // ---- CFG-V31-01
    /// <summary>True: stops mode turns itself on in a race with stops; false: off (the v3 behaviour).</summary>
    [ObservableProperty] public partial bool StopsAuto { get; set; } = true;
    public string StopsHelp => "Automático liga sozinho quando a prova precisa de paradas. Desligado mantém a tela da v3.";

    // ---- CFG-V31-02
    [ObservableProperty] public partial bool AutoPageOnPit { get; set; } = true;
    [ObservableProperty] public partial bool AutoPageOnCaution { get; set; } = true;

    // ---- CFG-V31-04
    /// <summary>0–5 laps.</summary>
    [ObservableProperty] public partial double SplashMarginLaps { get; set; } = 1;
    public string SplashMarginHelp => "Voltas de folga que o splash final deixa no tanque.";

    // ---- CFG-V31-05
    /// <summary>True: the tank capacity is the one typed in <see cref="TankManualL"/>; false: the session's (YAML).</summary>
    [ObservableProperty] public partial bool TankManual { get; set; }
    /// <summary>1–500 L.</summary>
    [ObservableProperty] public partial double TankManualL { get; set; } = StopsSettings.DefaultTankManualL;
    public bool TankManualEnabled => TankManual;
    public string TankHelp => "Automática lê a capacidade da sessão do iRacing. Use a manual se o carro não informar.";

    // ---- CFG-V31-06
    /// <summary>0.5–10 laps, above <see cref="BoxRedLaps"/>.</summary>
    [ObservableProperty] public partial double BoxAmberLaps { get; set; } = StopsSettings.DefaultBoxAmberLaps;
    [ObservableProperty] public partial double BoxRedLaps { get; set; } = StopsSettings.DefaultBoxRedLaps;
    [ObservableProperty] public partial string? LimitsWarning { get; private set; }
    public string BoxHelp => "O chip BOX fica âmbar a partir de N voltas da volta de box e vermelho a partir de M.";

    protected override void Load(AppSettings s)
    {
        var o = s.Stops;
        StopsAuto = o.Mode == StopsMode.Auto;
        AutoPageOnPit = o.AutoPageOnPit;
        AutoPageOnCaution = o.AutoPageOnCaution;
        SplashMarginLaps = o.SplashMarginLaps;
        TankManual = o.Tank == TankMode.Manual;
        TankManualL = o.TankManualL;
        BoxAmberLaps = o.BoxAmberLaps;
        BoxRedLaps = o.BoxRedLaps;
        UpdateLimitsWarning();
    }

    protected override AppSettings Build(AppSettings confirmed) => confirmed with
    {
        Stops = confirmed.Stops with
        {
            Mode = StopsAuto ? StopsMode.Auto : StopsMode.Off,
            AutoPageOnPit = AutoPageOnPit,
            AutoPageOnCaution = AutoPageOnCaution,
            SplashMarginLaps = SplashMarginLaps,
            Tank = TankManual ? TankMode.Manual : TankMode.Auto,
            TankManualL = TankManualL,
            BoxAmberLaps = BoxAmberLaps,
            BoxRedLaps = BoxRedLaps,
        },
    };

    partial void OnStopsAutoChanged(bool value) => Edited();
    partial void OnAutoPageOnPitChanged(bool value) => Edited();
    partial void OnAutoPageOnCautionChanged(bool value) => Edited();

    partial void OnTankManualChanged(bool value)
    {
        OnPropertyChanged(nameof(TankManualEnabled));
        Edited();
    }

    partial void OnSplashMarginLapsChanged(double value)
    {
        var c = OverlaySettings.Clamp(value, StopsSettings.MinSplashMargin, StopsSettings.MaxSplashMargin, 1);
        if (c != value) { SplashMarginLaps = c; return; }
        Edited();
    }

    partial void OnTankManualLChanged(double value)
    {
        var c = OverlaySettings.Clamp(value, StopsSettings.MinTankL, StopsSettings.MaxTankL, StopsSettings.DefaultTankManualL);
        if (c != value) { TankManualL = c; return; }
        Edited();
    }

    partial void OnBoxAmberLapsChanged(double value)
    {
        var c = OverlaySettings.Clamp(value, StopsSettings.MinBoxLaps, StopsSettings.MaxBoxLaps, StopsSettings.DefaultBoxAmberLaps);
        if (c != value) { BoxAmberLaps = c; return; }
        UpdateLimitsWarning();
        Edited();
    }

    partial void OnBoxRedLapsChanged(double value)
    {
        var c = OverlaySettings.Clamp(value, StopsSettings.MinBoxLaps, StopsSettings.MaxBoxLaps, StopsSettings.DefaultBoxRedLaps);
        if (c != value) { BoxRedLaps = c; return; }
        UpdateLimitsWarning();
        Edited();
    }

    void UpdateLimitsWarning() => LimitsWarning = BoxAmberLaps > BoxRedLaps ? null : LimitsOrderWarning;
}
