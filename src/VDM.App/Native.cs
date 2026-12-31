/* File Name: Native | Creator: VDM | Associated Files: GlassWindow, WindowsHost | Exposed Vars: None | Exposed Funcs: Glass, DownloadsFolder, Recycle, MakeSparse, ShowInFolder | Desc: Every direct call into Windows lives here and nowhere else. */
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace VDM.App;

static class Native
{
    const int DarkMode = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE
    const int Backdrop = 38; // DWMWA_SYSTEMBACKDROP_TYPE
    const int Acrylic = 3; // DWMSBT_TRANSIENTWINDOW
    const int StyleIndex = -16; // GWL_STYLE
    const int SysMenu = 0x80000; // WS_SYSMENU
    const uint SetSparse = 0x900C4; // FSCTL_SET_SPARSE
    const ushort RecycleFlags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000; // undo, quiet, warn before nuking

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileOp
    {
        public IntPtr Window;
        public uint Func;
        public string From;
        public string? To;
        public ushort Flags;
        public bool Aborted;
        public IntPtr Names;
        public string? Title;
    }

    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32", EntryPoint = "DefWindowProcW")] public static extern IntPtr DefWindowProc(IntPtr window, int message, IntPtr w, IntPtr l);

    [DllImport("user32", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref FileOp op);

    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)] static extern string SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token);

    [DllImport("kernel32", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, out int got, IntPtr overlapped);

    public static bool Glass(IntPtr window)
    {
        int on = 1, kind = Acrylic;

        SetWindowLong(window, StyleIndex, GetWindowLong(window, StyleIndex) & ~SysMenu); // we draw our own buttons
        DwmSetWindowAttribute(window, DarkMode, ref on, sizeof(int));
        return Environment.OSVersion.Version.Build >= 22621 && DwmSetWindowAttribute(window, Backdrop, ref kind, sizeof(int)) == 0;
    }

    public static string DownloadsFolder() => SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero);

    public static bool Recycle(string path)
    {
        var op = new FileOp { Func = 3, From = path + "\0", Flags = RecycleFlags };

        if (Path.GetPathRoot(path) is not [_, ':', ..] root || new DriveInfo(root).DriveType != DriveType.Fixed) return false; // no bin there, no delete
        return SHFileOperation(ref op) == 0 && !op.Aborted && !File.Exists(path);
    }

    public static void MakeSparse(SafeFileHandle file) => DeviceIoControl(file, SetSparse, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero); // failing only costs speed

    public static void ShowInFolder(string path) => Process.Start("explorer.exe", File.Exists(path) ? $"/select,\"{path}\"" : $"\"{Path.GetDirectoryName(path)}\"");
}
