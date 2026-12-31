/* File Name: IVdmHost | Creator: VDM | Associated Files: DownloadQueue, WindowsHost | Exposed Vars: DefaultRoot | Exposed Funcs: AskFolder, AskDuplicate, Recycle, Prepare, MarkFromWeb | Desc: What the engine needs from the system it runs on, so the engine knows nothing about Windows. */
using Microsoft.Win32.SafeHandles;

namespace VDM.Engine;

public interface IVdmHost
{
    string DefaultRoot { get; }

    Task<FolderPick?> AskFolder(DownloadJob job, string type, CancellationToken stop); // null is not answered

    Task<bool?> AskDuplicate(DownloadJob job, string path, CancellationToken stop); // true keeps every copy

    bool Recycle(string path); // false leaves the file alone

    void Prepare(SafeFileHandle file); // sparse where supported

    void MarkFromWeb(string path);
}
