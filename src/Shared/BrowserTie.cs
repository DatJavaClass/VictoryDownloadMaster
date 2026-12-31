/* File Name: BrowserTie | Creator: VDM | Associated Files: BrowserLink, VDM.Link, VDM.Repair | Exposed Vars: HandedBack, DataFolder, Browsers | Exposed Funcs: PipeFor, Connect, Disconnect, Tied | Desc: The registry link between each browser and VDM. Shared by the app, the messenger and the repair tool. */
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace VDM.Shared;

static class BrowserTie
{
    const string Host = "com.vdm.link", Extension = "egeefhnaiaoofmfagefjeiebjgghllak", Own = @"Software\VDM"; // id comes from manifest key
    public static readonly string[] Browsers = [@"Google\Chrome", @"Microsoft\Edge", "Chromium"];

    public static string DataFolder => Environment.GetEnvironmentVariable("VDM_DATA") is { Length: > 0 } spot ? spot : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VDM");

    public static bool HandedBack
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Own); return key?.GetValue("HandedBack") is 1; }
        set { using var key = Registry.CurrentUser.CreateSubKey(Own); key.SetValue("HandedBack", value ? 1 : 0); }
    }

    static string Spot(string browser) => $@"Software\{browser}\NativeMessagingHosts\{Host}";

    public static string PipeFor(string dataFolder)
    {
        using var sha = SHA256.Create();

        return "VDM-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(dataFolder).ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
    }

    public static void Connect(string messenger, string dataFolder)
    {
        string card = Path.Combine(Directory.CreateDirectory(dataFolder).FullName, "browser link.json");

        File.WriteAllText(card, $$"""{ "name": "{{Host}}", "description": "Hands downloads to VDM", "path": "{{messenger.Replace(@"\", @"\\")}}", "type": "stdio", "allowed_origins": ["chrome-extension://{{Extension}}/"] }""");
        // in: each browser, out: all know VDM
        foreach (string browser in Browsers)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Spot(browser));
            key.SetValue("", card);
        }
    }

    public static void Disconnect() { foreach (string browser in Browsers) Registry.CurrentUser.DeleteSubKeyTree(Spot(browser), false); } // in: each browser, out: none know VDM

    public static bool Tied(string browser)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Spot(browser));

        return key?.GetValue("") is string card && File.Exists(card);
    }
}
