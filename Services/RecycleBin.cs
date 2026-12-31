using System;
using System.Runtime.InteropServices;

namespace WinSmoothPro.Services;

public static partial class RecycleBin
{
    private const uint NoConfirmation = 0x00000001;
    private const uint NoProgressUi = 0x00000002;
    private const uint NoSound = 0x00000004;

    // Windows returns this when there was nothing to empty.
    private const uint Unexpected = 0x8000FFFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryInfo
    {
        public uint Size;
        public long Bytes;
        public long Items;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int Query(string? rootPath, ref QueryInfo info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint EmptyNative(IntPtr window, string? rootPath, uint flags);

    /// <summary>Returns the size of this user's Recycle Bin on all drives, or 0 if Windows does not answer.</summary>
    public static long GetSize()
    {
        var info = new QueryInfo { Size = (uint)Marshal.SizeOf<QueryInfo>() };
        return Query(null, ref info) == 0 ? info.Bytes : 0;
    }

    public static bool Empty()
    {
        uint result = EmptyNative(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);
        return result is 0 or Unexpected;
    }
}
