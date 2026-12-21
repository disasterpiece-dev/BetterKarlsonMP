using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Preloader
{
    public class Entrypoint
    {
        /// <summary>Kept for anything that still reads it. The updater uses <see cref="UpdateConfig.Endpoint"/>.</summary>
        public const string API_ENDPOINT = UpdateConfig.Endpoint;
        public static Harmony harmony;
        static string LOADSON_ROOT;

        static volatile bool checking = true;
        static volatile int filesDl = 0, filesToDl = 0;
        static volatile string status = "";
        static string channelLabel = "stable";

        // Preloader entrypoint
        public static void Start()
        {
            LOADSON_ROOT = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Loadson");
            harmony = new Harmony("preloader");
            harmony.PatchAll();
        }

        // After game initialized
        static GameObject go;
        static Texture2D grayTx;
        public static void PostLoad()
        {
            ForcedCultureInfo.Install();
            grayTx = new Texture2D(1, 1);
            grayTx.SetPixel(0, 0, new Color(35f / 255f, 31f / 255f, 32f / 255f));
            grayTx.Apply();

            go = new GameObject("Preloader");
            go.AddComponent<PreloaderBehaviour>();

            string kmpDir = Path.Combine(LOADSON_ROOT, "KarlsonMP");
            channelLabel = UpdateConfig.Channel(kmpDir);
            if (!UpdateConfig.Configured)
            {
                Log("auto-update off: no update address set in UpdateConfig.cs");
                PostUpdate();
                return;
            }
            if (File.Exists(Path.Combine(kmpDir, "no-autoupdate.txt")))
            {
                Log("auto-update off: no-autoupdate.txt exists (using the files that are installed)");
                PostUpdate();
                return;
            }
            new Thread(() =>
            {
                try { RunUpdate(kmpDir); }
                catch (Exception e)
                {
                    // no internet, GitHub down, whatever: start with what's installed instead of hanging
                    Log("update failed, starting with the installed files: " + e.Message);
                    status = "Couldn't check for updates, starting anyway";
                    filesToDl = filesDl = 0;
                }
                checking = false;
            }) { IsBackground = true }.Start();
        }

        /// <summary>
        /// Download &lt;endpoint&gt;/hashmap ("file:sha256" per line), then every listed file whose hash differs from the installed one.
        /// HTTPS certificates are checked (the old updater turned that off, which let anyone on the network swap the DLLs).
        /// Every download is checked against its hash before it replaces anything.
        /// </summary>
        static void RunUpdate(string kmpDir)
        {
            // Unity's Mono doesn't always enable TLS 1.2 by default, GitHub needs it
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            Directory.CreateDirectory(kmpDir);
            string endpoint = UpdateConfig.EndpointFor(kmpDir);
            Log("update channel: " + UpdateConfig.Channel(kmpDir) + " (" + endpoint + ")");
            string hashmap = Encoding.UTF8.GetString(Download(endpoint + "/hashmap"));
            var toUpdate = new List<KeyValuePair<string, string>>();
            foreach (var rawLine in hashmap.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string file = line.Substring(0, colon).Trim(), hash = line.Substring(colon + 1).Trim().ToLowerInvariant();
                if (!SafeName(file) || hash.Length != 64) { Log("skipping bad hashmap line: " + line); continue; }
                string local = Path.Combine(kmpDir, file);
                if (File.Exists(local) && Sha256(File.ReadAllBytes(local)) == hash) continue;
                if (file.Equals("Preloader.dll", StringComparison.OrdinalIgnoreCase))
                {
                    // we ARE Preloader.dll, it's loaded and can't replace itself. The installer updates it.
                    Log("a newer Preloader.dll is available: run the installer again to get it");
                    continue;
                }
                toUpdate.Add(new KeyValuePair<string, string>(file, hash));
            }
            filesToDl = toUpdate.Count;
            checking = false;
            foreach (var f in toUpdate)
            {
                byte[] data = Download(endpoint + "/files/" + f.Key);
                if (Sha256(data) != f.Value)
                    throw new Exception(f.Key + " didn't match its hash (download broken or the deploy is half done), not installing it");
                string dest = Path.Combine(kmpDir, f.Key), tmp = dest + ".download";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                Log("updated " + f.Key);
                ++filesDl;
            }
            if (toUpdate.Count == 0) Log("up to date");
        }

        static byte[] Download(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;
            req.UserAgent = "KarlsonMP-Updater";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        /// <summary>Plain file names only: no folders, no "..", so a bad hashmap can't write outside the KarlsonMP folder.</summary>
        static bool SafeName(string f)
        {
            if (f.Length == 0 || f.Length > 100 || f.Contains("..")) return false;
            foreach (char c in f)
                if (!(char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')) return false;
            return true;
        }

        static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        static void Log(string msg)
        {
            try
            {
                UnityEngine.Debug.Log("[KMP Updater] " + msg);
                string dir = Path.Combine(LOADSON_ROOT, "KarlsonMP");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "update-log.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + Environment.NewLine);
            }
            catch { }
        }

        // After updater ran
        static bool ran = false;
        static float failShownUntil = -1f;
        public static void PostUpdate()
        {
            if (ran) return;
            ran = true;
            UnityEngine.Object.Destroy(go); // destroy our monobehaviour
            // load kmp
            var kmp = Assembly.LoadFrom(Path.Combine(LOADSON_ROOT, "KarlsonMP", "KarlsonMP.dll"));
            kmp.GetType("KarlsonMP.Loader").GetMethod("Start").Invoke(null, Array.Empty<object>());
        }

        // OnGUI, before our dll is loaded
        public static void OnGUI()
        {
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.width), grayTx, new Rect(0, 0, 1, 1));
            if (checking)
                GUI.Window(1, new Rect(Screen.width / 2 - 150, Screen.height / 2 - 30, 300, 65), (wid) =>
                {
                    GUI.Label(new Rect(5, 20, 300, 20), "Please wait..");
                    GUI.Label(new Rect(5, 40, 300, 20), channelLabel == "beta" ? "Checking for updates (beta)" : "Checking for updates");
                }, "KarlsonMP Updater");
            else if (filesDl == filesToDl)
            {
                if (status.Length > 0)
                {
                    // let people see that the update check failed for a moment
                    if (failShownUntil < 0f) failShownUntil = Time.realtimeSinceStartup + 2f;
                    if (Time.realtimeSinceStartup < failShownUntil)
                    {
                        GUI.Window(1, new Rect(Screen.width / 2 - 150, Screen.height / 2 - 30, 300, 65), (wid) =>
                        {
                            GUI.Label(new Rect(5, 20, 300, 20), status);
                            GUI.Label(new Rect(5, 40, 300, 20), "(details in KarlsonMP/update-log.txt)");
                        }, "KarlsonMP Updater");
                        return;
                    }
                }
                PostUpdate();
            }
            else
                GUI.Window(1, new Rect(Screen.width / 2 - 150, Screen.height / 2 - 30, 300, 65), (wid) =>
                {
                    GUI.Label(new Rect(5, 20, 300, 20), "Please wait, downloading files..");
                    GUI.Label(new Rect(5, 40, 300, 20), $"Progress: {filesDl} / {filesToDl}");
                }, "KarlsonMP Updater");
        }
    }

    public class PreloaderBehaviour : MonoBehaviour
    {
        public void OnGUI() => Entrypoint.OnGUI();
    }

    [HarmonyPatch(typeof(Managers), "Start")]
    public static class Managers_Start
    {
        public static bool Prefix(Managers __instance)
        {
            UnityEngine.Debug.Log("Detoured Managers.Start");
            UnityEngine.Object.DontDestroyOnLoad(__instance.gameObject);
            Time.timeScale = 1f;
            Application.targetFrameRate = 240;
            QualitySettings.vSyncCount = 0;

            AudioListener.volume = 0;
            AudioListener.pause = true;

            Entrypoint.PostLoad();
            return false;
        }
    }
}
