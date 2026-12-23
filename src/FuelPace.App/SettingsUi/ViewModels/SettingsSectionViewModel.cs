using CommunityToolkit.Mvvm.ComponentModel;
using FuelPace.App.Host;
using FuelPace.App.Ipc;
using FuelPace.App.Settings;

namespace FuelPace.App.SettingsUi.ViewModels;

/// <summary>
/// One page of the Settings window that edits a slice of <see cref="AppSettings"/> (PRD v3.1 §8). Same rules as the overlay
/// page: nothing is written by the window; an edit goes to the Agent as <c>UpdateSettings</c> after a 300 ms debounce, built on
/// the latest settings the Agent confirmed, and settings that are not the echo of our own update replace the whole model.
/// </summary>
public abstract class SettingsSectionViewModel : ObservableObject
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    const int MaxRetries = 3;

    readonly AgentSender _sender;
    readonly ISynchronizationContext _ui;
    readonly IDelayScheduler _scheduler;
    readonly List<AppSettings> _inFlight = [];
    bool _hasSnapshot;
    IDisposable? _timer;
    int _retries;

    private protected SettingsSectionViewModel(AgentSender sender, ISynchronizationContext ui, IDelayScheduler scheduler)
    {
        _sender = Out = sender;
        _ui = ui;
        _scheduler = scheduler;
    }

    /// <summary>The latest settings the Agent confirmed.</summary>
    protected AppSettings Confirmed { get; private set; } = new();

    private protected AgentSender Out { get; }

    /// <summary>True while <see cref="Load"/> writes the fields: their change handlers must not count as an edit.</summary>
    protected bool Loading { get; private set; } = true;

    /// <summary>Puts the slice of <paramref name="s"/> this page shows into its fields.</summary>
    protected abstract void Load(AppSettings s);

    /// <summary>The fields on top of <paramref name="confirmed"/> (the other pages' slices stay as the Agent has them).</summary>
    protected abstract AppSettings Build(AppSettings confirmed);

    /// <summary>Fills the fields with the defaults; the derived constructor calls it last.</summary>
    protected void Initialize() => Reload(Confirmed);

    internal void Apply(AgentSnapshot s)
    {
        _hasSnapshot = true;
        ApplyRemote(s.Settings);
    }

    internal void OnSettingsApplied(SettingsApplied m) => ApplyRemote(m.Settings);

    /// <summary>The link is gone: nothing may be sent until a new snapshot says what the Agent has.</summary>
    internal virtual void OnDisconnected()
    {
        _hasSnapshot = false;
        _inFlight.Clear();
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>The Agent could not read the settings file: the update did not land, so it is sent again (a few times).</summary>
    /// <returns>True when the notice was about that.</returns>
    internal bool OnNotice(Notice n)
    {
        if (n.Text != AgentHost.SettingsUnreadableText) return false;
        bool hadUpdate = _inFlight.Count > 0; // not ours otherwise: nothing to send again
        _inFlight.Clear();
        if (hadUpdate && _retries < MaxRetries)
        {
            _retries++;
            Restart(RetryDelay);
        }
        return true;
    }

    void ApplyRemote(AppSettings s)
    {
        Confirmed = s;
        int i = _inFlight.IndexOf(s);
        if (i >= 0)
        {
            // Our own update coming back (updates answer in order): older ones are settled, newer ones still in flight.
            _inFlight.RemoveRange(0, i + 1);
            _retries = 0;
            return;
        }
        _inFlight.Clear();
        _retries = 0;
        _timer?.Dispose();
        _timer = null;
        Reload(s);
    }

    void Reload(AppSettings s)
    {
        Loading = true;
        try { Load(s); }
        finally { Loading = false; }
    }

    /// <summary>A field changed by the pilot.</summary>
    protected void Edited()
    {
        if (Loading) return;
        _retries = 0;
        Restart(Debounce);
    }

    void Restart(TimeSpan delay)
    {
        _timer?.Dispose();
        _timer = _scheduler.Schedule(delay, () => _ui.Post(Flush));
    }

    void Flush()
    {
        _timer = null;
        if (!_sender.IsConnected || !_hasSnapshot) return; // never build on a model the Agent did not give us
        var built = Build(Confirmed).Normalize();
        Reload(built); // a value the rules moved (amber above red) shows as the Agent will have it
        if (built == (_inFlight.Count > 0 ? _inFlight[^1] : Confirmed)) return;
        _inFlight.Add(built);
        _sender.Send(new UpdateSettings(built));
    }
}
