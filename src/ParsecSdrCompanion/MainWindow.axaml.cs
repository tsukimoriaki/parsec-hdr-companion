using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ParsecSdrCompanion;
using System.Globalization;

namespace ParsecSdrAot;

public sealed partial class MainWindow : Window
{
    private readonly ComboBox theme;
    private readonly ComboBox language;
    private readonly ComboBox display;
    private readonly TextBlock level;
    private readonly TextBlock status;
    private readonly TextBox log;
    private readonly TextBox activity;
    private readonly Button refresh;
    private readonly Button browse;
    private readonly CheckBox fixedDisconnect;
    private readonly CheckBox startup;
    private readonly Button arm;
    private readonly Button preview;
    private readonly PresetRow remote;
    private readonly PresetRow disconnect;
    private readonly DispatcherTimer polling;
    private readonly DispatcherTimer saveDelay;
    private readonly SemaphoreSlim requests = new(1, 1);
    private WorkerState? state;
    private bool updating;
    private int editVersion;
    private int savedVersion;
    private bool closing;
    private int errors;
    private string? localError;
    private string? screenSignature;

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        theme = Get<ComboBox>("ThemeChoice");
        language = Get<ComboBox>("LanguageChoice");
        display = Get<ComboBox>("DisplayChoice");
        level = Get<TextBlock>("CurrentLevel");
        status = Get<TextBlock>("WatchStatus");
        log = Get<TextBox>("LogPath");
        activity = Get<TextBox>("Activity");
        refresh = Get<Button>("RefreshButton");
        browse = Get<Button>("BrowseButton");
        fixedDisconnect = Get<CheckBox>("FixedDisconnect");
        startup = Get<CheckBox>("Startup");
        arm = Get<Button>("ArmButton");
        preview = Get<Button>("PreviewButton");
        remote = new(Get<PercentTextBox>("RemotePercent"), Get<TextBlock>("RemoteNits"), Changed);
        disconnect = new(Get<PercentTextBox>("DisconnectPercent"), Get<TextBlock>("DisconnectNits"), Changed);
        ApplyLanguage(0);
        status.Text = AppText.Get(TextId.Connecting);

        polling = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        polling.Tick += async (_, _) =>
        {
            if (requests.CurrentCount > 0)
                await Send(new("status"));
        };
        saveDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        saveDelay.Tick += async (_, _) =>
        {
            saveDelay.Stop();
            await SaveIfDirty();
        };

        Opened += async (_, _) =>
        {
            await Send(new("refresh"));
            polling.Start();
        };
        Closing += OnClosing;
        Closed += (_, _) => { polling.Stop(); saveDelay.Stop(); };
        display.SelectionChanged += (_, _) =>
        {
            if (display.SelectedItem is DisplayChoiceItem)
                Changed();
            UpdateLevel();
        };
        theme.SelectionChanged += async (_, _) =>
        {
            if (updating || state is null || theme.SelectedIndex < 0)
                return;
            await Send(new("theme", state.Settings with { Theme = theme.SelectedIndex }));
        };
        language.SelectionChanged += async (_, _) =>
        {
            if (!updating && state is not null && language.SelectedIndex >= 0)
                await Send(new("language", state.Settings with { Language = language.SelectedIndex }));
        };
        fixedDisconnect.PropertyChanged += (_, args) =>
        {
            if (args.Property == ToggleButton.IsCheckedProperty)
            {
                Changed();
                UpdateControls();
            }
        };
        startup.PropertyChanged += async (_, args) =>
        {
            if (!updating && state is not null && args.Property == ToggleButton.IsCheckedProperty)
                await Send(new("startup", Enabled: startup.IsChecked == true));
        };
        browse.Click += async (_, _) => await PickLog();
        refresh.Click += async (_, _) => await Send(new("refresh"));
        arm.Click += async (_, _) =>
        {
            if (state is { Armed: true } or { Preview: true })
            {
                saveDelay.Stop();
                await Send(new("pause"));
                await SaveIfDirty();
            }
            else
                await SaveWith("arm");
        };
        preview.Click += async (_, _) => await SaveWith("preview");
        UpdateControls();
    }

    private T Get<T>(string name) where T : Control => this.FindControl<T>(name)
        ?? throw new InvalidOperationException($"Missing settings control {name}.");

    private async Task Send(WorkerRequest command, int? submittedVersion = null)
    {
        await requests.WaitAsync();
        try
        {
            var received = await WorkerChannel.Send(command);
            errors = 0;
            bool resetForm = received.Error is not null && submittedVersion == editVersion;
            if (submittedVersion is int version && (received.Error is null || resetForm))
                savedVersion = Math.Max(savedVersion, version);
            if (command.Command != "status" || received.Error is not null)
                localError = received.Error;
            UpdateState(received, resetForm);
        }
        catch (Exception ex)
        {
            status.Text = AppText.Get(TextId.WaitingForWorker);
            localError = ex.Message;
            UpdateActivity();
            if (++errors >= 4 && !closing)
            {
                closing = true;
                Close();
            }
        }
        finally { requests.Release(); }
    }

    private void UpdateState(WorkerState received, bool resetForm)
    {
        bool first = state is null;
        state = received;
        updating = true;
        try
        {
            bool languageChanged = received.Settings.Language != AppText.Language;
            language.SelectedIndex = received.Settings.Language;
            if (languageChanged)
                ApplyLanguage(received.Settings.Language);
            status.Text = received.Status;
            string signature = string.Join('|', received.Screens.Select(s => s.DevicePath + ":" + s.Name + ":" + s.HdrActive));
            if (screenSignature != signature || languageChanged || resetForm)
            {
                screenSignature = signature;
                string? selected = resetForm ? received.Settings.DisplayPath :
                    (display.SelectedItem as DisplayChoiceItem)?.Path ?? received.Settings.DisplayPath;
                var options = received.Screens.Select(screen => new DisplayChoiceItem(screen.DevicePath,
                    screen.Name + " · " + AppText.Get(screen.HdrActive ? TextId.HdrOn : TextId.HdrOff))).ToArray();
                display.ItemsSource = options;
                display.SelectedIndex = Array.FindIndex(options, item =>
                    string.Equals(item.Path, selected, StringComparison.OrdinalIgnoreCase));
                if (display.SelectedIndex < 0 && selected is null && received.Screens.Count(s => s.HdrActive) == 1)
                    display.SelectedIndex = Array.FindIndex(received.Screens, s => s.HdrActive);
            }
            if (first || resetForm)
            {
                remote.Set(received.Settings.RemoteNits);
                uint? detected = SelectedScreen()?.WhiteLevel;
                disconnect.Set(received.Settings.DisconnectNits ?? (detected is uint value ? Levels.Nits(Levels.Percent(value * 0.08m)) : 200));
                fixedDisconnect.IsChecked = received.Settings.UseDisconnectPreset;
                log.Text = received.Settings.LogPath;
            }
            if (first || theme.SelectedIndex != received.Settings.Theme)
            {
                theme.SelectedIndex = received.Settings.Theme;
                ApplyTheme(theme.SelectedIndex);
            }
            startup.IsChecked = received.StartupEnabled;
        }
        finally { updating = false; }

        UpdateLevel();
        UpdateActivity();
        UpdateControls();
    }

    private ScreenState? SelectedScreen() => state?.Screens.FirstOrDefault(screen =>
        (display.SelectedItem as DisplayChoiceItem)?.Path == screen.DevicePath);

    private void UpdateLevel()
    {
        var selected = SelectedScreen();
        level.Text = selected?.WhiteLevel is uint raw
            ? AppText.Get(TextId.CurrentLevel, Levels.Percent(raw * 0.08m), NativeDisplay.Format(raw))
            : AppText.Get(selected is null ? TextId.ChooseHdrDisplay : TextId.LevelUnavailable);
    }

    private void UpdateActivity()
    {
        var rows = state?.Activity ?? [];
        string content = string.Join(Environment.NewLine, rows.TakeLast(5));
        if (localError is not null && !content.EndsWith(localError, StringComparison.Ordinal))
            content += (content.Length == 0 ? "" : Environment.NewLine) + localError;
        if (activity.Text != content)
        {
            activity.Text = content;
            activity.CaretIndex = content.Length;
        }
    }

    private void UpdateControls()
    {
        bool active = state?.Armed == true;
        bool previewing = state?.Preview == true;
        bool editable = state is { Preview: false } && (active || !state.RecoveryPending);
        display.IsEnabled = fixedDisconnect.IsEnabled = editable;
        log.IsEnabled = browse.IsEnabled = editable && !active;
        theme.IsEnabled = language.IsEnabled = startup.IsEnabled = refresh.IsEnabled = state is not null;
        remote.Enable(editable);
        disconnect.Enable(editable);
        preview.IsEnabled = editable && !active;
        arm.IsEnabled = editable || previewing;
        arm.Classes.Set("accent", !active && !previewing);
        arm.Classes.Set("danger", active || previewing);
        arm.Content = AppText.Get(active ? TextId.Pause : previewing ? TextId.StopPreview : TextId.Enable);
    }

    private async Task PickLog()
    {
        var selection = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = AppText.Get(TextId.ChooseLog),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(AppText.Get(TextId.LogFiles)) { Patterns = ["*.txt", "*.log"] }, FilePickerFileTypes.All]
        });
        if (selection.FirstOrDefault()?.TryGetLocalPath() is { } path)
        {
            log.Text = path;
            Changed();
            await SaveIfDirty();
        }
    }

    private void Changed()
    {
        if (updating || state is null)
            return;
        editVersion++;
        saveDelay.Stop();
        saveDelay.Start();
    }

    private CompanionSettings FormSettings() => state!.Settings with
    {
        DisplayPath = (display.SelectedItem as DisplayChoiceItem)?.Path ?? state.Settings.DisplayPath,
        LogPath = log.Text,
        RemoteNits = remote.Nits,
        DisconnectNits = disconnect.Nits,
        UseDisconnectPreset = fixedDisconnect.IsChecked == true
    };

    private bool Dirty => editVersion != savedVersion;

    private Task SaveIfDirty() => Dirty && state is not null ? SaveWith("save") : Task.CompletedTask;

    private async Task SaveWith(string command)
    {
        if (state is null)
            return;
        saveDelay.Stop();
        await Send(new(command, FormSettings()), editVersion);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (closing || !Dirty)
            return;
        args.Cancel = true;
        closing = true;
        await SaveIfDirty();
        Close();
    }

    private static void ApplyTheme(int selection) => (Application.Current as App)?.ChangeTheme(selection);

    private void ApplyLanguage(int selection)
    {
        AppText.Language = AppText.Normalize(selection);
        foreach (TextId label in Enum.GetValues<TextId>())
            Resources[label.ToString()] = AppText.Get(label);

        int themeIndex = theme.SelectedIndex;
        theme.ItemsSource = new[]
        {
            AppText.Get(TextId.SystemTheme),
            AppText.Get(TextId.Light),
            AppText.Get(TextId.Dark)
        };
        theme.SelectedIndex = themeIndex;
    }

    private sealed record DisplayChoiceItem(string Path, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class PresetRow
    {
        private readonly PercentTextBox input;
        private readonly TextBlock readout;
        private int percent;

        internal PresetRow(PercentTextBox input, TextBlock readout, Action changed)
        {
            this.input = input;
            this.readout = readout;
            ShowPercent();
            input.TextChanging += (_, _) =>
            {
                if (!PercentTextBox.TryRead(input.Text, out int entered))
                {
                    readout.Text = "—";
                    return;
                }

                bool edited = entered != percent;
                percent = entered;
                ShowNits();
                if (edited)
                    changed();
            };
            input.LostFocus += (_, _) => ShowPercent();
        }

        internal int Nits => Levels.Nits(percent);

        internal void Set(int nits)
        {
            percent = Levels.Percent(nits);
            ShowPercent();
        }

        internal void Enable(bool enabled)
        {
            input.IsEnabled = enabled;
            readout.Opacity = enabled ? 1 : 0.65;
        }

        private void ShowPercent()
        {
            input.Text = percent.ToString(CultureInfo.InvariantCulture);
            ShowNits();
        }

        private void ShowNits() => readout.Text = $"{Nits} nits";
    }
}
