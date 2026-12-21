using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using HarmonyLib;

namespace KarlsonMP
{
    public class Loader
    {
        public static MonoHooks monoHooks;
        public static Harmony harmony;
        public static string KMP_ROOT;

        public static void Start()
        {
            KMP_ROOT = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Loadson", "KarlsonMP");
            // here we are in Managers.Start already
            if (File.Exists(Path.Combine(KMP_ROOT, $"KarlsonMP.log")))
                File.Delete(Path.Combine(KMP_ROOT, $"KarlsonMP.log"));

            Application.logMessageReceived += (a, b, c) =>
            {
                if (c != LogType.Log)
                    KMP_Console.Log("[Unity] " + a + " " + b);
            };

            // harmony
            harmony = new Harmony("karlsonmp");
            try
            {
                harmony.PatchAll();
                SafePatches.Apply(harmony); // jump / look hooks, these fail softly
            }
            catch (Exception e)
            {
                KMP_Console.Log("[Harmony] " + e.ToString());
                new GameObject("LoaderError").AddComponent<LoaderError>().message
                    = "<size=35><color=red>Failed to apply Harmony patches:</color></size>\n" + e.ToString() +
                    "\n\n<size=24>Your Karlson's <b>Assembly-CSharp.dll</b> may be modified.\nTry reinstalling that file or Karlson entirely.</size>";
                return;
            }

            GameObject mhooks = new GameObject("MonoHooks");
            monoHooks = mhooks.AddComponent<MonoHooks>();
            UnityEngine.Object.DontDestroyOnLoad(mhooks);

            // register console commands
            KMP_Console.commands.Add("fpslimit", (args) =>
            {
                if (args.Length != 2) KMP_Console.Log("fpslimit [limit] - set fps limit", true);
                else if (!int.TryParse(args[1], out int val)) KMP_Console.Log("fpslimit [limit] - set fps limit", true);
                else
                {
                    Application.targetFrameRate = val;
                }
            });
            KMP_Console.commands.Add("fov", (args) =>
            {
                if (args.Length != 2) KMP_Console.Log("fov [value] - set fov", true);
                else if (!int.TryParse(args[1], out int val)) KMP_Console.Log("fov [value] - set fov", true);
                else
                {
                    GameState.Instance.SetFov(val);
                }
            });
            KMP_Console.commands.Add("clear", (args) =>
            {
                KMP_Console.ClearScreen();
            });
            KMP_Console.commands.Add("cc", (args) =>
            {
                PlaytimeLogic.ClearChat();
            });
            KMP_Console.commands.Add("playercolor", (args) =>
            {
                if (args.Length != 2) { KMP_Console.Log("playercolor <#rrggbb|default> - your color in FFA and Race (now: " + (PlayerColors.Mine.Length == 0 ? "default" : PlayerColors.Mine) + ")", true); return; }
                if (args[1] == "default") { PlayerColors.Pick(""); return; }
                string hex = PlayerColors.Normalize(args[1]);
                if (hex == null) { KMP_Console.Log("<color=red>Not a color.</color> Use something like #ff00aa", true); return; }
                PlayerColors.Pick(hex);
                KMP_Console.Log("Player color set to " + hex, true);
            });
            KMP_Console.commands.Add("updatechannel", (args) =>
            {
                // read by the Preloader when the game starts: beta = deploy-beta branch, stable = deploy branch
                string file = Path.Combine(KMP_ROOT, "update-channel.txt");
                string now = File.Exists(file) && File.ReadAllText(file).Trim().ToLowerInvariant() == "beta" ? "beta" : "stable";
                if (args.Length != 2 || (args[1] != "beta" && args[1] != "stable"))
                {
                    KMP_Console.Log("updatechannel <stable|beta> - which version auto-update downloads (now: " + now + ")", true);
                    if (File.Exists(Path.Combine(KMP_ROOT, "no-autoupdate.txt")))
                        KMP_Console.Log("<color=yellow>no-autoupdate.txt exists, so auto-update is off right now.</color>", true);
                    return;
                }
                if (args[1] == "beta") File.WriteAllText(file, "beta");
                else if (File.Exists(file)) File.Delete(file);
                KMP_Console.Log("Update channel set to " + args[1] + ". Restart the game to download it.", true);
            });
            KMP_Console.commands.Add("sv", (args) =>
            {
                // force a line to the server, even if it has the same name as one of ours (sv exit, sv cmds)
                if (args.Length <= 1) { KMP_Console.Log("sv <server command> - run a server command (admins), the reply shows up here", true); return; }
                if (!KMP_Console.SendRemote(string.Join(" ", args.Skip(1))))
                    KMP_Console.Log("<color=red>Not connected to a server.</color>", true);
            });
            KMP_Console.commands.Add("say", (args) =>
            {
                if (args.Length <= 1)
                {
                    KMP_Console.Log("say [text]", true);
                    return;
                }
                ClientSend.ChatMessage(string.Join(" ", args.Skip(1)));
            });
            KMP_Console.commands.Add("bind", (args) =>
            {
                if (args.Length <= 1)
                {
                    KMP_Console.Log("<color=yellow>bind [key] [command]</color> OR <color=yellow>bind [key]</color> to remove a bind", true);
                    return;
                }
                if (KMP_Console.binds.ContainsKey(args[1]))
                    KMP_Console.binds.Remove(args[1]);
                if (args.Length > 2)
                    KMP_Console.binds.Add(args[1], string.Join(" ", args.Skip(2)));
            });

            KMP_Console.commands.Add("show", (args) =>
            {
                if (args.Length != 3)
                {
                    KMP_Console.Log("show [fps|speed] [0|1]", true);
                    return;
                }
                if (args[1] == "fps")
                    UnityEngine.Object.FindObjectOfType<Debug>().fpsOn = args[2] == "1";
                if (args[1] == "speed")
                    UnityEngine.Object.FindObjectOfType<Debug>().speedOn = args[2] == "1";
            });
            PlaytimeLogic.Crosshair.LoadColor();
            PlayerColors.Load();
            KMP_Console.commands.Add("crosshair", (args) =>
            {
                // crosshair color <#hex | r g b [a]>  (0-255)
                if (args.Length >= 3 && args[1] == "color")
                {
                    Color c;
                    if (args.Length == 3 && ColorUtility.TryParseHtmlString(args[2].StartsWith("#") ? args[2] : "#" + args[2], out c))
                        PlaytimeLogic.Crosshair.SetColor(c);
                    else if ((args.Length == 5 || args.Length == 6)
                        && byte.TryParse(args[2], out byte r) && byte.TryParse(args[3], out byte g) && byte.TryParse(args[4], out byte b))
                    {
                        byte a = 255;
                        if (args.Length == 6 && !byte.TryParse(args[5], out a))
                        {
                            KMP_Console.Log("crosshair color [#hex | r g b [a]] (0-255)", true);
                            return;
                        }
                        PlaytimeLogic.Crosshair.SetColor(new Color32(r, g, b, a));
                    }
                    else
                        KMP_Console.Log("crosshair color [#hex | r g b [a]] (0-255)", true);
                    return;
                }
                if (args.Length != 3)
                {
                    KMP_Console.Log("crosshair [len|gap|thick|hitmarker|damage] [value]", true);
                    KMP_Console.Log("crosshair color [#hex | r g b [a]] (0-255)", true);
                    return;
                }
                if (args[1] == "len")
                    PlaytimeLogic.Crosshair.SetLen(float.Parse(args[2]));
                if (args[1] == "gap")
                    PlaytimeLogic.Crosshair.SetGap(float.Parse(args[2]));
                if (args[1] == "thick")
                    PlaytimeLogic.Crosshair.SetThick(float.Parse(args[2]));
                if (args[1] == "hitmarker")
                    Inventory.EnableHitmarker = args[2] == "1";
                if (args[1] == "damage")
                    Inventory.ShowDamage = args[2] == "1";
            });

            KMP_Console.commands.Add("connect", (args) =>
            {
                if (args.Length != 2)
                {
                    KMP_Console.Log("connect [address]", true);
                    return;
                }
                ServerBrowser.Connect(args[1]);
            });
            KMP_Console.commands.Add("disconnect", (args) => PlaytimeLogic.DisconnectToBrowser());
            KMP_Console.commands.Add("exit", (args) => Application.Quit());

            // convars
            KMP_Console.convars.Add("cl_interp", KEngine.cl_interp);
            KMP_Console.convars.Add("cl_extrapolate", KEngine.cl_extrapolate);

            // enumerator commands
            KMP_Console.commands.Add("cvars", (args) =>
            {
                KMP_Console.Log("List of ConVars:", true);
                foreach (var c in KMP_Console.convars)
                    KMP_Console.Log(c.Key, true);
            });
            KMP_Console.commands.Add("cmds", (args) =>
            {
                KMP_Console.Log("List of commands:", true);
                foreach (var c in KMP_Console.commands)
                    KMP_Console.Log(c.Key, true);
                KMP_Console.Log("Anything else goes to the server (admin commands like kick, ban, give, loadout, votes, clearchat...). <color=yellow>sv cmds</color> lists them.", true);
            });

            Hook_Managers_Start.Run();
        }

        // https://stackoverflow.com/questions/12756302/resolving-an-ip-address-from-dns-in-c-sharp
        public static IPAddress ToIPAddress(string hostNameOrAddress, bool favorIpV6 = false)
        {
            var favoredFamily = favorIpV6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork;
            var addrs = Dns.GetHostAddresses(hostNameOrAddress);
            return addrs.FirstOrDefault(addr => addr.AddressFamily == favoredFamily)
                   ??
                   addrs.FirstOrDefault();
        }

        public class LoaderError : MonoBehaviour
        {
            public string message;
            public void OnGUI()
            {
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.blackTexture);
                GUI.Label(new Rect(0, 0, Screen.width, Screen.height), message);
                if (GUI.Button(new Rect(Screen.width - 105, Screen.height - 55, 100, 50), "Exit"))
                    Application.Quit();
            }
        }
    }
}
