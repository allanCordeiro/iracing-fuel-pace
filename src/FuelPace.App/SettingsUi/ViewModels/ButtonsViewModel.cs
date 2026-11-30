using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FuelPace.App.Host;
using FuelPace.App.Ipc;
using FuelPace.App.Settings;

namespace FuelPace.App.SettingsUi.ViewModels;

/// <summary>Where one command's "aprender botão" field is.</summary>
public enum LearnState { Idle, Waiting, Timeout, Offline }

/// <summary>One command of PRD v3.1 §7.2: its shortcut, its wheel button and the "aprender botão" field.</summary>
public sealed partial class CommandRowViewModel : ObservableObject
{
    public const string NoButtonText = "sem botão";
    public const string WaitingText = "Aperte o botão no volante…";
    public const string TimeoutText = "Nenhum botão apertado em 10 s. Tente de novo.";
    public const string OfflineText = "Agent não está rodando";

    readonly ButtonsViewModel _owner;

    internal CommandRowViewModel(ButtonsViewModel owner, OverlayCommand command, string label, HotkeyFieldViewModel hotkey)
    {
        _owner = owner;
        Command = command;
        Label = label;
        Hotkey = hotkey;
    }

    public OverlayCommand Command { get; }
    public string Label { get; }
    public HotkeyFieldViewModel Hotkey { get; }

    /// <summary>"Botão 4 · 6F1D2B61" (the number is the one the Windows game-controller panel shows, counted from 1) or "sem botão".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasButton), nameof(ButtonText), nameof(StatusText))]
    public partial WheelBindingSettings? Wheel { get; internal set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsWaiting))]
    public partial LearnState State { get; internal set; }

    /// <summary>A short note under the field (a button moved from another command).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? Note { get; internal set; }

    public bool HasButton => Wheel is not null;
    public bool IsWaiting => State == LearnState.Waiting;

    public string ButtonText => Wheel is { } b ? $"Botão {b.Button + 1} · {ShortDevice(b.Device)}" : NoButtonText;

    /// <summary>What the field says while learning, after a timeout, or after a button moved; null when there is nothing to say.</summary>
    public string? StatusText => State switch
    {
        LearnState.Waiting => WaitingText,
        LearnState.Timeout => TimeoutText,
        LearnState.Offline => OfflineText,
        _ => Note,
    };

    static string ShortDevice(Guid g) => g.ToString("N")[..8].ToUpperInvariant();

    [RelayCommand]
    void Aprender() => _owner.Learn(this);

    [RelayCommand]
    void Limpar() => _owner.Clear(this);
}

/// <summary>PRD v3.1 §7.2 and CFG-V31-03 "Botões": the four commands, each with an editable shortcut (the same
/// <see cref="HotkeyFieldViewModel"/> as the overlay page) and a wheel button the pilot teaches by pressing it. The Settings
/// window only sends <c>LearnButton</c>; the Agent reads the device and answers <c>ButtonLearned</c> or <c>ButtonLearnTimeout</c>.</summary>
public sealed partial class ButtonsViewModel : SettingsSectionViewModel
{
    public const string Title = "Botões";
    public const string MappedWarning = "Use botões que não estejam mapeados no iRacing.";
    public const string ShortcutsHelp = "clique e digite o atalho, ex.: Ctrl+Shift+P";

    readonly List<WheelBindingSettings> _bindings = [];
    IReadOnlyList<string> _failures = [];

    internal ButtonsViewModel(AgentSender sender, ISynchronizationContext ui, IDelayScheduler scheduler) : base(sender, ui, scheduler)
    {
        Rows =
        [
            Row(OverlayCommand.TogglePage, "Alternar página"),
            Row(OverlayCommand.StintPlus, "+1 volta no stint"),
            Row(OverlayCommand.StintMinus, "−1 volta no stint"),
            Row(OverlayCommand.StintAuto, "Voltar o X ao automático"),
        ];
        Initialize();
    }

    CommandRowViewModel Row(OverlayCommand c, string label) => new(this, c, label, new HotkeyFieldViewModel(label, OnHotkeyEdited));

    public string PageTitle => Title;
    public string Warning => MappedWarning;
    public IReadOnlyList<CommandRowViewModel> Rows { get; }

    // ------------------------------------------------------------ the Agent

    internal new void Apply(AgentSnapshot s)
    {
        _failures = s.HotkeyFailures;
        base.Apply(s);
        Revalidate();
    }

    internal override void OnDisconnected()
    {
        base.OnDisconnected();
        foreach (var r in Rows)
            if (r.State == LearnState.Waiting) r.State = LearnState.Idle; // the Agent that was listening is gone
    }

    internal void OnButtonLearned(ButtonLearned m)
    {
        var row = Rows.FirstOrDefault(r => r.Command == m.Command);
        if (row is not { State: LearnState.Waiting }) return; // late, or not ours
        string? note = null;
        foreach (var other in Rows)
        {
            if (other == row || other.Wheel is not { } b || b.Device != m.Device || b.Button != m.Button) continue;
            // One physical button, one command: it moves here.
            _bindings.RemoveAll(x => x.Command == other.Command);
            other.Wheel = null;
            note = $"Este botão estava em «{other.Label}» e foi movido para cá.";
        }
        _bindings.RemoveAll(x => x.Command == m.Command);
        var binding = new WheelBindingSettings { Command = m.Command, Device = m.Device, Button = m.Button };
        _bindings.Add(binding);
        row.Wheel = binding;
        row.Note = note;
        row.State = LearnState.Idle;
        Edited();
    }

    internal void OnButtonTimeout(ButtonLearnTimeout m)
    {
        var row = Rows.FirstOrDefault(r => r.Command == m.Command);
        if (row is { State: LearnState.Waiting }) row.State = LearnState.Timeout;
    }

    internal void Learn(CommandRowViewModel row)
    {
        if (row.State == LearnState.Waiting) return; // a second request would let the first one's timeout end this wait
        if (!Out.IsConnected)
        {
            row.State = LearnState.Offline;
            return;
        }
        foreach (var r in Rows)
            if (r != row && r.State == LearnState.Waiting) r.State = LearnState.Idle; // the Agent listens for one at a time
        row.Note = null;
        row.State = LearnState.Waiting;
        Out.Send(new LearnButton(row.Command));
    }

    internal void Clear(CommandRowViewModel row)
    {
        if (row.State == LearnState.Waiting) row.State = LearnState.Idle;
        row.Note = null;
        if (_bindings.RemoveAll(x => x.Command == row.Command) == 0) return;
        row.Wheel = null;
        Edited();
    }

    // ------------------------------------------------------------ settings

    HotkeyFieldViewModel Field(OverlayCommand c) => Rows.First(r => r.Command == c).Hotkey;

    protected override void Load(AppSettings s)
    {
        var h = s.Hotkeys;
        Field(OverlayCommand.TogglePage).Text = h.TogglePage;
        Field(OverlayCommand.StintPlus).Text = h.StintPlus;
        Field(OverlayCommand.StintMinus).Text = h.StintMinus;
        Field(OverlayCommand.StintAuto).Text = h.StintAuto;
        _bindings.Clear();
        foreach (var b in s.WheelButtons) _bindings.Add(b with { });
        foreach (var r in Rows)
            r.Wheel = _bindings.FirstOrDefault(b => b.Command == r.Command);
        Revalidate();
    }

    protected override AppSettings Build(AppSettings confirmed)
    {
        var h = confirmed.Hotkeys with
        {
            TogglePage = Usable(OverlayCommand.TogglePage) ?? confirmed.Hotkeys.TogglePage,
            StintPlus = Usable(OverlayCommand.StintPlus) ?? confirmed.Hotkeys.StintPlus,
            StintMinus = Usable(OverlayCommand.StintMinus) ?? confirmed.Hotkeys.StintMinus,
            StintAuto = Usable(OverlayCommand.StintAuto) ?? confirmed.Hotkeys.StintAuto,
        };
        return confirmed with { Hotkeys = h, WheelButtons = [.. _bindings.Select(b => b with { })] };
    }

    /// <summary>A shortcut that is invalid or repeated keeps its confirmed value.</summary>
    string? Usable(OverlayCommand c)
    {
        var f = Field(c);
        return f.Error is null && Hotkey.TryParse(f.Text, out var k) ? k.ToString() : null;
    }

    void OnHotkeyEdited()
    {
        if (Loading) return;
        Revalidate();
        Edited();
    }

    /// <summary>The four against each other and against the overlay page's three (the confirmed ones).</summary>
    void Revalidate()
    {
        var others = new List<Hotkey>();
        var h = Confirmed.Hotkeys;
        foreach (var text in new[] { h.ToggleEdit, h.ToggleVisible, h.DebugMark })
            if (Hotkey.TryParse(text, out var k)) others.Add(k);

        var fields = Rows.Select(r => r.Hotkey).ToArray();
        var keys = new Hotkey?[fields.Length];
        for (int i = 0; i < fields.Length; i++)
            keys[i] = Hotkey.TryParse(fields[i].Text, out var k) ? k : null;
        for (int i = 0; i < fields.Length; i++)
        {
            var f = fields[i];
            f.Error = keys[i] is not { } mine ? "Atalho inválido. Exemplo: Ctrl+Shift+P"
                : keys.Where((k, j) => j != i && k == mine).Any() || others.Contains(mine) ? "Este atalho já é usado por outra ação"
                : null;
            f.Warning = f.Error is null && keys[i] is { } key && _failures.Contains(key.ToString())
                ? "Já em uso por outro programa" : null;
        }
    }
}
