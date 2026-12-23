using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace CodeRain;

/// Looks for a newer release on GitHub at every start and once a day, and swaps this program for it.
static class Updater
{
    const string Latest = "https://api.github.com/repos/CopperArch/code-rain-wallpaper-windows-linux/releases/latest";
    static readonly string Exe = Environment.ProcessPath!, NewExe = Path.ChangeExtension(Exe, ".new.exe");
    static readonly SemaphoreSlim busy = new(1, 1);

    /// Releases are built with their tag's number. Anything else is somebody's own build, which stays as it is.
    public static readonly Version Current = typeof(Updater).Assembly.GetName().Version!;
    public static bool Released => Current.Major > 0;
    public static string Status { get; private set; } = "";
    /// Set once the new version is waiting beside this one, tried and ready to take over.
    public static volatile bool Ready;

    public static async Task Run(Action<string> log)
    {
        if (!Released) return;
        await Task.Delay(3000); // lets the wallpaper appear first, and the copy that installed this one end
        try { File.Delete(NewExe); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        while (!Ready)
        {
            bool reached = !Settings.For("").AutoUpdate || await Check(log);
            await Task.Delay(reached ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(5)); // at sign-in the network may not be up yet
        }
    }

    /// Returns whether GitHub could be reached.
    public static async Task<bool> Check(Action<string> log)
    {
        if (!Released) { Status = "This copy was built from source, so it does not update itself."; return true; }
        if (!await busy.WaitAsync(0)) return true;
        void Say(string text) { Status = text; log("Update: " + text); }
        try
        {
            Status = "Looking for a newer version…";
            using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("CodeRain");
            using var release = JsonDocument.Parse(await web.GetStringAsync(Latest));
            string tag = release.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v'), out var found) || Whole(found) <= Whole(Current)) { Say("This is the newest version."); return true; }

            string name = $"CodeRain-windows-{(RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")}.zip";
            var asset = release.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == name);
            if (asset.ValueKind == JsonValueKind.Undefined) { Say($"{tag} has no download for this PC yet."); return true; }
            Say($"Downloading {tag}…");
            byte[] zip = await web.GetByteArrayAsync(asset.GetProperty("browser_download_url").GetString());
            if (asset.GetProperty("digest").GetString() != "sha256:" + Convert.ToHexStringLower(SHA256.HashData(zip)))
            {
                Say($"The download of {tag} was damaged, so it was not installed.");
                return false;
            }
            using (var archive = new ZipArchive(new MemoryStream(zip)))
                archive.GetEntry("CodeRain.exe")!.ExtractToFile(NewExe, true);
            if (!await Works(NewExe)) { File.Delete(NewExe); Say($"{tag} does not run on this PC, so this version stays."); return true; }

            Say($"{tag} is ready. It takes over as soon as the settings are closed.");
            Ready = true;
            return true;
        }
        catch (HttpRequestException e) { Say("GitHub could not be reached: " + e.Message); return false; }
        catch (Exception e) { Say("Could not update: " + e.Message); return true; }
        finally { busy.Release(); }
    }

    static Version Whole(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    /// Lets the new version set up its graphics and leave again.
    static async Task<bool> Works(string exe)
    {
        using var test = Process.Start(new ProcessStartInfo(exe, "--self-test") { UseShellExecute = false })!;
        try { await test.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromMinutes(1)).Token); }
        catch (OperationCanceledException) { test.Kill(); await test.WaitForExitAsync(); }
        return test.ExitCode == 0;
    }

    /// The last thing this version does. A running single-file program still reads from its own file,
    /// so the new version waits for this one to end before it takes its place.
    public static void HandOver(Action<string> log)
    {
        try { Process.Start(new ProcessStartInfo(NewExe) { UseShellExecute = false, ArgumentList = { "--replace", Exe, Environment.ProcessId.ToString() } }); }
        catch (System.ComponentModel.Win32Exception e)
        {
            log("Update: the new version did not start, so the old one stays: " + e.Message);
            Process.Start(new ProcessStartInfo(Exe, "--no-update") { UseShellExecute = false });
        }
    }

    /// What the new version does first: puts itself where the old one was, and starts from there.
    public static void Replace(string target, int old, Action<string> log)
    {
        try { using var p = Process.GetProcessById(old); p.WaitForExit(30_000); } catch (ArgumentException) { } // already gone
        string[] args = { };
        for (int tries = 1; ; tries++)
        {
            try
            {
                File.Copy(Exe, target + ".tmp", true);
                File.Move(target + ".tmp", target, true);
                log($"Update: installed version {Current.ToString(3)}.");
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // virus scanners may hold a file for a moment
                if (tries < 10) { Thread.Sleep(1000); continue; }
                log("Update: could not replace the old version, so it stays: " + e.Message);
                args = new[] { "--no-update" }; // or it would try again straight away, for ever
                break;
            }
        }
        Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = false });
    }
}
