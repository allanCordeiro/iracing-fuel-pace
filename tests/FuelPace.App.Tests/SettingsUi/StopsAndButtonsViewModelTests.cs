using FuelPace.App.Host;
using FuelPace.App.Ipc;
using FuelPace.App.Settings;
using FuelPace.App.SettingsUi.ViewModels;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Tests.SettingsUi;

/// <summary>PRD v3.1 §8 / §7.2: the "Provas com paradas" and "Botões" pages, over the fake Agent connection.</summary>
public class StopsAndButtonsViewModelTests
{
    static readonly Guid Wheel = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");
    static readonly Guid Pedals = new("11111111-2222-3333-4444-555555555555");

    static async Task<SettingsRig> Online(AppSettings? s = null)
    {
        var r = new SettingsRig();
        await r.ConnectAsync(SettingsRig.Snap(s));
        return r;
    }

    static AppSettings LastSent(SettingsRig r) => r.Conn.Of<UpdateSettings>()[^1].Settings;

    // ------------------------------------------------------------ Provas com paradas

    [Fact]
    public async Task Stops_page_shows_the_settings()
    {
        var r = await Online(new AppSettings
        {
            Stops = new StopsSettings
            {
                Mode = StopsMode.Off, AutoPageOnPit = false, AutoPageOnCaution = true, SplashMarginLaps = 2, Tank = TankMode.Manual,
                TankManualL = 80, BoxAmberLaps = 4, BoxRedLaps = 2,
            },
        });
        var v = r.Vm.Stops;
        Assert.False(v.StopsAuto);
        Assert.False(v.AutoPageOnPit);
        Assert.True(v.AutoPageOnCaution);
        Assert.Equal(2, v.SplashMarginLaps);
        Assert.True(v.TankManual);
        Assert.True(v.TankManualEnabled);
        Assert.Equal(80, v.TankManualL);
        Assert.Equal((4.0, 2.0), (v.BoxAmberLaps, v.BoxRedLaps));
        Assert.Null(v.LimitsWarning);
        Assert.Equal("Provas com paradas", v.PageTitle);
    }

    [Fact]
    public async Task A_stops_edit_is_sent_once_after_the_debounce_on_top_of_the_confirmed_settings()
    {
        var confirmed = new AppSettings { Overlay = new OverlaySettings { Scale = 1.4 } };
        var r = await Online(confirmed);
        var v = r.Vm.Stops;
        v.SplashMarginLaps = 2;
        v.AutoPageOnPit = false;
        v.StopsAuto = false;
        v.TankManual = true;
        v.TankManualL = 120;
        v.BoxAmberLaps = 5;
        v.BoxRedLaps = 2;
        Assert.Empty(r.Conn.Of<UpdateSettings>());
        Assert.Equal(StopsViewModel.Debounce, r.Sched.LastDelay);
        r.Sched.FireAll();

        var sent = Assert.Single(r.Conn.Of<UpdateSettings>()).Settings;
        Assert.Equal(1.4, sent.Overlay.Scale); // the other pages' settings stay as the Agent has them
        Assert.Equal(new StopsSettings
        {
            Mode = StopsMode.Off, AutoPageOnPit = false, AutoPageOnCaution = true, SplashMarginLaps = 2, Tank = TankMode.Manual,
            TankManualL = 120, BoxAmberLaps = 5, BoxRedLaps = 2,
        }, sent.Stops);
        Assert.Equal(new StopsConfig { Auto = false, SplashMarginLaps = 2, TankOverrideL = 120, BoxAmberLaps = 5, BoxRedLaps = 2 }, sent.ToStopsConfig());
    }

    [Fact]
    public async Task Stops_fields_are_clamped_as_typed()
    {
        var r = await Online();
        var v = r.Vm.Stops;
        v.SplashMarginLaps = 9;
        Assert.Equal(5, v.SplashMarginLaps);
        v.SplashMarginLaps = -1;
        Assert.Equal(0, v.SplashMarginLaps);
        v.TankManualL = 0;
        Assert.Equal(1, v.TankManualL);
        v.TankManualL = 5000;
        Assert.Equal(500, v.TankManualL);
        v.BoxAmberLaps = 99;
        Assert.Equal(10, v.BoxAmberLaps);
        v.BoxRedLaps = 0;
        Assert.Equal(0.5, v.BoxRedLaps);
        v.BoxRedLaps = double.NaN;
        Assert.Equal(1, v.BoxRedLaps);
    }

    [Fact]
    public async Task Amber_not_above_red_warns_and_the_fields_show_what_the_Agent_will_have()
    {
        var r = await Online();
        var v = r.Vm.Stops;
        v.BoxRedLaps = 4; // the amber is still 3
        Assert.Equal(StopsViewModel.LimitsOrderWarning, v.LimitsWarning);
        r.Sched.FireAll();
        var sent = LastSent(r).Stops;
        Assert.True(sent.BoxAmberLaps > sent.BoxRedLaps);
        Assert.Equal((4.5, 4.0), (sent.BoxAmberLaps, sent.BoxRedLaps));
        Assert.Equal((4.5, 4.0), (v.BoxAmberLaps, v.BoxRedLaps));
        Assert.Null(v.LimitsWarning);
    }

    [Fact]
    public async Task The_echo_of_our_own_update_keeps_the_fields_and_a_foreign_change_replaces_them()
    {
        var r = await Online();
        var v = r.Vm.Stops;
        v.SplashMarginLaps = 3;
        r.Sched.FireAll();
        var sent = LastSent(r);
        v.SplashMarginLaps = 4; // typed while the update is in flight
        r.Conn.Raise(new SettingsApplied(sent));
        Assert.Equal(4, v.SplashMarginLaps);

        // somebody else (the tray, a hand edit) changed the file: the page follows it and drops what was waiting
        r.Conn.Raise(new SettingsApplied(sent with { Stops = sent.Stops with { SplashMarginLaps = 0.5, Mode = StopsMode.Off } }));
        Assert.Equal(0.5, v.SplashMarginLaps);
        Assert.False(v.StopsAuto);
        Assert.Equal(0, r.Sched.Pending);
    }

    [Fact]
    public async Task Nothing_is_sent_before_the_first_snapshot_or_after_a_disconnect()
    {
        var r = new SettingsRig();
        await r.Vm.ConnectAsync(); // connected, but the Agent has not answered the hello yet
        r.Vm.Stops.SplashMarginLaps = 2;
        r.Sched.FireAll();
        Assert.Empty(r.Conn.Of<UpdateSettings>());

        r.Conn.Raise(new Snapshot(SettingsRig.Snap()));
        r.Vm.Stops.SplashMarginLaps = 3;
        r.Conn.Drop();
        r.Sched.FireAll();
        Assert.Empty(r.Conn.Of<UpdateSettings>());
    }

    [Fact]
    public async Task An_unreadable_settings_file_makes_the_page_send_again()
    {
        var r = await Online();
        r.Vm.Stops.SplashMarginLaps = 2;
        r.Sched.FireAll();
        Assert.Single(r.Conn.Of<UpdateSettings>());

        r.Conn.Raise(new Notice("warn", AgentHost.SettingsUnreadableText));
        Assert.Null(r.Vm.Message); // handled by the pages, not shown as a banner
        r.Sched.FireAll();
        Assert.Equal(2, r.Conn.Of<UpdateSettings>().Count);
    }

    // ------------------------------------------------------------ Botões

    [Fact]
    public async Task Buttons_page_has_the_four_commands_with_their_default_shortcuts_and_the_warning()
    {
        var r = await Online();
        var b = r.Vm.Buttons;
        Assert.Equal("Botões", b.PageTitle);
        Assert.Equal("Use botões que não estejam mapeados no iRacing.", b.Warning);
        Assert.Equal([OverlayCommand.TogglePage, OverlayCommand.StintPlus, OverlayCommand.StintMinus, OverlayCommand.StintAuto],
            b.Rows.Select(x => x.Command).ToArray());
        Assert.Equal(["Alternar página", "+1 volta no stint", "−1 volta no stint", "Voltar o X ao automático"], b.Rows.Select(x => x.Label).ToArray());
        Assert.Equal(["Ctrl+Shift+P", "Ctrl+Shift+Up", "Ctrl+Shift+Down", "Ctrl+Shift+0"], b.Rows.Select(x => x.Hotkey.Text).ToArray());
        Assert.All(b.Rows, x => Assert.Equal(("sem botão", false, null), (x.ButtonText, x.HasButton, x.StatusText)));
    }

    [Fact]
    public async Task A_saved_binding_shows_on_its_row()
    {
        var r = await Online(new AppSettings
        {
            WheelButtons = [new WheelBindingSettings { Command = OverlayCommand.StintPlus, Device = Wheel, Button = 3 }],
        });
        var row = r.Vm.Buttons.Rows[1];
        Assert.True(row.HasButton);
        Assert.Equal("Botão 4 · 6F1D2B61", row.ButtonText);
        Assert.False(r.Vm.Buttons.Rows[0].HasButton);
    }

    [Fact]
    public async Task Learning_sends_LearnButton_and_the_answer_is_saved()
    {
        var r = await Online();
        var row = r.Vm.Buttons.Rows[0];
        row.AprenderCommand.Execute(null);
        Assert.Equal(new LearnButton(OverlayCommand.TogglePage), Assert.Single(r.Conn.Of<LearnButton>()));
        Assert.True(row.IsWaiting);
        Assert.Equal("Aperte o botão no volante…", row.StatusText);

        r.Conn.Raise(new ButtonLearned(OverlayCommand.TogglePage, Wheel, 6));
        Assert.Equal((LearnState.Idle, "Botão 7 · 6F1D2B61", null), (row.State, row.ButtonText, row.StatusText));
        r.Sched.FireAll();
        var saved = Assert.Single(LastSent(r).WheelButtons);
        Assert.Equal((OverlayCommand.TogglePage, Wheel, 6), (saved.Command, saved.Device, saved.Button));
    }

    [Fact]
    public async Task Learning_times_out_with_a_message_and_can_be_retried()
    {
        var r = await Online();
        var row = r.Vm.Buttons.Rows[2];
        row.AprenderCommand.Execute(null);
        r.Conn.Raise(new ButtonLearnTimeout(OverlayCommand.StintMinus));
        Assert.Equal(LearnState.Timeout, row.State);
        Assert.Equal("Nenhum botão apertado em 10 s. Tente de novo.", row.StatusText);
        Assert.False(row.HasButton);
        Assert.Empty(r.Conn.Of<UpdateSettings>());

        row.AprenderCommand.Execute(null);
        Assert.True(row.IsWaiting);
        Assert.Equal(2, r.Conn.Of<LearnButton>().Count);
    }

    [Fact]
    public async Task Learning_offline_says_the_Agent_is_not_running()
    {
        var r = new SettingsRig();
        r.Conn.Reachable = false;
        await r.Vm.ConnectAsync();
        var row = r.Vm.Buttons.Rows[0];
        row.AprenderCommand.Execute(null);
        Assert.Equal(LearnState.Offline, row.State);
        Assert.Equal("Agent não está rodando", row.StatusText);
        Assert.Empty(r.Conn.Sent);
    }

    [Fact]
    public async Task A_disconnect_ends_the_wait_and_an_answer_nobody_asked_for_is_ignored()
    {
        var r = await Online();
        var row = r.Vm.Buttons.Rows[0];
        row.AprenderCommand.Execute(null);
        r.Conn.Drop();
        Assert.Equal(LearnState.Idle, row.State);

        r.Conn.Raise(new ButtonLearned(OverlayCommand.TogglePage, Wheel, 1)); // late
        Assert.False(row.HasButton);
        r.Sched.FireAll();
        Assert.Empty(r.Conn.Of<UpdateSettings>());
    }

    [Fact]
    public async Task Learning_another_command_stops_waiting_for_the_first()
    {
        var r = await Online();
        r.Vm.Buttons.Rows[0].AprenderCommand.Execute(null);
        r.Vm.Buttons.Rows[1].AprenderCommand.Execute(null);
        Assert.False(r.Vm.Buttons.Rows[0].IsWaiting);
        Assert.True(r.Vm.Buttons.Rows[1].IsWaiting);
        r.Conn.Raise(new ButtonLearned(OverlayCommand.TogglePage, Wheel, 1)); // for the one that is no longer waiting
        Assert.False(r.Vm.Buttons.Rows[0].HasButton);
    }

    [Fact]
    public async Task A_button_learned_for_a_second_command_moves_from_the_first()
    {
        var r = await Online(new AppSettings
        {
            WheelButtons = [new WheelBindingSettings { Command = OverlayCommand.TogglePage, Device = Wheel, Button = 2 }],
        });
        var (first, second) = (r.Vm.Buttons.Rows[0], r.Vm.Buttons.Rows[1]);
        second.AprenderCommand.Execute(null);
        r.Conn.Raise(new ButtonLearned(OverlayCommand.StintPlus, Wheel, 2));
        Assert.False(first.HasButton);
        Assert.True(second.HasButton);
        Assert.Equal("Este botão estava em «Alternar página» e foi movido para cá.", second.StatusText);
        r.Sched.FireAll();
        var saved = Assert.Single(LastSent(r).WheelButtons);
        Assert.Equal(OverlayCommand.StintPlus, saved.Command);
    }

    [Fact]
    public async Task Relearning_replaces_and_clearing_removes_the_binding()
    {
        var r = await Online(new AppSettings
        {
            WheelButtons =
            [
                new WheelBindingSettings { Command = OverlayCommand.StintAuto, Device = Wheel, Button = 1 },
                new WheelBindingSettings { Command = OverlayCommand.StintMinus, Device = Pedals, Button = 0 },
            ],
        });
        var auto = r.Vm.Buttons.Rows[3];
        auto.AprenderCommand.Execute(null);
        r.Conn.Raise(new ButtonLearned(OverlayCommand.StintAuto, Wheel, 5));
        r.Sched.FireAll();
        Assert.Equal(2, LastSent(r).WheelButtons.Count);
        Assert.Equal(5, LastSent(r).WheelButtons.Single(b => b.Command == OverlayCommand.StintAuto).Button);

        r.Vm.Buttons.Rows[2].LimparCommand.Execute(null);
        r.Sched.FireAll();
        Assert.Equal([OverlayCommand.StintAuto], LastSent(r).WheelButtons.Select(b => b.Command).ToArray());
        Assert.False(r.Vm.Buttons.Rows[2].HasButton);
    }

    [Fact]
    public async Task Hotkey_edits_are_sent_and_validated()
    {
        var r = await Online();
        var page = r.Vm.Buttons.Rows[0].Hotkey;
        page.Text = "Ctrl+Alt+P";
        r.Sched.FireAll();
        Assert.Equal("Ctrl+Alt+P", LastSent(r).Hotkeys.TogglePage);
        Assert.Equal(HotkeySettings.DefaultStintPlus, LastSent(r).Hotkeys.StintPlus);
        Assert.Null(page.Error);

        // invalid: red, and the confirmed value is kept
        page.Text = "Ctrl+Shift+Banana";
        Assert.Equal("Atalho inválido. Exemplo: Ctrl+Shift+P", page.Error);
        Assert.True(page.IsRed);
        r.Conn.Raise(new SettingsApplied(LastSent(r)));
        r.Sched.FireAll();
        Assert.Equal("Ctrl+Alt+P", LastSent(r).Hotkeys.TogglePage);
    }

    [Fact]
    public async Task A_shortcut_used_by_another_action_is_an_error_and_is_not_sent()
    {
        var r = await Online();
        var buttons = r.Vm.Buttons;
        buttons.Rows[1].Hotkey.Text = "Ctrl+Shift+P"; // the same as "alternar página"
        Assert.Equal("Este atalho já é usado por outra ação", buttons.Rows[1].Hotkey.Error);
        Assert.Equal("Este atalho já é usado por outra ação", buttons.Rows[0].Hotkey.Error);
        buttons.Rows[3].Hotkey.Text = "Ctrl+Shift+F"; // the overlay page's "travar / editar posição"
        Assert.Equal("Este atalho já é usado por outra ação", buttons.Rows[3].Hotkey.Error);
        r.Sched.FireAll();
        // every conflicting field keeps its confirmed value, so nothing differs from what the Agent has
        Assert.Empty(r.Conn.Of<UpdateSettings>());

        // a valid edit next to the conflicts is sent, and the conflicting fields still carry their confirmed values
        buttons.Rows[2].Hotkey.Text = "Ctrl+Alt+Down";
        r.Sched.FireAll();
        var h = LastSent(r).Hotkeys;
        Assert.Equal("Ctrl+Alt+Down", h.StintMinus);
        Assert.Equal((HotkeySettings.DefaultTogglePage, HotkeySettings.DefaultStintPlus, HotkeySettings.DefaultStintAuto),
            (h.TogglePage, h.StintPlus, h.StintAuto));
    }

    [Fact]
    public async Task Repeat_learn_click_while_waiting_sends_nothing()
    {
        var r = await Online();
        var row = r.Vm.Buttons.Rows[0];
        row.AprenderCommand.Execute(null);
        row.AprenderCommand.Execute(null);
        Assert.Single(r.Conn.Of<LearnButton>());
        Assert.True(row.IsWaiting);
    }

    [Fact]
    public async Task A_shortcut_the_Agent_could_not_register_shows_the_warning()
    {
        var r = new SettingsRig();
        await r.ConnectAsync(SettingsRig.Snap(failures: ["Ctrl+Shift+Up"]));
        Assert.Equal("Já em uso por outro programa", r.Vm.Buttons.Rows[1].Hotkey.Warning);
        Assert.Null(r.Vm.Buttons.Rows[0].Hotkey.Warning);
    }

    [Fact]
    public async Task The_new_messages_are_routed_to_the_buttons_page_by_the_window()
    {
        var r = await Online();
        r.Vm.Buttons.Rows[0].AprenderCommand.Execute(null);
        r.Conn.Raise(new ButtonLearnTimeout(OverlayCommand.TogglePage));
        Assert.Equal(LearnState.Timeout, r.Vm.Buttons.Rows[0].State);
        Assert.Null(r.Vm.Message);
    }
}
