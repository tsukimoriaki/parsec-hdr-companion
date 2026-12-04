using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Win32;
using ParsecSdrCompanion;

namespace ParsecSdrAot;

internal sealed record CompanionSettings
{
    public string? DisplayPath { get; init; }
    public string? LogPath { get; init; }
    public int RemoteNits { get; init; } = 80;
    public int? DisconnectNits { get; init; }
    public bool UseDisconnectPreset { get; init; }
    public bool StartArmed { get; init; }
    public int Theme { get; init; }
    public int Language { get; init; }
}

internal sealed record RestoreRecord(string DisplayPath, uint Original, uint Applied, uint? PreviousApplied = null)
{
    internal bool Controls(uint current) => current == Applied || current == PreviousApplied;
}
internal sealed record ScreenState(string DevicePath, string Name, bool HdrActive, uint? WhiteLevel);
internal sealed record WorkerRequest(string Command, CompanionSettings? Settings = null, bool Enabled = false);

internal sealed record WorkerState
{
    public CompanionSettings Settings { get; init; } = new();
    public ScreenState[] Screens { get; init; } = [];
    public string Status { get; init; } = "";
    public string[] Activity { get; init; } = [];
    public int Guests { get; init; }
    public bool Armed { get; init; }
    public bool Preview { get; init; }
    public bool RecoveryPending { get; init; }
    public bool StartupEnabled { get; init; }
    public int WorkerId { get; init; }
    public int SettingsId { get; init; }
    public string? Error { get; init; }
}

[JsonSerializable(typeof(CompanionSettings))]
[JsonSerializable(typeof(RestoreRecord))]
[JsonSerializable(typeof(WorkerRequest))]
[JsonSerializable(typeof(WorkerState))]
internal sealed partial class CompanionJson : JsonSerializerContext;

internal sealed class DataStore(string directory)
{
    internal T? Read<T>(string name, JsonTypeInfo<T> type)
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(directory, name));
            return JsonSerializer.Deserialize(stream, type);
        }
        catch (FileNotFoundException) { return default; }
        catch (DirectoryNotFoundException) { return default; }
    }

    internal void Save<T>(string name, T value, JsonTypeInfo<T> type)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        string temporary = path + ".tmp";
        using (var stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, value, type);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    internal void Delete(string name) => File.Delete(Path.Combine(directory, name));
}

internal sealed class Brightness(DataStore store)
{
    private const string FileName = "restore.json";
    private RestoreRecord? pending;

    internal bool HasPending => pending is not null;
    internal bool NeedsTargetChange(string path) => pending is { } record &&
        !string.Equals(path, record.DisplayPath, StringComparison.OrdinalIgnoreCase);

    internal void Load()
    {
        pending = store.Read(FileName, CompanionJson.Default.RestoreRecord);
        if (pending is { } record && (string.IsNullOrEmpty(record.DisplayPath) ||
            record.Original == 0 || !ValidApplied(record.Applied) ||
            (record.PreviousApplied is uint previous && !ValidApplied(previous))))
            throw new InvalidDataException(AppText.Get(TextId.InvalidRestore));
    }

    private static bool ValidApplied(uint value) => value is >= 1000 and <= 6000 && value % 50 == 0;

    internal string Apply(string path, int nits)
    {
        if (NeedsTargetChange(path))
            throw new InvalidOperationException(AppText.Get(TextId.RestoreFirst));
        var target = NativeDisplay.FindHdr(path);
        uint current = NativeDisplay.Read(target);
        uint original = pending is { } previous && previous.Controls(current) ? previous.Original : current;
        uint applied = NativeDisplay.FromNits(nits);
        // Either level may be on the display if the process stops between recording and writing an update.
        uint? previousApplied = current != original && current != applied ? current : null;
        Record(new RestoreRecord(path, original, applied, previousApplied));
        if (current != applied)
            NativeDisplay.Write(target, applied);
        if (previousApplied.HasValue)
            Record(pending! with { PreviousApplied = null });
        return $"{target.Name} · {NativeDisplay.Format(current)} → {NativeDisplay.Format(applied)}";
    }

    private void Record(RestoreRecord record)
    {
        store.Save(FileName, record, CompanionJson.Default.RestoreRecord);
        pending = record;
    }

    internal ActivityMessage? Restore(int? presetNits = null)
    {
        if (pending is not { } record)
            return null;
        var display = NativeDisplay.FindHdr(record.DisplayPath);
        uint current = NativeDisplay.Read(display);
        ActivityMessage message;
        if (presetNits.HasValue)
        {
            uint desired = NativeDisplay.FromNits(presetNits.Value);
            if (current != desired)
                NativeDisplay.Write(display, desired);
            message = new(TextId.DisconnectApplied, display.Name, Levels.FormatPreset(presetNits.Value));
        }
        else if (record.Controls(current) && current != record.Original)
        {
            NativeDisplay.Write(display, record.Original);
            message = new(TextId.Restored, display.Name, NativeDisplay.Format(record.Original));
        }
        else
        {
            message = new(TextId.Kept, display.Name, NativeDisplay.Format(current));
        }
        store.Delete(FileName);
        pending = null;
        return message;
    }
}

internal static class Levels
{
    internal static int Percent(decimal nits) =>
        (int)Math.Round((Math.Clamp(nits, 80, 480) - 80) / 4, MidpointRounding.AwayFromZero);
    internal static int Nits(int percent) => NativeDisplay.PresetNits(Math.Clamp(percent, 0, 100));
    internal static string FormatPreset(int nits) => $"{Percent(nits)}% · {nits} nits";
}

internal static class LoginStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Entry = "ParsecSdrCompanion";
    private static string Command => $"\"{Environment.ProcessPath}\" --background";

    internal static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(Entry) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    internal static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            if (Command.Length > 260)
                throw new InvalidOperationException(AppText.Get(TextId.StartupPathTooLong));
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue(Entry, Command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (string.Equals(key?.GetValue(Entry) as string, Command, StringComparison.OrdinalIgnoreCase))
                key!.DeleteValue(Entry, throwOnMissingValue: false);
        }
    }
}
