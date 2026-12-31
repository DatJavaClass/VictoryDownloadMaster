/* File Name: Settings | Creator: VDM | Associated Files: SaveLocations, SpeedLimiter, DownloadQueue, SettingsWindow | Exposed Vars: all | Exposed Funcs: None | Desc: Everything the user can change, stored as settings.json. */
namespace VDM.Engine;

public enum DuplicateRule { Ask, Append, Replace }

public sealed class Settings
{
    public int Streams { get; set; } = 8; // most per file

    public int FilesAtOnce { get; set; } = 3;

    public long SpeedLimit { get; set; } // bytes a second, 0 is full

    public bool SubFolders { get; set; } = true;

    public DuplicateRule Duplicates { get; set; } = DuplicateRule.Ask;

    public bool Takeover { get; set; } = true; // browser downloads come here

    public bool Queuesembler { get; set; }

    public string ForceKey { get; set; } = "Alt"; // held while clicking

    public string SkipKey { get; set; } = "Delete";

    public string? Root { get; set; } // null is the Downloads folder

    public SaveLocations Locations { get; set; } = SaveLocations.Shipped();
}
