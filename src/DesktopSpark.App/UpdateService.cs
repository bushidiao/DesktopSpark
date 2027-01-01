using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace DesktopSpark.App;

/// <summary>
/// Nightly-update plumbing for the app-settings dialog. The rolling `nightly` GitHub
/// release (deleted + recreated every night) is the only feed: its publish time is
/// compared against the on-disk exe write time (newer = update available). The matching
/// asset zip (self-contained when the running install ships hostfxr, framework-dependent
/// otherwise) is extracted to a temp staging dir and copied over the install dir by a
/// detached updater script, because the running exe/dlls stay locked until this process
/// exits; the script then relaunches the exe.
/// </summary>
public static class UpdateService
{
    private const string RepoApi = "https://api.github.com/repos/bushidiao/DesktopSpark";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    static UpdateService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopSpark");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <param name="IsNewer">Release published after the on-disk exe was written.</param>
    public sealed record ReleaseInfo(string Tag, DateTime PublishedUtc, string AssetName, string AssetUrl, bool IsNewer);

    /// <summary>Returns the newest `nightly` release info, or null when the release/asset is missing.</summary>
    public static async Task<ReleaseInfo?> CheckAsync()
    {
        using HttpResponseMessage resp = await Http.GetAsync($"{RepoApi}/releases/tags/nightly");
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        JsonElement root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString()!;
        DateTime published = DateTimeOffset
            .Parse(root.GetProperty("published_at").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            .UtcDateTime;

        bool selfContained = File.Exists(Path.Combine(AppContext.BaseDirectory, "hostfxr.dll"));
        string? assetName = null;
        string? assetUrl = null;
        foreach (JsonElement asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString()!;
            if (name.Contains("self-contained") == selfContained)
            {
                assetName = name;
                assetUrl = asset.GetProperty("browser_download_url").GetString()!;
                break;
            }
        }

        if (assetUrl is null)
        {
            return null;
        }

        DateTime local = File.GetLastWriteTimeUtc(Environment.ProcessPath!);
        return new ReleaseInfo(tag, published, assetName!, assetUrl!, published > local);
    }

    /// <summary>Downloads + extracts the asset and starts the detached replace-and-relaunch script.</summary>
    public static async Task InstallAsync(ReleaseInfo info)
    {
        string staging = Path.Combine(Path.GetTempPath(), "desktopspark-update");
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, true);
        }
        Directory.CreateDirectory(staging);

        byte[] zip = await Http.GetByteArrayAsync(info.AssetUrl);
        string zipPath = Path.Combine(staging, "pkg.zip");
        await File.WriteAllBytesAsync(zipPath, zip);
        string appDir = Path.Combine(staging, "app");
        ZipFile.ExtractToDirectory(zipPath, appDir);

        string basedir = AppContext.BaseDirectory;
        int pid = Environment.ProcessId;
        string cmdPath = Path.Combine(staging, "update.cmd");
        File.WriteAllText(cmdPath, string.Join(Environment.NewLine,
            "@echo off",
            ":wait",
            $"tasklist /FI \"PID eq {pid}\" /NH | find \"{pid}\" >nul",
            "if not errorlevel 1 (ping -n 2 127.0.0.1 >nul & goto wait)",
            $"xcopy /y /q \"{Path.Combine(appDir, "*")}\" \"{basedir}\" >nul",
            $"start \"\" \"{Path.Combine(basedir, "DesktopSpark.App.exe")}\"",
            $"rd /s /q \"{staging}\"",
            ""));
        Process.Start(new ProcessStartInfo(cmdPath) { CreateNoWindow = true, UseShellExecute = false });
    }
}