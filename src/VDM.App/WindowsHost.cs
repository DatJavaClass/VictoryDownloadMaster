/* File Name: WindowsHost | Creator: VDM | Associated Files: IVdmHost, Native, AskFolderWindow, ChoiceWindow | Exposed Vars: DefaultRoot, Queue | Exposed Funcs: AskFolder, AskDuplicate, Recycle, Prepare, MarkFromWeb | Desc: The Windows side of what the engine asks for. */
using System.Windows;
using Microsoft.Win32.SafeHandles;
using VDM.Engine;

namespace VDM.App;

sealed class WindowsHost : IVdmHost
{
    readonly TaskCompletionSource<DownloadQueue> ready = new();

    public string DefaultRoot { get; } = Native.DownloadsFolder();

    public DownloadQueue Queue { get => ready.Task.Result; set => ready.SetResult(value); } // early questions wait here

    static async Task<T> Show<T>(Func<GlassWindow> make, Func<GlassWindow, T> answer, CancellationToken stop)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var window = make();
            window.Closed += (_, _) => done.TrySetResult(answer(window));
            window.Front();
            stop.Register(() => window.Dispatcher.InvokeAsync(window.Close)); // job stopped, question gone
        });

        return await done.Task;
    }

    public async Task<FolderPick?> AskFolder(DownloadJob job, string type, CancellationToken stop)
    {
        var queue = await ready.Task;

        return await Show(() => new AskFolderWindow(queue, job, type), w => ((AskFolderWindow)w).Answer, stop);
    }

    public async Task<bool?> AskDuplicate(DownloadJob job, string path, CancellationToken stop)
    {
        string question = $"{Path.GetFileName(path)} is already in {(await ready.Task).LabelFor(job)}. Download duplicates with an appended number?";
        string detail = "Yes keeps every copy: File, File(2), File(3). No can lead to files being overwritten. The old file goes to the Recycle Bin once the new one is complete.\n\nVDM only asks this once. You can change it in Settings, under Organization.";

        return await Show(() => new ChoiceWindow("Duplicate file", question, detail, "Yes", "No"), w => ((ChoiceWindow)w).Answer, stop);
    }

    public bool Recycle(string path) => Native.Recycle(path);

    public void Prepare(SafeFileHandle file) => Native.MakeSparse(file);

    public void MarkFromWeb(string path)
    {
        try { File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); } // SmartScreen reads this
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { Toolbox.Debug($"no web mark: {e.Message}"); }
    }
}
