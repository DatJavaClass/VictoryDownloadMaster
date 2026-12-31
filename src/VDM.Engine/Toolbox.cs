/* File Name: Toolbox | Creator: VDM | Associated Files: all of VDM.Engine and VDM.App | Exposed Vars: None | Exposed Funcs: Size, Speed, Eta, TypeOf, SafeName, FreeName, Load, Save, Clone, Debug | Desc: Shared helpers for text, safe file names and crash safe JSON files. */
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VDM.Engine;

public static class Toolbox
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"], Reserved = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(0, 10).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })];

    public static void Debug(string text) => System.Diagnostics.Debug.WriteLine($"[VDM {DateTime.Now:HH:mm:ss.fff}] {text}");

    public static string Size(double bytes)
    {
        int unit = 0;

        if (bytes < 0) return "Unknown";
        while (bytes >= 1024 && unit < Units.Length - 1) { bytes /= 1024; unit++; } // in: over 1024, out: unit fits

        return $"{bytes.ToString(unit == 0 ? "0" : unit < 3 ? "0.0" : "0.00")} {Units[unit]}";
    }

    public static string Speed(double bytes) => $"{Size(bytes)}/s";

    public static string Eta(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0 || seconds > 8640000) return "Unknown";

        var t = TimeSpan.FromSeconds(Math.Ceiling(seconds));

        if (t.TotalSeconds < 60) return t.Seconds == 1 ? "1 second" : $"{t.Seconds} seconds";
        if (t.TotalMinutes < 60) return $"{t.Minutes} min {t.Seconds} sec";
        return $"{(int)t.TotalHours} hr {t.Minutes} min";
    }

    public static string TypeOf(string name) => Path.GetExtension(name).TrimStart('.').ToLowerInvariant();

    static bool Allowed(char c) => !"<>:\"/\\|?*".Contains(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format; // Format can reverse a name

    public static string SafeName(string? name)
    {
        string clean = new string([.. (name ?? "").Where(Allowed)]).Trim().TrimEnd('.', ' ');

        if (clean.Length == 0) return "download";
        if (Reserved.Contains(clean.Split('.')[0].TrimEnd().ToUpperInvariant())) clean = "_" + clean; // DOS never dies
        if (clean.Length <= 180) return clean;

        string type = Path.GetExtension(clean) is { Length: <= 20 } t ? t : "";
        return clean[..(180 - type.Length)].TrimEnd('.', ' ') + type;
    }

    public static string FreeName(string path)
    {
        string dir = Path.GetDirectoryName(path)!, stem = Path.GetFileNameWithoutExtension(path), type = Path.GetExtension(path);
        int n = 2;

        if (!Path.Exists(path)) return path;
        while (Path.Exists(Path.Combine(dir, $"{stem}({n}){type}"))) n++; // in: name taken, out: name free

        return Path.Combine(dir, $"{stem}({n}){type}");
    }

    public static T Load<T>(string path) where T : new()
    {
        if (!File.Exists(path)) return new T();

        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? new T(); }
        catch (JsonException e) { Debug($"{path} is corrupt: {e.Message}"); File.Copy(path, path + ".bad", true); return new T(); } // keep the body for autopsy
    }

    public static void Save<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using (var file = new FileStream(path + ".tmp", FileMode.Create)) { JsonSerializer.Serialize(file, data, Json); file.Flush(true); }
        File.Move(path + ".tmp", path, true); // old or new, never half
    }

    public static T Clone<T>(T data) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(data, Json), Json)!;
}
