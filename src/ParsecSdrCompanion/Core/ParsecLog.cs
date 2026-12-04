using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace ParsecSdrCompanion
{
    internal sealed class GuestEvent
    {
        private static readonly Regex Pattern = new Regex(
            @"^\[I (?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\]\s+(?<account>.+?#\d+)\s+(?<state>connected|disconnected)\.\s*$",
            RegexOptions.CultureInvariant);

        internal DateTime Time;
        internal string Account;
        internal bool Connected;

        internal static GuestEvent Parse(string line)
        {
            var match = Pattern.Match(line);
            if (!match.Success)
                return null;
            DateTime timestamp;
            if (!DateTime.TryParseExact(match.Groups["time"].Value, "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp))
                return null;
            return new GuestEvent {
                Time = timestamp,
                Account = match.Groups["account"].Value,
                Connected = match.Groups["state"].Value == "connected"
            };
        }
    }

    internal enum GuestChange { None, Started, Updated, Ended }

    internal sealed class GuestSessions
    {
        private readonly HashSet<string> accounts = new HashSet<string>(StringComparer.Ordinal);
        internal int Count { get { return accounts.Count; } }

        internal GuestChange Observe(GuestEvent entry)
        {
            int before = Count;
            bool changed = entry.Connected ? accounts.Add(entry.Account) : accounts.Remove(entry.Account);
            if (!changed)
                return GuestChange.None;
            if (before == 0)
                return GuestChange.Started;
            return Count == 0 ? GuestChange.Ended : GuestChange.Updated;
        }

        internal void Clear()
        {
            accounts.Clear();
        }
    }

    internal sealed partial class ParsecTail : IDisposable
    {
        private const int MaxLineBytes = 64 * 1024;
        private readonly byte[] buffer = new byte[8192];
        private readonly MemoryStream partialLine = new MemoryStream();
        private readonly DateTime monitorSince = DateTime.Now.AddSeconds(-1);
        private DateTime latestEvent;
        private long offset;
        private bool baseline;
        private bool discardLine;

        internal ParsecTail(string path)
        {
            Path = path;
        }

        internal string Path { get; private set; }
        internal bool Available { get; private set; }


        private void ReadChunk(int bytes, ref List<GuestEvent>? events)
        {
            int start = 0;
            while (start < bytes)
            {
                int newline = Array.IndexOf(buffer, (byte)'\n', start, bytes - start);
                int end = newline >= 0 ? newline : bytes;
                if (!discardLine && partialLine.Length + end - start <= MaxLineBytes)
                    partialLine.Write(buffer, start, end - start);
                else
                    discardLine = true;

                if (newline < 0)
                    break;
                if (!discardLine)
                {
                    string line = Encoding.UTF8.GetString(partialLine.GetBuffer(), 0, (int)partialLine.Length)
                        .TrimStart('\uFEFF').TrimEnd('\r');
                    var entry = GuestEvent.Parse(line);
                    if (entry != null && entry.Time >= monitorSince && entry.Time >= latestEvent)
                    {
                        latestEvent = entry.Time;
                        if (events == null)
                            events = new List<GuestEvent>();
                        events.Add(entry);
                    }
                }
                partialLine.SetLength(0);
                discardLine = false;
                start = newline + 1;
            }
        }

        public void Dispose()
        {
            partialLine.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInfoByHandle
        {
            internal uint Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);
    }
}
