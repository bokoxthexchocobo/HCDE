using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace HCDE.Client;

/// <summary>Filesystem queries, recursive paths, GUIDs and local time from cmdlib.cpp.</summary>
public static class VmCmdLibFileSystem1398Slice
{
    public static bool FileExists(string? path) => DirEntryExists(path, out bool directory) && !directory;

    public static bool DirExists(string? path) => DirEntryExists(path, out bool directory) && directory;

    public static bool DirEntryExists(string? path, out bool directory)
    {
        directory = false;
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                FileSystemInfo info = (attributes & FileAttributes.Directory) != 0
                    ? new DirectoryInfo(path) : new FileInfo(path);
                if (info.LinkTarget is not null)
                {
                    FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true);
                    if (target is null) return false;
                    attributes = File.GetAttributes(target.FullName);
                }
            }
            directory = (attributes & FileAttributes.Directory) != 0;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (ArgumentException) { return false; }
    }

    public static bool FileReadable(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Contains('\0')) return false;
        // Match access(R_OK), rather than opening the file (which tests sharing locks too).
        return OperatingSystem.IsWindows() ? WindowsAccess(path, 4) == 0 : UnixAccess(path, 4) == 0;
    }

    public static string RecursiveFileExists(string path, string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(file);
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
        };
        var visited = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.TryPop(out string? current))
        {
            try
            {
                var info = new DirectoryInfo(current);
                string? resolved = info.LinkTarget is not null
                    ? info.ResolveLinkTarget(returnFinalTarget: true)?.FullName : info.FullName;
                if (resolved is null || !visited.Add(Path.TrimEndingDirectorySeparator(resolved))) continue;
                string candidate = current + "/" + file;
                if (FileExists(candidate)) return candidate;
                // Preserve depth-first enumeration while allowing directory links without cycles.
                foreach (string child in Directory.EnumerateDirectories(current, "*", options).Reverse()) pending.Push(child);
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
        }
        return "";
    }

    public static void CreatePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        // Directory.CreateDirectory implements recursive parent creation on both OS families.
        // Unlike native ignored mkdir errors, managed creation failures propagate to the host.
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    public static void FormatGuid(Guid guid, Span<byte> buffer)
    {
        if (buffer.IsEmpty) return;
        string formatted = guid.ToString("B", CultureInfo.InvariantCulture);
        int count = Math.Min(formatted.Length, buffer.Length - 1);
        Encoding.ASCII.GetBytes(formatted.AsSpan(0, count), buffer);
        buffer[count] = 0;
    }

    public static string AsciiTime(Func<DateTime?>? getLocalTime = null)
    {
        DateTime? time = getLocalTime is null ? DateTime.Now : getLocalTime();
        return time?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "Unknown\n";
    }

    [DllImport("msvcrt.dll", EntryPoint = "_waccess", CharSet = CharSet.Unicode, ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    private static extern int WindowsAccess(string path, int mode);

    [DllImport("libc", EntryPoint = "access", ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    private static extern int UnixAccess([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);
}
