using System;
using System.Buffers;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinSmoothPro.Services;

// Deletes through an open handle, so a folder swapped for a link after enumeration
// cannot redirect the delete outside the cleanup root.
public static partial class SafeDelete
{
    private const uint DeleteAccess = 0x00010000;
    private const uint ReadAttributes = 0x0080;
    private const uint ShareAll = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const int FileStandardInfoClass = 1;
    private const int FileAttributeTagInfoClass = 9;
    private const int FileDispositionInfoExClass = 21;
    private const uint DispositionDeleteIgnoringReadOnly = 0x1 | 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTagInfo
    {
        public uint Attributes;
        public uint ReparseTag;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true)]
    private static unsafe partial uint GetLongPathName(char* shortPath, char* longPath, uint length);

    [LibraryImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetCompressedFileSize(string name, out uint high);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out StandardInfo info, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static unsafe partial uint GetFinalPathNameByHandle(SafeFileHandle handle, char* path, uint length, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out AttributeTagInfo info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, in uint flags, uint size);

    /// <summary>Returns the real path of a folder, or null if it is missing or is itself a link.</summary>
    public static string? ResolveFolder(string path)
    {
        using SafeFileHandle handle = Open(path, ReadAttributes);
        if (handle.IsInvalid || IsLink(handle))
        {
            return null;
        }

        return GetFinalPath(handle)?.TrimEnd('\\');
    }

    /// <summary>True when a folder on the way to this one is a link, so the path really leads somewhere else.</summary>
    public static bool IsRedirected(string path)
    {
        using SafeFileHandle handle = Open(path, ReadAttributes);
        if (handle.IsInvalid || GetFinalPath(handle) is not string final)
        {
            return false;
        }

        return !final.TrimEnd('\\').Equals(Expected(path), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The disk space a file takes: less than its length when Windows stores it compressed or sparse.</summary>
    public static long SizeOnDisk(FileInfo file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if ((file.Attributes & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0)
        {
            return file.Length;
        }

        uint low = GetCompressedFileSize(ToExtendedPath(file.FullName), out uint high);
        if (low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0)
        {
            return file.Length;
        }

        return Math.Min(file.Length, ((long)high << 32) | low);
    }

    /// <summary>
    /// Deletes a file or empty folder. Returns false, without deleting, if the item is a link,
    /// no longer exists, or resolves outside <paramref name="finalRoot"/>.
    /// </summary>
    public static bool TryDelete(string path, string finalRoot) => TryDelete(path, finalRoot, out _);

    /// <summary>
    /// Like <see cref="TryDelete(string, string)"/>, and tells how much disk space was freed. A file that a program
    /// has open is not deleted. A file with a second name keeps its data, so it frees nothing.
    /// </summary>
    public static bool TryDelete(string path, string finalRoot, out long freedBytes)
    {
        freedBytes = 0;

        // Shared with nobody, so the open fails while any program uses the file. Only the rights a delete needs:
        // Windows lets administrators delete its update logs, but not change them.
        using SafeFileHandle handle = Open(path, DeleteAccess | ReadAttributes, share: 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            return error is 2 or 3 ? false : throw Failure(error);
        }

        if (IsLink(handle) || GetFinalPath(handle)?.StartsWith(finalRoot + "\\", StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }

        long size = GetFileInformationByHandleEx(handle, FileStandardInfoClass, out StandardInfo info, (uint)Marshal.SizeOf<StandardInfo>())
            && info.Directory == 0 && info.NumberOfLinks <= 1
                ? Math.Min(info.EndOfFile, info.AllocationSize)
                : 0;

        uint flags = DispositionDeleteIgnoringReadOnly;
        if (!SetFileInformationByHandle(handle, FileDispositionInfoExClass, in flags, sizeof(uint)))
        {
            throw Failure(Marshal.GetLastPInvokeError());
        }

        freedBytes = size;
        return true;
    }

    private static string ToExtendedPath(string path)
    {
        string full = Path.GetFullPath(path);
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? full : @"\\?\" + full;
    }

    // What Windows should report for a path without links: long names, and the long form of a network path.
    private static string Expected(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (full.Contains('~', StringComparison.Ordinal))
        {
            full = ToLongPath(full);
        }

        string expected = full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full
            : full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..]
            : @"\\?\" + full;
        return expected.TrimEnd('\\');
    }

    private static unsafe string ToLongPath(string path)
    {
        char[] buffer = new char[32768];
        fixed (char* source = path)
        fixed (char* target = buffer)
        {
            uint length = GetLongPathName(source, target, (uint)buffer.Length);
            return length == 0 || length >= buffer.Length ? path : new string(target, 0, (int)length);
        }
    }

    private static SafeFileHandle Open(string path, uint access, uint share = ShareAll) =>
        CreateFile(ToExtendedPath(path), access, share, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);

    private static bool IsLink(SafeFileHandle handle) =>
        !GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass, out AttributeTagInfo info, (uint)Marshal.SizeOf<AttributeTagInfo>())
        || (info.Attributes & (uint)FileAttributes.ReparsePoint) != 0;

    private static unsafe string? GetFinalPath(SafeFileHandle handle)
    {
        // Runs for every deleted file, so the large buffer is reused.
        char[] buffer = ArrayPool<char>.Shared.Rent(32768);
        try
        {
            fixed (char* start = buffer)
            {
                uint length = GetFinalPathNameByHandle(handle, start, (uint)buffer.Length, 0);
                return length == 0 || length >= buffer.Length ? null : new string(start, 0, (int)length);
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static Exception Failure(int error)
    {
        string message = new Win32Exception(error).Message;
        return error == 5 ? new UnauthorizedAccessException(message) : new IOException(message);
    }
}
