using System.Runtime.CompilerServices;
using System.Reflection;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ServerKMP
{
    /// <summary>
    /// Keeps the server up to date from the GitHub releases of the repo (Config.UPDATE_REPO).
    /// A release needs an asset per platform: BetterKarlsonMP-server-linux-x64.tar.gz, -linux-arm64.tar.gz, -win-x64.zip
    /// (installer/package-server.sh makes them), each holding ServerNET_CORE(.exe), Gamemodes/*.dll and version.txt.
    ///
    /// - On start (before anyone can join) it checks and, if there's a newer release, installs it and restarts.
    /// - After that it checks every hour; a found update is installed as soon as nobody's online.
    /// - 'update' in the console checks now, 'update now' restarts even with people online.
    /// - update_channel=beta also takes prereleases. autoupdate=false turns it all off.
    /// Only GitHub's sha256 for the asset is trusted: no digest, no install. config, adminpass, bans, loadouts etc. are never touched.
    /// Only works for the published single file server (not 'dotnet ServerNET_CORE.dll').
    /// </summary>
    public static class AutoUpdate
    {
        static string? exePath;
        static string ExeDir => Path.GetDirectoryName(exePath!)!;
        static string VersionFile => Path.Combine(ExeDir, "version.txt");
        public static string CurrentVersion { get; private set; } = "unknown";

        // found by the background check, installed by Tick on the main thread
        static volatile string? availableTag;
        static string? availableUrl, availableDigest;
        static DateTime nextCheck = DateTime.MaxValue;
        static DateTime? forcedRestartAt;
        static int busy;
        static volatile bool manual; // 'update' typed: install even with autoupdate=false

        static string? Rid()
        {
            var arch = RuntimeInformation.OSArchitecture;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return arch == Architecture.X64 ? "win-x64" : null;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return arch == Architecture.X64 ? "linux-x64" : arch == Architecture.Arm64 ? "linux-arm64" : null;
            return null;
        }
        static string AssetName(string rid) => $"BetterKarlsonMP-server-{rid}" + (rid.StartsWith("win") ? ".zip" : ".tar.gz");

        static void Log(string msg) => Console.WriteLine("[UPDATE] " + msg);

        /// <summary>Called first thing in Main, before networking starts.</summary>
        public static void Startup()
        {
            exePath = Environment.ProcessPath;
            string name = Path.GetFileNameWithoutExtension(exePath ?? "");
            if (exePath == null || !name.Equals("ServerNET_CORE", StringComparison.OrdinalIgnoreCase))
            {
                exePath = null;
                return; // 'dotnet ServerNET_CORE.dll' (a dev build): nothing to update
            }
            if (File.Exists(Path.Combine(ExeDir, "ServerNET_CORE.dll")) || !File.Exists(VersionFile))
            {
                // built yourself (dotnet build / publish): no version.txt, so don't "update" it back to an older release
                Log("self-built server (no version.txt next to it), auto-update off. Release servers have one.");
                exePath = null;
                return;
            }
            try { CurrentVersion = File.ReadAllText(VersionFile).Trim(); } catch { }
            try { if (File.Exists(exePath + ".old")) File.Delete(exePath + ".old"); } catch { } // left over from the last update (Windows can't delete it while it runs)
            Log($"version {CurrentVersion}, channel {Config.UPDATE_CHANNEL}" + (Config.AUTO_UPDATE ? "" : ", auto-update off (autoupdate=false in config)"));
            if (!Config.AUTO_UPDATE) return;
            if (Rid() == null) { Log("no ready-made server for this platform, auto-update off"); exePath = null; return; }
            try
            {
                if (CheckAsync().Wait(TimeSpan.FromSeconds(30)) && availableTag != null)
                    InstallAndRestart();
            }
            catch (Exception e) { Log("couldn't check for updates, starting anyway: " + Inner(e).Message); }
            nextCheck = DateTime.Now.AddHours(1);
        }

        /// <summary>v1.2.0 &gt; v1.2.0-beta.3 &gt; v1.2.0-beta.2 &gt; v1.1.0. A tag that isn't a version counts as older than anything.</summary>
        public static int CompareVersions(string a, string b)
        {
            static (int[]? core, string pre) Parse(string v)
            {
                v = v.Trim().TrimStart('v', 'V');
                int dash = v.IndexOf('-');
                string core = dash < 0 ? v : v.Substring(0, dash), pre = dash < 0 ? "" : v.Substring(dash + 1);
                var parts = core.Split('.');
                var nums = new int[4];
                if (parts.Length < 2 || parts.Length > 4) return (null, "");
                for (int i = 0; i < parts.Length; i++) if (!int.TryParse(parts[i], out nums[i])) return (null, "");
                return (nums, pre);
            }
            var (ac, ap) = Parse(a);
            var (bc, bp) = Parse(b);
            if (ac == null || bc == null) return ac == null ? (bc == null ? 0 : -1) : 1;
            for (int i = 0; i < 4; i++) if (ac[i] != bc[i]) return ac[i].CompareTo(bc[i]);
            if (ap == bp) return 0;
            if (ap.Length == 0) return 1; // a release beats its own betas
            if (bp.Length == 0) return -1;
            var x = ap.Split('.'); var y = bp.Split('.');
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                bool xn = int.TryParse(x[i], out int xi), yn = int.TryParse(y[i], out int yi);
                int c = xn && yn ? xi.CompareTo(yi) : xn ? -1 : yn ? 1 : string.CompareOrdinal(x[i], y[i]);
                if (c != 0) return c;
            }
            return x.Length.CompareTo(y.Length);
        }

        static Exception Inner(Exception e) => e is AggregateException a && a.InnerException != null ? Inner(a.InnerException) : e;

        static HttpClient Http()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("BetterKarlsonMP-server-updater");
            return h;
        }

        /// <summary>Looks at the releases. Sets availableTag if there's one newer than what's installed.</summary>
        static async Task CheckAsync()
        {
            string rid = Rid()!, asset = AssetName(rid);
            using var http = Http();
            var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Config.UPDATE_REPO}/releases?per_page=30");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            bool beta = Config.UPDATE_CHANNEL == "beta";
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.GetProperty("draft").GetBoolean()) continue;
                if (rel.GetProperty("prerelease").GetBoolean() && !beta) continue;
                string tag = rel.GetProperty("tag_name").GetString() ?? "";
                var a = rel.GetProperty("assets").EnumerateArray().FirstOrDefault(x => x.GetProperty("name").GetString() == asset);
                if (a.ValueKind != JsonValueKind.Object) continue; // this release has no server for us, look further back
                if (tag == CurrentVersion) { availableTag = null; Log($"up to date ({tag})"); return; }
                if (CompareVersions(tag, CurrentVersion) <= 0)
                {
                    // never go backwards (a beta server with update_channel=stable would otherwise "update" to the older stable one)
                    availableTag = null;
                    Log($"up to date ({CurrentVersion}, newest on the {Config.UPDATE_CHANNEL} channel is {tag})");
                    return;
                }
                string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                if (digest == null || !digest.StartsWith("sha256:")) { Log($"{tag} has no checksum on GitHub, not installing it"); return; }
                availableUrl = a.GetProperty("browser_download_url").GetString();
                availableDigest = digest.Substring(7).ToLowerInvariant();
                if (availableTag != tag) Log($"{tag} is out (you have {CurrentVersion})");
                availableTag = tag;
                return;
            }
            Log("no release with a server for " + rid + (beta ? "" : " (update_channel=beta also looks at prereleases)"));
        }

        /// <summary>Main loop: hourly check in the background, install once the server is empty.</summary>
        public static void Tick()
        {
            if (exePath == null || !Config.AUTO_UPDATE && !manual && forcedRestartAt == null) return;
            if (Config.AUTO_UPDATE && DateTime.Now >= nextCheck && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
            {
                nextCheck = DateTime.Now.AddHours(1);
                Task.Run(async () =>
                {
                    try { await CheckAsync(); }
                    catch (Exception e) { Log("check failed: " + Inner(e).Message); }
                    finally { busy = 0; }
                });
            }
            if (availableTag == null || busy == 1) return;
            bool empty = NetworkManager.registeredOnGamemode.Count == 0;
            if (empty || (forcedRestartAt != null && DateTime.Now >= forcedRestartAt))
            {
                Log(empty ? "nobody's online, installing " + availableTag : "installing " + availableTag);
                try { NetworkManager.Exit(); } catch { }
                InstallAndRestart();
            }
        }

        /// <summary>The 'update' console command.</summary>
        public static string Command(string[] args)
        {
            if (exePath == null) return "Auto-update only works for the ready-made server (ServerNET_CORE / ServerNET_CORE.exe from a release).";
            bool now = args.Length > 1 && args[1].Equals("now", StringComparison.OrdinalIgnoreCase);
            if (now && availableTag != null)
            {
                forcedRestartAt = DateTime.Now.AddSeconds(5);
                new GamemodeApi.MessageServerToClient.MessageChatMessage("<color=#ff7a1a><b>The server restarts for an update in 5 seconds, rejoin in a minute.</b></color>").SendToAll();
                return $"Installing {availableTag} and restarting in 5 seconds.";
            }
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return "Already checking.";
            manual = true;
            Task.Run(async () =>
            {
                try
                {
                    await CheckAsync();
                    if (availableTag != null)
                        Log(NetworkManager.registeredOnGamemode.Count == 0 ? "installing it now"
                            : $"{NetworkManager.registeredOnGamemode.Count} players online: it installs when the server is empty, or type 'update now'");
                }
                catch (Exception e) { Log("check failed: " + Inner(e).Message); }
                finally { busy = 0; }
            });
            return $"Checking for updates (you have {CurrentVersion}, channel {Config.UPDATE_CHANNEL})...";
        }

        static void InstallAndRestart()
        {
            string tag = availableTag!;
            string work = Path.Combine(ExeDir, ".update");
            try
            {
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                Log($"downloading {tag}...");
                byte[] data;
                using (var http = Http()) data = http.GetByteArrayAsync(availableUrl).GetAwaiter().GetResult();
                string hash = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
                if (hash != availableDigest) throw new Exception("the download doesn't match GitHub's checksum");

                string files = Path.Combine(work, "files");
                Directory.CreateDirectory(files);
                using (var ms = new MemoryStream(data))
                {
                    if (Rid()!.StartsWith("win")) ZipFile.ExtractToDirectory(ms, files);
                    else
                    {
                        using var gz = new GZipStream(ms, CompressionMode.Decompress);
                        System.Formats.Tar.TarFile.ExtractToDirectory(gz, files, true);
                    }
                }
                string newExe = Path.Combine(files, Path.GetFileName(exePath!));
                if (!File.Exists(newExe)) throw new Exception("the download has no " + Path.GetFileName(exePath!));

                // gamemodes: next to the loaded ones (they're read into memory, so the files aren't locked)
                string gmFrom = Path.Combine(files, "Gamemodes"), gmTo = Path.Combine(Directory.GetCurrentDirectory(), "Gamemodes");
                if (Directory.Exists(gmFrom))
                {
                    Directory.CreateDirectory(gmTo);
                    foreach (var dll in Directory.GetFiles(gmFrom, "*.dll"))
                        File.Copy(dll, Path.Combine(gmTo, Path.GetFileName(dll)), true);
                }
                // a single file server reads its own parts from its exe the first time they're used,
                // so everything the restart needs has to be loaded BEFORE the exe gets swapped
                PreloadRestart();
                // the server itself: a running program can be renamed (Linux and Windows), not overwritten
                File.Move(exePath!, exePath + ".old", true);
                File.Move(newExe, exePath!);
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(exePath!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                File.WriteAllText(VersionFile, tag);
                Log($"installed {tag}, restarting");
            }
            catch (Exception e)
            {
                Log("update failed, keeping " + CurrentVersion + ": " + Inner(e).Message);
                availableTag = null;
                forcedRestartAt = null;
                try { if (!File.Exists(exePath!) && File.Exists(exePath + ".old")) File.Move(exePath + ".old", exePath!); } catch { }
                return;
            }
            finally { try { Directory.Delete(work, true); } catch { } }
            try { Restart(); }
            catch (Exception e)
            {
                // the new version is installed, this old process can't safely keep going (its exe is gone)
                Log("installed, but couldn't restart by itself (" + Inner(e).Message + "). Start the server again.");
                Environment.Exit(1);
            }
        }

        static void PreloadRestart()
        {
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            RuntimeHelpers.PrepareMethod(typeof(AutoUpdate).GetMethod(nameof(Restart), flags)!.MethodHandle);
            if (!OperatingSystem.IsWindows()) Marshal.Prelink(typeof(AutoUpdate).GetMethod(nameof(execv), flags)!);
            _ = Process.GetCurrentProcess().Id;
            _ = new ProcessStartInfo("x");
            _ = Environment.GetCommandLineArgs().Skip(1).ToArray();
        }

        [DllImport("libc", SetLastError = true)]
        static extern int execv(string path, string?[] argv);

        static void Restart()
        {
            string[] args = Environment.GetCommandLineArgs().Skip(1).ToArray();
            Console.Out.Flush();
            if (!OperatingSystem.IsWindows())
            {
                // become the new version in place: same process, same terminal / tmux / service
                var argv = new string?[args.Length + 2];
                argv[0] = exePath;
                Array.Copy(args, 0, argv, 1, args.Length);
                try { execv(exePath!, argv); } catch (Exception e) { Log("exec failed: " + e.Message); }
                Log("couldn't restart in place, starting it as a new process");
            }
            // Windows: start the new version in its own window and close this one
            // (sharing this console would leave two programs reading the same keyboard input)
            bool win = OperatingSystem.IsWindows();
            var psi = new ProcessStartInfo(exePath!) { UseShellExecute = win, WorkingDirectory = Directory.GetCurrentDirectory() };
            foreach (var a in args) psi.ArgumentList.Add(a);
            var p = Process.Start(psi);
            if (!win && p != null) { p.WaitForExit(); Environment.Exit(p.ExitCode); } // Linux fallback: keep this terminal attached
            Environment.Exit(0);
        }
    }
}
