/* File Name: Program | Creator: VDM | Associated Files: BrowserTie, BrowserLink | Exposed Vars: None | Exposed Funcs: None | Desc: The messenger a browser starts. Carries messages to VDM and answers back until the browser hangs up. Any failure ends silently, and the browser keeps the download. */
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using VDM.Shared;

namespace VDM.Link;

static class Program
{
    const int Most = 16 * 1024 * 1024; // one message
    const uint Breakaway = 0x01000000; // CREATE_BREAKAWAY_FROM_JOB

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Startup
    {
        public int Size;
        public IntPtr A, B, Title;
        public int X, Y, W, H, Cx, Cy, Fill, Flags;
        public short Show, C;
        public IntPtr D, In, Out, Err;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Started
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string folder, ref Startup startup, out Started started);

    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    static byte[] Fill(Stream from, int count)
    {
        var bytes = new byte[count];

        for (int at = 0, got; at < count; at += got) if ((got = from.Read(bytes, at, count - at)) == 0) throw new EndOfStreamException(); // in: partial, out: whole or gone
        return bytes;
    }

    static byte[] Read(Stream from)
    {
        int size = BitConverter.ToInt32(Fill(from, 4), 0);

        if (size < 0 || size > Most) throw new InvalidDataException();
        return Fill(from, size);
    }

    static void Write(Stream to, byte[] text)
    {
        to.Write(BitConverter.GetBytes(text.Length), 0, 4);
        to.Write(text, 0, text.Length);
        to.Flush();
    }

    static bool Start(string app, uint flags)
    {
        var startup = new Startup { Size = Marshal.SizeOf(typeof(Startup)) };

        if (!CreateProcessW(app, new StringBuilder($"\"{app}\" --tray"), IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, Path.GetDirectoryName(app), ref startup, out var started)) { Debug.WriteLine($"start failed: {Marshal.GetLastWin32Error()}"); return false; }
        CloseHandle(started.Process);
        CloseHandle(started.Thread);

        return true;
    }

    static bool Wake()
    {
        string app = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VDM.exe");

        return File.Exists(app) && (Start(app, Breakaway) || Start(app, 0)); // or the browser takes VDM down
    }

    static NamedPipeClientStream Call(int wait)
    {
        var pipe = new NamedPipeClientStream(".", BrowserTie.PipeFor(BrowserTie.DataFolder), PipeDirection.InOut);

        try { pipe.Connect(wait); return pipe; }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { pipe.Dispose(); return null; }
    }

    static int Main()
    {
        try
        {
            using Stream from = Console.OpenStandardInput(), to = Console.OpenStandardOutput();

            while (true) Pass(Read(from), to); // in: browser talking, out: hung up
        }
        catch (Exception e) { Debug.WriteLine(e.Message); return 1; } // no answer, browser carries on
    }

    static void Pass(byte[] ask, Stream to)
    {
        bool wake = Encoding.UTF8.GetString(ask).Contains("\"wake\":true");
        using var pipe = Call(400) ?? (wake && Wake() ? Call(12000) : null);

        if (pipe == null) throw new IOException("VDM is not there.");
        Write(pipe, ask);
        Write(to, Read(pipe));
    }
}
