using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ParadoxHelper.Eu5.Logs;

internal readonly record struct LogFileIdentity(ulong VolumeSerialNumber, ulong FileIdLow, ulong FileIdHigh, DateTime CreationTimeUtc)
{
    public static LogFileIdentity FromPath(string path, FileStream stream)
    {
        if (OperatingSystem.IsWindows() && TryGetWindowsIdentity(stream, out var windows))
            return windows;

        return new LogFileIdentity(0, 0, 0, File.GetCreationTimeUtc(path));
    }

    private static bool TryGetWindowsIdentity(FileStream stream, out LogFileIdentity identity)
    {
        identity = default;
        if (!OperatingSystem.IsWindows())
            return false;

        var handle = stream.SafeFileHandle;
        if (handle is null || handle.IsInvalid)
            return false;

        var info = default(FILE_ID_INFO);
        if (!GetFileInformationByHandleEx(handle, FILE_INFO_BY_HANDLE_CLASS.FileIdInfo, ref info, (uint)Marshal.SizeOf<FILE_ID_INFO>()))
            return false;

        ulong fileIdLow = info.FileId.Identifier_0;
        ulong fileIdHigh = info.FileId.Identifier_1;
        identity = new LogFileIdentity(info.VolumeSerialNumber, fileIdLow, fileIdHigh, File.GetCreationTimeUtc(stream.Name));
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile,
        FILE_INFO_BY_HANDLE_CLASS infoClass,
        ref FILE_ID_INFO info,
        uint dwBufferSize);

    private enum FILE_INFO_BY_HANDLE_CLASS
    {
        FileIdInfo = 18,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ID_INFO
    {
        public ulong VolumeSerialNumber;
        public FILE_ID_128 FileId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ID_128
    {
        public ulong Identifier_0;
        public ulong Identifier_1;
    }
}
