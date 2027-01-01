using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    private const uint Delete = 3;
    private const ushort Silent = 0x0004;
    private const ushort NoQuestions = 0x0010;
    private const ushort AllowUndo = 0x0040;
    // Windows asks before it would delete for good something too large for the Recycle Bin.
    private const ushort AskBeforeDeletingForGood = 0x4000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        public IntPtr From;
        public IntPtr To;
        public ushort Flags;
        public int Aborted;
        public IntPtr NameMappings;
        public IntPtr ProgressTitle;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHFileOperationW")]
    private static partial int RunFileOperation(ref FileOperation operation);

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int Query(string? rootPath, ref QueryInfo info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint EmptyNative(IntPtr window, string? rootPath, uint flags);

    /// <summary>
    /// Returns the size of this user's Recycle Bin, or 0 if Windows does not answer. Drives in
    /// <paramref name="keptDrives"/> are left out.
    /// </summary>
    public static long GetSize(IReadOnlyList<string> keptDrives)
    {
        ArgumentNullException.ThrowIfNull(keptDrives);
        return Math.Max(0, GetDriveSize(null) - keptDrives.Sum(GetDriveSize));
    }

    /// <summary>Empties this user's Recycle Bin on every drive except those in <paramref name="keptDrives"/>.</summary>
    public static bool Empty(IReadOnlyList<string> keptDrives)
    {
        ArgumentNullException.ThrowIfNull(keptDrives);
        if (keptDrives.Count == 0)
        {
            return EmptyDrive(null);
        }

        bool emptied = true;
        foreach (string drive in DrivesToEmpty(DriveInfo.GetDrives().Where(HasRecycleBin).Select(drive => drive.Name), keptDrives))
        {
            emptied &= EmptyDrive(drive);
        }

        return emptied;
    }

    public static IEnumerable<string> DrivesToEmpty(IEnumerable<string> drives, IReadOnlyList<string> keptDrives) =>
        drives.Except(keptDrives, StringComparer.OrdinalIgnoreCase);

    public static (string status, string detail) Describe(bool emptied, IReadOnlyList<string> keptDrives)
    {
        ArgumentNullException.ThrowIfNull(keptDrives);
        return !emptied ? ("Failed", "Recycle Bin could not be emptied")
            : keptDrives.Count == 0 ? ("Succeeded", "Recycle Bin emptied")
            : ("Skipped", $"Kept on {string.Join(", ", keptDrives)} because it holds the leftovers you moved");
    }

    private static bool HasRecycleBin(DriveInfo drive) =>
        drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady;

    private static long GetDriveSize(string? drive)
    {
        var info = new QueryInfo { Size = (uint)Marshal.SizeOf<QueryInfo>() };
        return Query(drive, ref info) == 0 ? info.Bytes : 0;
    }

    private static bool EmptyDrive(string? drive) =>
        EmptyNative(IntPtr.Zero, drive, NoConfirmation | NoProgressUi | NoSound) is 0 or Unexpected;

    /// <summary>Moves a file or folder to the Recycle Bin. Never follows a link to get there.</summary>
    public static bool MoveToBin(string path)
    {
        if (!Path.IsPathFullyQualified(path) || SafeDelete.IsRedirected(path) ||
            (!Directory.Exists(path) && !File.Exists(path)) ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            return false;
        }

        // The list of paths ends with two zero characters.
        IntPtr from = Marshal.StringToHGlobalUni(path + '\0');
        try
        {
            var operation = new FileOperation
            {
                Function = Delete,
                From = from,
                Flags = Silent | NoQuestions | AllowUndo | AskBeforeDeletingForGood,
            };
            return RunFileOperation(ref operation) == 0 && operation.Aborted == 0 && !Path.Exists(path);
        }
        finally
        {
            Marshal.FreeHGlobal(from);
        }
    }
}
