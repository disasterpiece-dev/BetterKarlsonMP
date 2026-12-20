using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// Player colors. The server sends colorPlayer with "yellow" / "red" / "blue" (the game's own textures, used by Tag)
    /// or "#rrggbb" (a color picked in Settings > Player, in gamemodes that allow it: FFA and Race).
    /// Your pick is saved and sent to the server (as "color #rrggbb") whenever the server says it takes colors (gamerule PlayerColors).
    /// Colors for players we haven't spawned yet are kept and put on when they show up.
    /// </summary>
    public static class PlayerColors
    {
        public static readonly (string name, string hex)[] Presets =
        {
            ("Default", ""), ("Red", "#e53935"), ("Orange", "#ff7a1a"), ("Gold", "#fbc02d"), ("Lime", "#9ccc65"), ("Green", "#2e7d32"),
            ("Cyan", "#26c6da"), ("Blue", "#1e66f5"), ("Purple", "#8e24aa"), ("Pink", "#ec407a"), ("White", "#f0f0f0"), ("Black", "#262626"),
        };

        public static string Mine { get; private set; } = "";
        public static bool ServerTakesColors { get; private set; }

        static string SaveFile => System.IO.Path.Combine(Loader.KMP_ROOT, "player_color.txt");
        static readonly Dictionary<ushort, string> wanted = new Dictionary<ushort, string>();

        public static void Load()
        {
            try
            {
                if (System.IO.File.Exists(SaveFile)) Mine = Normalize(System.IO.File.ReadAllText(SaveFile).Trim()) ?? "";
            }
            catch (Exception e) { KMP_Console.Log("[Color] couldn't load: " + e.Message, true); }
        }

        public static void Pick(string hex)
        {
            Mine = Normalize(hex) ?? "";
            try { System.IO.File.WriteAllText(SaveFile, Mine); } catch { }
            SendMine();
        }

        static void SendMine()
        {
            if (!ServerTakesColors || NetworkManager.client == null || !NetworkManager.client.IsConnected) return;
            string line = "color " + (Mine.Length == 0 ? "default" : Mine);
            // through the console channel when the server has it, so it doesn't show up in chat
            ClientSend.ChatMessage(KMP_Console.RemoteAvailable ? KMP_Console.RemoteMarker + line : "!" + line);
        }

        public static void SetServerTakesColors(bool yes)
        {
            bool was = ServerTakesColors;
            ServerTakesColors = yes;
            if (yes && !was) SendMine();
        }

        public static void Reset()
        {
            ServerTakesColors = false;
            wanted.Clear();
        }

        public static void Forget(ushort id) => wanted.Remove(id);

        /// <summary>"#abc" / "abc123" / "#ABC123" -> "#abc123", null if it's not a color.</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Trim().TrimStart('#').ToLowerInvariant();
            if (s.Length == 3) s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            if (s.Length != 6 || !s.All(Uri.IsHexDigit)) return null;
            return "#" + s;
        }

        public static Color ToColor(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        /// <summary>colorPlayer from the server.</summary>
        public static void Received(ushort who, string color)
        {
            if (NetworkManager.client != null && who == NetworkManager.client.Id) return; // we don't see our own body
            wanted[who] = color;
            var p = PlaytimeLogic.players.Find(x => x.id == who);
            if (p != null) Apply(p);
        }

        /// <summary>Put the color we got for this player on their model (call when the model is made).</summary>
        public static void Apply(Player p)
        {
            if (p == null || p.player == null || !wanted.TryGetValue(p.id, out string color)) return;
            try
            {
                var smr = p.player.transform.GetChild(1).GetComponent<SkinnedMeshRenderer>();
                if (smr == null) return;
                var mat = smr.material;
                var tex = KME_LevelPlayer.gameTex;
                switch (color)
                {
                    case "yellow": if (tex != null) mat.mainTexture = tex[5]; mat.color = Color.white; return;
                    case "blue": if (tex != null) mat.mainTexture = tex[7]; mat.color = Color.white; return;
                    case "red": if (tex != null) mat.mainTexture = tex[9]; mat.color = Color.white; return;
                }
                string hex = Normalize(color);
                if (hex == null) return;
                // the white prototype texture tinted: keeps the grid look of the other player colors
                var white = tex?.FirstOrDefault(t => t != null && t.name == "prototype_512x512_white");
                if (white != null) mat.mainTexture = white;
                mat.color = ToColor(hex);
            }
            catch (Exception e) { KMP_Console.Log("[Color] " + e.Message, true); }
        }

        // ---------------- settings tab ----------------

        static Texture2D swatchTex;
        public static void DrawSettings(Rect area)
        {
            if (swatchTex == null) { swatchTex = new Texture2D(1, 1); swatchTex.SetPixel(0, 0, Color.white); swatchTex.Apply(); }
            GUI.Label(new Rect(area.x, area.y, area.width, 20f), "<b>Player color</b>  (what others see in FFA and Race)");
            float s = 34f, gap = 8f;
            int cols = 6;
            for (int i = 0; i < Presets.Length; i++)
            {
                var (name, hex) = Presets[i];
                Rect r = new Rect(area.x + (i % cols) * (s + gap), area.y + 26f + (i / cols) * (s + gap), s, s);
                bool sel = Mine == hex;
                var old = GUI.color;
                GUI.color = sel ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), swatchTex);
                GUI.color = hex.Length == 0 ? new Color(0.95f, 0.8f, 0.2f) : ToColor(hex);
                GUI.DrawTexture(r, swatchTex);
                GUI.color = old;
                if (hex.Length == 0) GUI.Label(r, "<b><color=black>D</color></b>", new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter });
                if (GUI.Button(r, new GUIContent("", name), GUIStyle.none)) Pick(hex);
            }
            float y = area.y + 26f + ((Presets.Length + cols - 1) / cols) * (s + gap);
            string current = Mine.Length == 0 ? "Default (yellow)" : (Presets.FirstOrDefault(p => p.hex == Mine).name ?? Mine);
            string status = !ServerTakesColors && NetworkManager.client != null && NetworkManager.client.IsConnected
                ? "  <color=#a0a0aa>(this server / gamemode doesn't use player colors)</color>" : "";
            GUI.Label(new Rect(area.x + cols * (s + gap) + 6f, area.y + 30f, area.width - cols * (s + gap) - 6f, 80f), "Selected:\n<b>" + current + "</b>" + status, new GUIStyle(GUI.skin.label) { wordWrap = true });
            GUI.Label(new Rect(area.x, y, area.width, 20f), "<color=#a0a0aa>Or type</color> <b>playercolor #ff00aa</b> <color=#a0a0aa>in the console (`).</color>");
        }
    }
}
