#nullable disable
// DisplayConfig interop shared by the background controller and its diagnostics.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using ParsecSdrAot;

namespace ParsecSdrCompanion
{
    internal sealed class DisplayTarget
    {
        internal string DevicePath;
        internal string Name;
        internal bool HdrActive;
        internal NativeDisplay.Luid Adapter;
        internal uint TargetId;

    }

    internal static class NativeDisplay
    {
        internal const int MinNits = 80;
        internal const int MaxNits = 480;
        internal const int NitsPerPercent = 4;
        private const uint ActivePaths = 2;
        private const uint TargetNameRequest = 2;
        private const uint LegacyAdvancedColorRequest = 9;
        private const uint ReadSdrWhite = 11;
        private const uint WriteSdrWhite = 0xFFFFFFEE;
        private const uint AdvancedColorRequest = 15;
        private const uint HdrColorMode = 2;
        private const int InsufficientBuffer = 122;

        internal static List<DisplayTarget> GetDisplays()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                uint pathCount, modeCount;
                Check(GetDisplayConfigBufferSizes(ActivePaths, out pathCount, out modeCount), TextId.DisplayCount);
                if (pathCount == 0)
                    return new List<DisplayTarget>();

                var paths = new DisplayPath[pathCount];
                var modes = new DisplayMode[modeCount];
                int result = QueryDisplayConfig(ActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (result == InsufficientBuffer)
                    continue;
                Check(result, TextId.DisplayList);

                var displays = new List<DisplayTarget>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int index = 0; index < pathCount; index++)
                {
                    var path = paths[index].Target;
                    var name = new TargetName();
                    name.Header = Header<TargetName>(TargetNameRequest, path.Adapter, path.Id);
                    if (GetTargetName(ref name) != 0 || string.IsNullOrEmpty(name.DevicePath) ||
                        !seen.Add(name.DevicePath))
                        continue;

                    var color = new AdvancedColorInfo();
                    color.Header = Header<AdvancedColorInfo>(AdvancedColorRequest, path.Adapter, path.Id);
                    displays.Add(new DisplayTarget {
                        DevicePath = name.DevicePath,
                        Name = string.IsNullOrEmpty(name.FriendlyName) ? AppText.Get(TextId.DisplayNumber, index + 1) : name.FriendlyName,
                        HdrActive = IsHdrActive(ref color, path),
                        Adapter = path.Adapter,
                        TargetId = path.Id
                    });
                }
                return displays;
            }
            throw new InvalidOperationException(AppText.Get(TextId.DisplayChanging));
        }

        private static bool IsHdrActive(ref AdvancedColorInfo color, TargetPath path)
        {
            if (GetAdvancedColor(ref color) == 0)
                return color.ActiveColorMode == HdrColorMode;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return false;

            var legacy = new LegacyAdvancedColorInfo {
                Header = Header<LegacyAdvancedColorInfo>(LegacyAdvancedColorRequest, path.Adapter, path.Id)
            };
            const uint advancedColorEnabled = 2;
            const uint wideColorEnforced = 4;
            return GetLegacyAdvancedColor(ref legacy) == 0 &&
                (legacy.Flags & (advancedColorEnabled | wideColorEnforced)) == advancedColorEnabled;
        }

        internal static uint Read(DisplayTarget display)
        {
            var request = new SdrWhite();
            request.Header = Header<SdrWhite>(ReadSdrWhite, display.Adapter, display.TargetId);
            Check(GetSdrWhite(ref request), TextId.ReadLevel);
            return request.Level;
        }

        internal static DisplayTarget FindHdr(string devicePath)
        {
            var display = GetDisplays().Find(item => string.Equals(item.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase));
            if (display == null || !display.HdrActive)
                throw new InvalidOperationException(AppText.Get(TextId.TargetUnavailable));
            return display;
        }

        internal static void Write(DisplayTarget display, uint value)
        {
            var request = new SdrWhiteSetting {
                Header = Header<SdrWhiteSetting>(WriteSdrWhite, display.Adapter, display.TargetId),
                Level = value,
                FinalValue = 1
            };
            Check(SetSdrWhite(ref request), TextId.WriteLevel);
            uint actual = Read(display);
            if (actual != value)
                throw new InvalidOperationException(AppText.Get(TextId.WrongReadback, Format(actual), Format(value)));
        }

        internal static bool IsPreset(int nits) =>
            nits >= MinNits && nits <= MaxNits && (nits - MinNits) % NitsPerPercent == 0;

        internal static uint FromNits(int nits) => checked((uint)nits * 1000 / 80);

        internal static int PresetNits(int percent)
        {
            return MinNits + percent * NitsPerPercent;
        }

        internal static string Format(uint level)
        {
            return (level * 0.08).ToString("0.##") + " nits";
        }

        private static void Check(int result, TextId operation)
        {
            if (result != 0)
                throw new Win32Exception(result, AppText.Get(TextId.WindowsError, AppText.Get(operation), result));
        }

        private static DeviceHeader Header<T>(uint type, Luid adapter, uint id) where T : struct
        {
            return new DeviceHeader { Type = type, Size = (uint)Marshal.SizeOf<T>(), Adapter = adapter, Id = id };
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Luid { internal uint Low; internal int High; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceHeader { internal uint Type, Size; internal Luid Adapter; internal uint Id; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SourcePath { internal Luid Adapter; internal uint Id, Mode, Status; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TargetPath
        {
            internal Luid Adapter;
            internal uint Id, Mode, OutputTechnology, Rotation, Scaling;
            internal uint RefreshNumerator, RefreshDenominator, ScanLineOrdering, Available, Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DisplayPath { internal SourcePath Source; internal TargetPath Target; internal uint Flags; }

        // The native mode union is 48 bytes. Its contents are not needed when identifying targets.
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct DisplayMode { [FieldOffset(0)] internal uint Type; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TargetName
        {
            internal DeviceHeader Header;
            internal uint Flags, OutputTechnology;
            internal ushort EdidManufacturer, EdidProduct;
            internal uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string FriendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DevicePath;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdvancedColorInfo
        {
            internal DeviceHeader Header;
            internal uint Flags, Encoding, BitsPerChannel, ActiveColorMode;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LegacyAdvancedColorInfo
        {
            internal DeviceHeader Header;
            internal uint Flags, Encoding, BitsPerChannel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SdrWhite { internal DeviceHeader Header; internal uint Level; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SdrWhiteSetting
        {
            internal DeviceHeader Header;
            internal uint Level;
            internal byte FinalValue;
        }

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
            ref uint modeCount, [Out] DisplayMode[] modes, IntPtr topology);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetTargetName(ref TargetName request);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetAdvancedColor(ref AdvancedColorInfo request);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetLegacyAdvancedColor(ref LegacyAdvancedColorInfo request);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetSdrWhite(ref SdrWhite request);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo")]
        private static extern int SetSdrWhite(ref SdrWhiteSetting request);
    }
}
