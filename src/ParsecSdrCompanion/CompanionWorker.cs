using System.Diagnostics;
using ParsecSdrCompanion;

namespace ParsecSdrAot;

internal sealed class CompanionWorker : IDisposable
{
    private readonly DataStore store;
    private readonly Brightness brightness;
    private readonly SessionAutomation automation = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Queue<(string Time, ActivityMessage Message)> activity = new();
    private readonly HashSet<int> hostProcesses = [];
    private readonly int session;
    private ParsecTail tail;
    private ScreenState[] screens = [];
    private long refreshAt;
    private long nextProcessCheck;
    private long? previewUntil;
    private long nextRecovery = long.MaxValue;
    private int? retryPreset;
    private bool resumeAfterRecovery;
    private bool recoveryBlocked;
    private bool startupEnabled;
    private bool applyUpdatedSelection;
    private string? logError;
    private string? recoveryError;
    private CompanionSettings settings;

    internal CompanionWorker(string dataDirectory)
    {
        store = new DataStore(dataDirectory);
        brightness = new Brightness(store);
        using var process = Process.GetCurrentProcess();
        session = process.SessionId;
        try { settings = store.Read("settings.json", CompanionJson.Default.CompanionSettings) ?? new(); }
        catch (Exception ex) { settings = new(); Note(TextId.SettingsReadFailed, ex.Message); }
        settings = settings with
        {
            RemoteNits = NativeDisplay.IsPreset(settings.RemoteNits) ? settings.RemoteNits : 80,
            DisconnectNits = settings.DisconnectNits is int nits && NativeDisplay.IsPreset(nits) ? nits : null,
            LogPath = string.IsNullOrWhiteSpace(settings.LogPath) ? FindLog() : settings.LogPath,
            Theme = Math.Clamp(settings.Theme, 0, 2),
            Language = AppText.Normalize(settings.Language)
        };
        AppText.Language = settings.Language;
        tail = new ParsecTail(ResolveLog(settings.LogPath));
        try { brightness.Load(); }
        catch (Exception ex)
        {
            recoveryBlocked = true;
            recoveryError = ex.Message;
            Note(TextId.RestoreReadFailed, ex.Message);
        }
        try { startupEnabled = LoginStartup.IsEnabled(); }
        catch (Exception ex) { Note(TextId.StartupReadFailed, ex.Message); }
        resumeAfterRecovery = settings.StartArmed && !string.IsNullOrEmpty(settings.DisplayPath);
        Recover();
        Tick();
    }

    internal bool Armed { get; private set; }
    internal string Status =>
        recoveryError is not null ? AppText.Get(TextId.WaitingForRecovery) :
        previewUntil.HasValue ? AppText.Get(TextId.PreviewInProgress) :
        !Armed ? AppText.Get(TextId.Paused) :
        logError is not null || !tail.Available ? AppText.Get(TextId.WaitingForLog) :
        automation.RestoreAt.HasValue ? AppText.Get(TextId.Disconnecting) :
        automation.ActiveGuests > 0 ? AppText.Get(TextId.Guests, automation.ActiveGuests) :
        AppText.Get(TextId.WaitingForConnection);

    internal WorkerState Command(WorkerRequest request, int settingsProcess)
    {
        string? error = null;
        try
        {
            switch (request.Command)
            {
                case "status":
                    break;
                case "refresh":
                    refreshAt = 0;
                    break;
                case "save":
                    SaveSelection(RequireSettings(request), requireHdr: false, startArmed: Armed);
                    break;
                case "arm":
                    if (Armed)
                        break;
                    SaveSelection(RequireSettings(request), requireHdr: true, startArmed: true);
                    Arm();
                    break;
                case "pause":
                    Pause();
                    break;
                case "preview":
                    SaveSelection(RequireSettings(request), requireHdr: true, startArmed: false);
                    try
                    {
                        Note(TextId.PreviewApplied, brightness.Apply(settings.DisplayPath!, settings.RemoteNits));
                        previewUntil = clock.ElapsedMilliseconds + 5000;
                    }
                    catch
                    {
                        Recover();
                        throw;
                    }
                    break;
                case "theme":
                    SaveSettings(settings with { Theme = Math.Clamp(RequireSettings(request).Theme, 0, 2) });
                    break;
                case "language":
                    SaveSettings(settings with { Language = AppText.Normalize(RequireSettings(request).Language) });
                    AppText.Language = settings.Language;
                    refreshAt = 0;
                    break;
                case "startup":
                    LoginStartup.SetEnabled(request.Enabled);
                    startupEnabled = LoginStartup.IsEnabled();
                    Note(startupEnabled ? TextId.StartupOn : TextId.StartupOff);
                    break;
                default:
                    throw new InvalidOperationException(AppText.Get(TextId.InvalidCommand));
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Note(new ActivityMessage(null, error));
        }
        return Snapshot(settingsProcess, error);
    }

    private WorkerState Snapshot(int settingsProcess, string? error)
    {
        long now = clock.ElapsedMilliseconds;
        if (now >= refreshAt)
        {
            refreshAt = now + 2800;
            try
            {
                screens = [.. NativeDisplay.GetDisplays().Select(target =>
                {
                    uint? level = null;
                    if (target.HdrActive)
                    {
                        try { level = NativeDisplay.Read(target); }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                    return new ScreenState(target.DevicePath, target.Name, target.HdrActive, level);
                })];
            }
            catch (Exception ex)
            {
                screens = [];
                error ??= ex.Message;
            }
        }
        return new WorkerState
        {
            Settings = settings,
            Screens = screens,
            Status = Status,
            Activity = [.. activity.Select(entry => $"{entry.Time}  {entry.Message}")],
            Guests = automation.ActiveGuests,
            Armed = Armed,
            Preview = previewUntil.HasValue,
            RecoveryPending = brightness.HasPending || recoveryBlocked,
            StartupEnabled = startupEnabled,
            WorkerId = Environment.ProcessId,
            SettingsId = settingsProcess,
            Error = error
        };
    }

    internal void Tick()
    {
        long now = clock.ElapsedMilliseconds;
        bool hostExited = CheckHost(now);
        IReadOnlyList<GuestEvent> entries;
        try
        {
            entries = tail.Poll();
            logError = null;
        }
        catch (Exception ex)
        {
            if (logError != ex.Message)
                Note(TextId.LogReadFailed, ex.Message);
            logError = ex.Message;
            entries = [];
        }
        automation.Advance(entries, hostExited, Armed, now, (change, count) =>
        {
            if (change == GuestChange.Ended)
                Note(TextId.LastGuestLeft);
            else if (change == GuestChange.Started)
                Note(TextId.GuestJoined);
        }, ApplyRemote, () => Recover(settings.UseDisconnectPreset ? settings.DisconnectNits : null));

        if (previewUntil is long expires && now >= expires)
        {
            previewUntil = null;
            Recover();
        }
        if (now >= nextRecovery)
            Recover(retryPreset);

        if (applyUpdatedSelection && Armed && automation.ActiveGuests > 0 && recoveryError is null)
            ApplyRemote();
    }

    private bool CheckHost(long now)
    {
        if (now < nextProcessCheck)
            return false;
        nextProcessCheck = now + 1300;
        if (automation.ActiveGuests == 0)
        {
            hostProcesses.Clear();
            return false;
        }

        var seen = new HashSet<int>();
        try
        {
            foreach (var process in Process.GetProcessesByName("parsecd"))
            {
                using (process)
                {
                    try { if (process.SessionId == session) seen.Add(process.Id); }
                    catch (InvalidOperationException) { }
                }
            }
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
        bool exited = hostProcesses.Count > 0 && !hostProcesses.Overlaps(seen);
        hostProcesses.Clear();
        hostProcesses.UnionWith(seen);
        if (exited)
            Note(TextId.HostExited);
        return exited;
    }

    private bool ApplyRemote()
    {
        applyUpdatedSelection = false;
        if (recoveryBlocked)
            return false;
        if (recoveryError is not null || brightness.NeedsTargetChange(settings.DisplayPath!))
        {
            Recover();
            if (brightness.HasPending)
            {
                applyUpdatedSelection = true;
                return false;
            }
        }
        try
        {
            Note(TextId.RemoteApplied, brightness.Apply(settings.DisplayPath!, settings.RemoteNits));
            refreshAt = 0;
            return true;
        }
        catch (Exception ex)
        {
            Note(TextId.ChangeFailed, ex.Message);
            Recover();
            return false;
        }
    }

    private void Recover(int? preset = null)
    {
        if (recoveryBlocked)
            return;
        try
        {
            if (brightness.Restore(preset) is { } message)
            {
                Note(message);
                refreshAt = 0;
            }
            recoveryError = null;
            retryPreset = null;
            nextRecovery = long.MaxValue;
            if (resumeAfterRecovery)
                Arm();
        }
        catch (Exception ex)
        {
            if (recoveryError != ex.Message)
                Note(TextId.RecoveryFailed, ex.Message);
            recoveryError = ex.Message;
            retryPreset = preset;
            nextRecovery = clock.ElapsedMilliseconds + 4000;
        }
    }

    internal void Pause()
    {
        Armed = false;
        applyUpdatedSelection = false;
        previewUntil = null;
        resumeAfterRecovery = false;
        Recover();
        SaveSettings(settings with { StartArmed = false });
        Note(TextId.Paused);
    }

    private void Arm()
    {
        resumeAfterRecovery = false;
        Armed = true;
        automation.Arm();
        Note(TextId.Enabled, Levels.FormatPreset(settings.RemoteNits));
    }

    private void SaveSelection(CompanionSettings requested, bool requireHdr, bool startArmed)
    {
        if (previewUntil.HasValue || recoveryBlocked || (Armed ? !startArmed : brightness.HasPending))
            throw new InvalidOperationException(AppText.Get(TextId.ChangesLocked));
        if (!NativeDisplay.IsPreset(requested.RemoteNits) ||
            (requested.UseDisconnectPreset && requested.DisconnectNits is not int) ||
            (requested.DisconnectNits is int value && !NativeDisplay.IsPreset(value)))
            throw new InvalidOperationException(AppText.Get(TextId.InvalidPreset));
        bool displayChanged = !string.Equals(settings.DisplayPath, requested.DisplayPath, StringComparison.OrdinalIgnoreCase);
        if (requireHdr || (Armed && displayChanged))
        {
            if (string.IsNullOrEmpty(requested.DisplayPath))
                throw new InvalidOperationException(AppText.Get(TextId.ChooseHdrDisplay));
            NativeDisplay.FindHdr(requested.DisplayPath);
        }
        string path = ResolveLog(requested.LogPath);
        bool logChanged = !string.Equals(tail.Path, path, StringComparison.OrdinalIgnoreCase);
        if (Armed && logChanged)
            throw new InvalidOperationException(AppText.Get(TextId.LogLocked));
        bool remoteChanged = settings.RemoteNits != requested.RemoteNits;
        SaveSettings(requested with
        {
            LogPath = PortableLogPath(path),
            StartArmed = startArmed,
            Theme = settings.Theme,
            Language = settings.Language
        });
        if (Armed && (displayChanged || remoteChanged))
            applyUpdatedSelection = true;
        if (logChanged)
        {
            automation.Reset();
            hostProcesses.Clear();
            tail.Dispose();
            tail = new ParsecTail(path);
            Tick();
        }
    }

    private void SaveSettings(CompanionSettings value)
    {
        store.Save("settings.json", value, CompanionJson.Default.CompanionSettings);
        settings = value;
    }

    private static CompanionSettings RequireSettings(WorkerRequest request) => request.Settings ??
        throw new InvalidOperationException(AppText.Get(TextId.MissingSettings));

    private static string ResolveLog(string? path) => string.IsNullOrWhiteSpace(path)
        ? FindLog() : Path.GetFullPath(path, AppContext.BaseDirectory);

    private static string PortableLogPath(string path)
    {
        string relative = Path.GetRelativePath(AppContext.BaseDirectory, path);
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(@"..\", StringComparison.Ordinal)
            ? path : relative;
    }

    private static string FindLog()
    {
        var shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Parsec", "log.txt");
        var personal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Parsec", "log.txt");
        return File.Exists(personal) && File.GetLastWriteTimeUtc(personal) > File.GetLastWriteTimeUtc(shared) ? personal : shared;
    }

    internal void Note(TextId text, params object[] arguments) => Note(new ActivityMessage(text, arguments));

    private void Note(ActivityMessage message)
    {
        if (activity.Count >= 12)
            activity.Dequeue();
        activity.Enqueue((DateTime.Now.ToString("HH:mm:ss"), message));
    }

    public void Dispose()
    {
        resumeAfterRecovery = false;
        Recover();
        tail.Dispose();
    }
}
