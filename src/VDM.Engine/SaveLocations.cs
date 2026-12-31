/* File Name: SaveLocations | Creator: VDM | Associated Files: Settings, DownloadQueue, Toolbox | Exposed Vars: Folders | Exposed Funcs: Find, Resolve, PathOf, LabelOf, Put, Amend, Remove, Assign, CleanTypes, Shipped | Desc: The law on where each file type goes, and the only functions that can change it. */
namespace VDM.Engine;

public sealed class SaveFolder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string? ParentId { get; set; } // null means top level

    public string Name { get; set; } = "";

    public string? Path { get; set; } // null means inside Downloads

    public List<string> Types { get; set; } = [];
}

public sealed record FolderPick(string? FolderId, string? Path, bool Always);

public sealed class SaveLocations
{
    public List<SaveFolder> Folders { get; set; } = [];

    public SaveFolder? Find(string? id) => Folders.FirstOrDefault(f => f.Id == id);

    public SaveFolder? Resolve(string type) => Folders.FirstOrDefault(f => f.Types.Contains(type));

    public string PathOf(SaveFolder folder, string root, bool subs)
    {
        var parent = Find(folder.ParentId);

        if (parent == null) return folder.Path ?? Path.Combine(root, folder.Name);
        return subs ? Path.Combine(PathOf(parent, root, subs), folder.Name) : PathOf(parent, root, subs);
    }

    public string LabelOf(SaveFolder folder) => Find(folder.ParentId) is { } parent ? $"{parent.Name} \\ {folder.Name}" : folder.Name;

    public bool Put(SaveFolder folder)
    {
        int at = Folders.FindIndex(f => f.Id == folder.Id);

        if (folder.ParentId != null && Find(folder.ParentId) == null) return false; // orphan, parent went away

        Folders.ForEach(f => f.Types.RemoveAll(folder.Types.Contains)); // one home per type
        if (at < 0) Folders.Add(Toolbox.Clone(folder)); else Folders[at] = Toolbox.Clone(folder);

        return true;
    }

    public bool Amend(SaveFolder was, SaveFolder now, bool fresh)
    {
        if (Find(now.Id) is not { } live) return fresh && Put(now);

        live = Toolbox.Clone(live); // only what the user touched
        if (was.Name != now.Name) live.Name = now.Name;
        if (was.Path != now.Path) live.Path = now.Path;
        live.Types = [.. live.Types.Except(was.Types.Except(now.Types)).Union(now.Types.Except(was.Types))];

        return Put(live);
    }

    public bool Remove(string id) => Folders.RemoveAll(f => f.Id == id || f.ParentId == id) > 0;

    SaveFolder SubFor(SaveFolder home, string type) => Folders.FirstOrDefault(f => f.ParentId == home.Id && f.Name.Equals(type, StringComparison.OrdinalIgnoreCase)) ?? new SaveFolder { ParentId = home.Id, Name = type.ToUpperInvariant() };

    SaveFolder TopFor(string path) => Folders.FirstOrDefault(f => f.ParentId == null && path.Equals(f.Path, StringComparison.OrdinalIgnoreCase)) ?? new SaveFolder { Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } n ? n : path, Path = path };

    public void Assign(string type, FolderPick pick, bool subs)
    {
        var home = Find(pick.FolderId) ?? TopFor(pick.Path!);

        if (subs && home.ParentId == null && home.Path == null) home = SubFor(home, type); // shipped folders sort by type
        home = Toolbox.Clone(home);
        if (!home.Types.Contains(type)) home.Types.Add(type);

        Put(home);
    }

    public static List<string> CleanTypes(string text) => [.. text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim('.', '*').ToLowerInvariant()).Where(t => t != "" && t.All(c => char.IsLetterOrDigit(c) || "_-+~".Contains(c))).Distinct()];

    static SaveFolder ShippedSub(string home, string[] bits) => new() { Id = $"{home}/{bits[0]}", ParentId = home, Name = bits[0], Types = [.. bits[^1].ToLowerInvariant().Split(',')] };

    public static SaveLocations Shipped()
    {
        var all = new SaveLocations();

        // in: each shipped folder, out: library built
        foreach (var (name, subs) in Library)
        {
            all.Folders.Add(new SaveFolder { Id = name, Name = name });
            all.Folders.AddRange(subs.Split(' ').Select(s => ShippedSub(name, s.Split(':')))); // "JPG:jpg,jpeg" or just "PNG"
        }

        return all;
    }

    static readonly (string, string)[] Library =
    [
        ("Documents", "PDF DOCX DOC:doc,dot,dotx XLSX:xlsx,xlsm XLS PPTX:pptx,ppsx PPT:ppt,pps TXT RTF ODT ODS ODP CSV:csv,tsv HTML:html,htm,mhtml TEX PAGES NUMBERS KEY XPS:xps,oxps WPD ICS VCF EML MSG"),
        ("Images", "PNG JPG:jpg,jpeg,jfif GIF WEBP BMP SVG TIFF:tif,tiff ICO HEIC:heic,heif AVIF JXL PSD AI EPS XCF KRA RAW:raw,cr2,cr3,nef,arw,dng,orf,rw2"),
        ("Video", "MP4:mp4,m4v MKV AVI MOV WMV WEBM FLV MPG:mpg,mpeg TS:ts,m2ts 3GP VOB OGV SRT:srt,vtt,ass"),
        ("Audio", "MP3 WAV FLAC AAC M4A OGG:ogg,oga OPUS WMA AIFF:aif,aiff MID:mid,midi M4B APE M3U:m3u,m3u8"),
        ("Programs", "EXE MSI MSIX:msix,msixbundle,appx,appxbundle APK JAR BAT:bat,cmd PS1 DMG PKG DEB RPM APPIMAGE CRX XPI VSIX"),
        ("Archives", "ZIP RAR 7Z GZ:gz,tgz TAR BZ2:bz2,tbz2 XZ:xz,txz ZST LZ CAB Z"),
        ("Books", "EPUB MOBI AZW3:azw,azw3 FB2 DJVU CBZ CBR"),
        ("Fonts", "TTF OTF WOFF:woff,woff2 TTC FON"),
        ("Code and Data", "JSON XML YAML:yaml,yml SQL DB:db,sqlite,sqlite3 PY JS:js,mjs CSS CS CPP:cpp,c,h,hpp JAVA IPYNB PARQUET LOG INI:ini,cfg,toml SH"),
        ("Disc Images", "ISO IMG BIN CUE VHD:vhd,vhdx VMDK NRG MDF"),
    ];
}
