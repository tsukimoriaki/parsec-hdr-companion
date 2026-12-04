using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ParsecHdrCompanion;

// The worker only creates a hidden Win32 message window. Avalonia starts in the settings process.
internal sealed class NativeTray(CompanionWorker worker) : IDisposable
{
    private const string ClassName = "ParsecHdrCompanion.Worker";
    private const uint DispatchMessageId = 0x8001;
    private const uint TrayMessageId = 0x8002;
    private const uint CloseMessage = 0x0010;
    private const uint TimerMessage = 0x0113;
    private static NativeTray? current;
    private readonly ConcurrentQueue<Action> commands = new();
    private readonly CancellationTokenSource cancellation = new();
    private nint hwnd;
    private nint icon;
    private bool ownsIcon;
    private uint taskbarCreated;
    private bool registered;
    private string? lastTip;
    private Process? settingsProcess;

    internal unsafe int Run(bool showSettings)
    {
        nint module = GetModuleHandle(null);
        var windowClass = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            Procedure = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint>)&WindowProcedure,
            Instance = module,
            ClassName = ClassName
        };
        if (RegisterClassEx(ref windowClass) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        current = this;
        hwnd = CreateWindowEx(0, ClassName, ClassName, 0, 0, 0, 0, 0, 0, 0, module, 0);
        if (hwnd == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        int smallIconSize = GetSystemMetricsForDpi(49, GetDpiForWindow(hwnd)); // SM_CXSMICON
        icon = LoadImage(module, 32512, 1, smallIconSize, smallIconSize, 0);
        ownsIcon = icon != 0;
        if (icon == 0)
            icon = LoadIcon(module, 32512);
        if (icon == 0)
            icon = LoadIcon(0, 32512);
        AddIcon();
        if (SetTimer(hwnd, 1, 650, 0) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        _ = WorkerChannel.Listen(Dispatch, cancellation.Token);
        if (showSettings)
            OpenSettings();
        int result;
        while ((result = GetMessage(out var message, 0, 0, 0)) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }
        if (result < 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return 0;
    }

    private Task<WorkerState> Dispatch(WorkerRequest request)
    {
        var reply = new TaskCompletionSource<WorkerState>(TaskCreationOptions.RunContinuationsAsynchronously);
        commands.Enqueue(() =>
        {
            try
            {
                if (request.Command == "open")
                {
                    OpenSettings();
                    reply.SetResult(Information());
                }
                else if (request.Command == "quit")
                {
                    reply.SetResult(Information());
                    // Let the pipe deliver the reply before the next timer tick stops the worker.
                    quitRequested = true;
                }
                else
                    reply.SetResult(worker.Command(request, SettingsId()));
            }
            catch (Exception ex) { reply.SetResult(Information() with { Error = ex.Message }); }
        });
        if (!PostMessage(hwnd, DispatchMessageId, 0, 0))
            reply.TrySetResult(new WorkerState { WorkerId = Environment.ProcessId, Error = AppText.Get(TextId.WorkerExiting) });
        return reply.Task;
    }

    private bool quitRequested;

    private WorkerState Information() => new() { WorkerId = Environment.ProcessId, SettingsId = SettingsId() };

    private int SettingsId()
    {
        if (settingsProcess is null)
            return 0;
        if (!settingsProcess.HasExited)
            return settingsProcess.Id;
        settingsProcess.Dispose();
        settingsProcess = null;
        return 0;
    }

    private void OpenSettings()
    {
        if (SettingsId() != 0)
        {
            settingsProcess!.Refresh();
            if (settingsProcess.MainWindowHandle is var window && window != 0)
            {
                ShowWindow(window, 9);
                SetForegroundWindow(window);
            }
            return;
        }

        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--settings");
        settingsProcess = Process.Start(start);
    }

    private void AddIcon()
    {
        var data = IconData();
        registered = ShellNotifyIcon(0, ref data);
        lastTip = registered ? worker.Status : null;
    }

    private void UpdateTip()
    {
        if (!registered || lastTip != worker.Status)
        {
            if (!registered)
                AddIcon();
            else
            {
                var data = IconData();
                if (ShellNotifyIcon(1, ref data))
                    lastTip = worker.Status;
            }
        }
    }

    private NotifyIconData IconData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = hwnd,
        Id = 1,
        Flags = 0x01 | 0x02 | 0x04,
        Callback = TrayMessageId,
        Icon = icon,
        Tip = AppText.Get(TextId.AppTitle) + " · " + worker.Status
    };

    private void ContextMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == 0)
            return;
        try
        {
            AppendMenu(menu, 0, 1, AppText.Get(TextId.OpenSettings));
            AppendMenu(menu, 0, 2, AppText.Get(TextId.Pause));
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, 3, AppText.Get(TextId.Exit));
            GetCursorPos(out var point);
            SetForegroundWindow(hwnd);
            var choice = TrackPopupMenu(menu, 0x100 | 2, point.X, point.Y, 0, hwnd, 0);
            PostMessage(hwnd, 0, 0, 0);
            if (choice == 1)
                OpenSettings();
            else if (choice == 2)
                worker.Pause();
            else if (choice == 3)
                PostMessage(hwnd, CloseMessage, 0, 0);
        }
        finally { DestroyMenu(menu); }
    }

    private nint Receive(nint window, uint message, nuint wParam, nint lParam)
    {
        if (message == DispatchMessageId)
        {
            while (commands.TryDequeue(out var command))
                command();
            UpdateTip();
            return 0;
        }
        if (message == TrayMessageId)
        {
            var input = (uint)lParam;
            if (input is 0x0202 or 0x0400 or 0x0401)
                OpenSettings();
            else if (input is 0x0205 or 0x007b)
                ContextMenu();
            return 0;
        }
        if (message == TimerMessage)
        {
            if (quitRequested)
                PostMessage(hwnd, CloseMessage, 0, 0);
            else
            {
                worker.Tick();
                UpdateTip();
            }
            return 0;
        }
        if (taskbarCreated != 0 && message == taskbarCreated)
        {
            AddIcon();
            return 0;
        }
        if (message == 0x0016 && wParam != 0)
        {
            PostQuitMessage(0);
            return 0;
        }
        if (message == CloseMessage || message == 2)
        {
            PostQuitMessage(0);
            return 0;
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        try { return current?.Receive(window, message, wParam, lParam) ?? DefWindowProc(window, message, wParam, lParam); }
        catch (Exception ex)
        {
            current?.ReportCallbackError(ex.Message);
            return DefWindowProc(window, message, wParam, lParam);
        }
    }

    private void ReportCallbackError(string message) => worker.Note(TextId.TrayError, message);

    public void Dispose()
    {
        cancellation.Cancel();
        cancellation.Dispose();
        if (registered)
        {
            var data = IconData();
            ShellNotifyIcon(2, ref data);
        }
        if (hwnd != 0)
        {
            KillTimer(hwnd, 1);
            DestroyWindow(hwnd);
        }
        if (ownsIcon)
            DestroyIcon(icon);
        settingsProcess?.Dispose();
        current = null;
    }

    internal static void Inform(string text) => MessageBox(0, text, AppText.Get(TextId.AppTitle), 0x40);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName, ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint MessageId;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public Point Point;
        public uint Private;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW")] private static extern nint GetModuleHandle([MarshalAs(UnmanagedType.LPWStr)] string? name);
    [DllImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClass definition);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern nint DefWindowProc(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "GetMessageW", SetLastError = true)] private static extern int GetMessage(out Message message, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] private static extern nint DispatchMessage(ref Message message);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int exitCode);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern nuint SetTimer(nint hwnd, nuint id, uint delay, nint callback);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint hwnd, nuint id);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll", EntryPoint = "LoadImageW")] private static extern nint LoadImage(nint instance, nint name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "LoadIconW")] private static extern nint LoadIcon(nint instance, nint name);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")] private static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rectangle);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)] private static extern int MessageBox(nint hwnd, string text, string caption, uint type);
}
