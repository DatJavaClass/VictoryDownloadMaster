/* File Name: FileNamer | Creator: VDM | Associated Files: Downloader, DownloadQueue, Toolbox | Exposed Vars: None | Exposed Funcs: NameOf, FromUrl | Desc: Works out a friendly file name from the server's answer or the link. */
namespace VDM.Engine;

public static class FileNamer
{
    static readonly string[] Scripts = ["", "php", "asp", "aspx", "cgi", "jsp", "do", "ashx"]; // pages, not file types

    static string TypeFor(string? media) => media switch
    {
        // in: media type, out: usual file ending
        "text/html" => "html",
        "text/plain" => "txt",
        "text/csv" => "csv",
        "application/pdf" => "pdf",
        "application/zip" or "application/x-zip-compressed" => "zip",
        "application/json" => "json",
        "application/x-msdownload" => "exe",
        "image/jpeg" => "jpg",
        "image/png" => "png",
        "image/gif" => "gif",
        "image/webp" => "webp",
        "image/svg+xml" => "svg",
        "video/mp4" => "mp4",
        "video/webm" => "webm",
        "audio/mpeg" => "mp3",
        _ => "",
    };

    public static string FromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var link)) return "download";

        string last = Uri.UnescapeDataString(link.AbsolutePath.TrimEnd('/').Split('/')[^1]);
        return Toolbox.SafeName(last == "" ? link.Host.Replace('.', '-') : last); // example-com, not a .com file
    }

    public static string NameOf(HttpResponseMessage reply, string url)
    {
        var given = reply.Content.Headers.ContentDisposition;
        string name = (given?.FileNameStar ?? given?.FileName ?? "").Trim('"', ' '), type = TypeFor(reply.Content.Headers.ContentType?.MediaType);

        if (name != "") return Toolbox.SafeName(name.Split('/', '\\')[^1]); // no sneaky folders

        name = FromUrl(url);
        return type != "" && Scripts.Contains(Toolbox.TypeOf(name)) ? $"{name}.{type}" : name;
    }
}
