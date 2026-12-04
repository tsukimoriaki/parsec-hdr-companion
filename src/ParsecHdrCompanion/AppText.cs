using System.Globalization;

namespace ParsecHdrCompanion;

internal enum TextId
{
    AppTitle, SettingsTitle, Connecting, WaitingForWorker, Theme, SystemTheme, Light, Dark, Language,
    TargetDisplay, Refresh, ReadingLevel, CurrentLevel, ChooseHdrDisplay, LevelUnavailable, HdrOn, HdrOff,
    Presets, Percent, TheoreticalNits, OnConnect, OnDisconnect, RemotePercent, DisconnectPercent, FixedDisconnect,
    HostLog, LogPath, Browse, ChooseLog, LogFiles, Activity, Enable, Pause, Preview, StopPreview, Startup,
    OpenSettings, Exit, LegacyRunning, WaitingForRecovery, PreviewInProgress, Paused, WaitingForLog,
    Disconnecting, Guests, WaitingForConnection, SettingsReadFailed, RestoreReadFailed, StartupReadFailed,
    PreviewApplied, StartupOn, StartupOff, InvalidCommand, LogReadFailed, LastGuestLeft, GuestJoined,
    HostExited, RemoteApplied, ChangeFailed, RecoveryFailed, Enabled, ChangesLocked, InvalidPreset,
    LogLocked, MissingSettings, InvalidRestore, RestoreFirst, DisconnectApplied, Restored, Kept,
    TrayError, StartupPathTooLong, DisplayNumber, DisplayCount, DisplayList, DisplayChanging,
    ReadLevel, WriteLevel, TargetUnavailable, WrongReadback, WindowsError, InvalidMessage, MessageTooLong,
    WorkerExiting
}

internal static class AppText
{
    internal static int Language { get; set; }

    internal static int Normalize(int language) => language == 1 ? 1 : 0;

    internal static string Get(TextId id, params object[] arguments)
    {
        var (chinese, english) = id switch
        {
            TextId.AppTitle => ("Parsec HDR Companion", "Parsec HDR Companion"),
            TextId.SettingsTitle => ("亮度设置", "Brightness settings"),
            TextId.Connecting => ("连接后台中…", "Connecting to tray…"),
            TextId.WaitingForWorker => ("等待托盘后台", "Waiting for tray process"),
            TextId.Theme => ("界面主题", "Theme"),
            TextId.SystemTheme => ("跟随系统", "System"),
            TextId.Light => ("浅色", "Light"),
            TextId.Dark => ("深色", "Dark"),
            TextId.Language => ("界面语言", "Language"),
            TextId.TargetDisplay => ("目标显示器", "Target display"),
            TextId.Refresh => ("刷新", "Refresh"),
            TextId.ReadingLevel => ("正在读取 SDR 白电平", "Reading SDR white level"),
            TextId.CurrentLevel => ("当前 SDR 白电平  {0}% · {1}", "Current SDR white level  {0}% · {1}"),
            TextId.ChooseHdrDisplay => ("请选择要调节的 HDR 显示器", "Select an HDR display"),
            TextId.LevelUnavailable => ("当前无法读取 SDR 白电平", "SDR white level unavailable"),
            TextId.HdrOn => ("HDR 已开启", "HDR on"),
            TextId.HdrOff => ("HDR 未开启", "HDR off"),
            TextId.Presets => ("亮度预设", "Brightness presets"),
            TextId.Percent => ("百分比", "Percent"),
            TextId.TheoreticalNits => ("理论白电平", "Theoretical nits"),
            TextId.OnConnect => ("连接后", "On connect"),
            TextId.OnDisconnect => ("断开后", "On disconnect"),
            TextId.RemotePercent => ("连接后百分比（0 到 100）", "Connect preset (0 to 100 percent)"),
            TextId.DisconnectPercent => ("断开后百分比（0 到 100）", "Disconnect preset (0 to 100 percent)"),
            TextId.FixedDisconnect => ("断开时用固定亮度，否则恢复原值", "Use a fixed level on disconnect, otherwise restore"),
            TextId.HostLog => ("主机日志", "Host log"),
            TextId.LogPath => ("主机日志路径", "Host log path"),
            TextId.Browse => ("选择…", "Browse…"),
            TextId.ChooseLog => ("选择 Parsec 主机日志", "Choose the Parsec host log"),
            TextId.LogFiles => ("日志文件", "Log files"),
            TextId.Activity => ("活动记录", "Activity"),
            TextId.Enable => ("启用自动切换", "Enable switching"),
            TextId.Pause => ("暂停自动切换", "Pause switching"),
            TextId.Preview => ("预览 5 秒", "Preview for 5 s"),
            TextId.StopPreview => ("停止预览", "Stop preview"),
            TextId.Startup => ("登录后自动启动", "Start at sign-in"),
            TextId.OpenSettings => ("打开设置", "Open settings"),
            TextId.Exit => ("退出", "Exit"),
            TextId.LegacyRunning => ("旧版亮度助手仍在运行。请从旧版托盘菜单退出，再启动新版。",
                "An older version is still running. Exit it from the tray before starting this version."),
            TextId.WaitingForRecovery => ("等待恢复亮度", "Waiting to restore brightness"),
            TextId.PreviewInProgress => ("正在预览 · 5 秒后恢复", "Previewing · restores after 5 s"),
            TextId.Paused => ("自动切换已暂停", "Switching paused"),
            TextId.WaitingForLog => ("等待主机日志", "Waiting for host log"),
            TextId.Disconnecting => ("断开 · 等待恢复", "Disconnected · restoring shortly"),
            TextId.Guests => ("串流中 · 访客数 {0}", "Streaming · guests: {0}"),
            TextId.WaitingForConnection => ("等待 Parsec 连接", "Waiting for Parsec"),
            TextId.SettingsReadFailed => ("设置读取失败 · {0}", "Could not read settings · {0}"),
            TextId.RestoreReadFailed => ("恢复记录读取失败 · {0}", "Could not read recovery record · {0}"),
            TextId.StartupReadFailed => ("自启状态读取失败 · {0}", "Could not read sign-in startup state · {0}"),
            TextId.PreviewApplied => ("预览 · {0}", "Preview · {0}"),
            TextId.StartupOn => ("已开启登录时自启。", "Start at sign-in enabled."),
            TextId.StartupOff => ("已关闭登录时自启。", "Start at sign-in disabled."),
            TextId.InvalidCommand => ("无效命令。", "Invalid command."),
            TextId.LogReadFailed => ("主机日志读取失败 · {0}", "Could not read the host log · {0}"),
            TextId.LastGuestLeft => ("最后一位访客断开。", "Last guest disconnected."),
            TextId.GuestJoined => ("检测到访客连接。", "Guest connected."),
            TextId.HostExited => ("检测到 Parsec 主机进程退出。", "The Parsec host process exited."),
            TextId.RemoteApplied => ("串流亮度 · {0}", "Streaming brightness · {0}"),
            TextId.ChangeFailed => ("调节失败 · {0}", "Could not set brightness · {0}"),
            TextId.RecoveryFailed => ("等待恢复 · {0}", "Waiting to restore · {0}"),
            TextId.Enabled => ("已启用自动切换 · {0}", "Switching enabled · {0}"),
            TextId.ChangesLocked => ("请先结束预览或等待亮度恢复。", "Stop the preview or wait for brightness recovery."),
            TextId.InvalidPreset => ("亮度预设必须对应 0–100% 的整数百分比。", "Brightness presets must use whole percentages from 0 to 100."),
            TextId.LogLocked => ("请先暂停自动切换，再修改主机日志。", "Pause switching before changing the host log."),
            TextId.MissingSettings => ("缺少设置值。", "Missing settings."),
            TextId.InvalidRestore => ("亮度恢复记录无效，已暂停自动写入。", "Invalid recovery record. Automatic changes are paused."),
            TextId.RestoreFirst => ("请先完成上一次亮度恢复。", "Complete the previous brightness recovery first."),
            TextId.DisconnectApplied => ("{0} · 已应用断开预设 {1}", "{0} · Applied disconnect preset {1}"),
            TextId.Restored => ("{0} · 已恢复 {1}", "{0} · Restored {1}"),
            TextId.Kept => ("{0} · 保留当前 {1}", "{0} · Kept current level {1}"),
            TextId.TrayError => ("托盘操作失败 · {0}", "Tray action failed · {0}"),
            TextId.StartupPathTooLong => ("程序路径过长，请移到较短路径后再启用自启。",
                "The app path is too long. Move it to a shorter path before enabling sign-in startup."),
            TextId.DisplayNumber => ("显示器 {0}", "Display {0}"),
            TextId.DisplayCount => ("读取显示器数量", "Read display count"),
            TextId.DisplayList => ("枚举显示器", "List displays"),
            TextId.DisplayChanging => ("显示器配置正在变化，请重试。", "The display configuration is changing. Try again."),
            TextId.ReadLevel => ("读取 SDR 白电平", "Read SDR white level"),
            TextId.WriteLevel => ("写入 SDR 白电平", "Set SDR white level"),
            TextId.TargetUnavailable => ("目标显示器当前不可用或 HDR 未开启。", "The target display is unavailable or HDR is off."),
            TextId.WrongReadback => ("亮度读回为 {0}，预期 {1}。", "Brightness readback was {0}. Expected {1}."),
            TextId.WindowsError => ("{0}失败（Windows 错误 {1}）", "{0} failed (Windows error {1})"),
            TextId.InvalidMessage => ("无效的助手消息。", "Invalid companion message."),
            TextId.MessageTooLong => ("助手消息过长。", "Companion message is too long."),
            TextId.WorkerExiting => ("后台正在退出。", "Tray process is exiting."),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        string template = Language == 1 ? english : chinese;
        return arguments.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, arguments);
    }
}

internal readonly record struct ActivityMessage(TextId? Id, params object[] Arguments)
{
    public override string ToString() => Id is TextId id ? AppText.Get(id, Arguments) : (string)Arguments[0];
}
