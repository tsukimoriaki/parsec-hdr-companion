using System.Runtime.Versioning;
using System.Text.Json;

[assembly: SupportedOSPlatform("windows10.0.19045")]

namespace ParsecHdrCompanion;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--ctl", var command, var report, ..])
            return Control(command, report, args.Length > 3 ? args[3] : null);
        if (args.Contains("--settings"))
            return SettingsApplication.Run();

        bool background = args.Contains("--background");
        try
        {
            // Keep the session lock shared with earlier versions so only one worker controls brightness.
            using var instance = new Mutex(true, @"Local\ParsecSdrCompanion", out var created);
            if (!created)
            {
                if (!background && !TryOpenExistingSettings())
                    NativeTray.Inform(AppText.Get(TextId.LegacyRunning));
                return 0;
            }

            using var worker = new CompanionWorker(Path.Combine(AppContext.BaseDirectory, "data"));
            using var tray = new NativeTray(worker);
            return tray.Run(showSettings: !background);
        }
        catch (Exception ex)
        {
            if (!background)
                NativeTray.Inform(ex.Message);
            return 1;
        }
    }

    private static bool TryOpenExistingSettings()
    {
        try { return WorkerChannel.Send(new("open"), 1000).GetAwaiter().GetResult().Error is null; }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException) { return false; }
    }

    private static int Control(string command, string report, string? path)
    {
        WorkerState state;
        try
        {
            var settings = path is null ? null
                : JsonSerializer.Deserialize(File.ReadAllText(path), CompanionJson.Default.CompanionSettings);
            state = WorkerChannel.Send(new(command, settings)).GetAwaiter().GetResult();
        }
        catch (Exception ex) { state = new WorkerState { Error = ex.Message }; }
        File.WriteAllText(report, JsonSerializer.Serialize(state, CompanionJson.Default.WorkerState));
        return state.Error is null ? 0 : 2;
    }
}
