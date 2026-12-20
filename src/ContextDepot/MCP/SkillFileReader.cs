using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ContextDepot.MCP;

/// <summary>Reads ordinary files only, within the remaining Skill snapshot budget.</summary>
internal static class SkillFileReader
{
    internal static byte[] ReadBounded(string path, int remaining)
    {
        using var handle = OpenRegularFile(path);
        var length = RandomAccess.GetLength(handle);
        if (length < 0 || length > remaining) throw new InvalidDataException();
        using var stream = new FileStream(handle, FileAccess.Read);
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException();
        return bytes;
    }

    private static SafeFileHandle OpenRegularFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                throw new InvalidDataException();
            return File.OpenHandle(path);
        }

        // Reject devices before opening. A concurrent replacement must not block on a FIFO or follow a link.
        if (LStat(path, out var status) != 0 || !status.IsRegular) throw new InvalidDataException();
        const int linuxFlags = 0x800 | 0x20000 | 0x80000; // O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC
        const int darwinFlags = 0x4 | 0x100 | 0x1000000;
        var flags = OperatingSystem.IsMacOS() ? darwinFlags :
            OperatingSystem.IsLinux() ? linuxFlags : throw new PlatformNotSupportedException();
        var handle = new SafeFileHandle(Open(path, flags), ownsHandle: true);
        if (!handle.IsInvalid && FStat(handle, out status) == 0 && status.IsRegular) return handle;
        handle.Dispose();
        throw new InvalidDataException();
    }

    // .NET 10 System.Native pal_io.h FileStatus has a common layout across Darwin, glibc and musl.
    // Only the mode is consumed. Reserve space for the complete native structure.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct FileStatus
    {
        [FieldOffset(4)] private int mode;
        internal readonly bool IsRegular => (mode & 0xF000) == 0x8000;
    }

    [DllImport("System.Native", EntryPoint = "SystemNative_LStat")]
    private static extern int LStat([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out FileStatus status);

    [DllImport("System.Native", EntryPoint = "SystemNative_FStat")]
    private static extern int FStat(SafeFileHandle handle, out FileStatus status);

    [DllImport("libc", EntryPoint = "open")]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}
