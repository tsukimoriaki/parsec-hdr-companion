using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ParsecSdrCompanion;

internal sealed partial class ParsecTail
{
    private (uint Volume, uint IndexHigh, uint IndexLow) fileId;

    internal IReadOnlyList<GuestEvent> Poll()
    {
        List<GuestEvent>? events = null;
        try
        {
            using var file = File.OpenHandle(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var info = ReadFileInfo(file);
            var currentId = (info.Volume, info.IndexHigh, info.IndexLow);
            long length = checked((long)(((ulong)info.SizeHigh << 32) | info.SizeLow));
            if (!baseline)
            {
                // Follow new writes without replaying entries already in the log when monitoring starts.
                offset = length;
                if (offset > 0)
                {
                    Span<byte> last = stackalloc byte[1];
                    discardLine = RandomAccess.Read(file, last, offset - 1) != 1 || last[0] != '\n';
                }
                fileId = currentId;
                baseline = true;
            }
            else if (fileId != currentId || length < offset)
            {
                offset = 0;
                fileId = currentId;
                partialLine.SetLength(0);
                discardLine = false;
            }

            Available = true;
            long end = offset + Math.Min(length - offset, 512 * 1024);
            while (offset < end)
            {
                int request = (int)Math.Min(buffer.Length, end - offset);
                int bytes = RandomAccess.Read(file, buffer.AsSpan(0, request), offset);
                if (bytes == 0)
                    break;
                ReadChunk(bytes, ref events);
                offset += bytes;
            }
        }
        catch (FileNotFoundException) { baseline = true; Available = false; }
        catch (DirectoryNotFoundException) { baseline = true; Available = false; }
        return events is null ? Array.Empty<GuestEvent>() : events;
    }

    private static FileInfoByHandle ReadFileInfo(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "读取 Parsec 日志文件标识失败。");
        return info;
    }
}
