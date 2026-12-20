using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// The vote menu (M, or VOTE in the pause menu): pick a map or a gamemode and start a vote for it.
    /// The server tells us what's on offer in gamerules: VoteTypes (kick,map,mode), MapList / ModeList (| separated), CurMap, CurMode.
    ///
    /// Map pictures: the game files can't be shipped with the mod, so the picture of a map is taken the first time you play it
    /// (a few seconds after spawning, saved in KarlsonMP/mapshots/), and you can retake it from the menu with the current view.
    /// Maps you haven't played yet get a plain card with the name.
    /// </summary>
    public static class VoteMenu
    {
        public static bool Open { get; private set; }

        static bool kickOn = true, mapOn = true, modeOn = true;
        static string[] maps = new string[0], modes = new string[0];
        static string curMap = "", curMode = "";
        static int tab;                 // 0 maps, 1 gamemodes
        static string selected = "";
        static Vector2 scroll;

        public static bool MapVotes => mapOn;
        public static bool ModeVotes => modeOn;
        public static bool KickVotes => kickOn;
        public static bool Available => mapOn || modeOn;
        public static string[] Maps => maps;
        public static string[] Modes => modes;

        // ---------------- server state ----------------

        public static void SetRule(string key, string value)
        {
            switch (key)
            {
                case "VoteTypes":
                    var on = new HashSet<string>(value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    kickOn = on.Contains("kick"); mapOn = on.Contains("map"); modeOn = on.Contains("mode");
                    if (Open && !Available) Close();
                    break;
                case "MapList": maps = value.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); break;
                case "ModeList": modes = value.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); break;
                case "CurMap":
                    if (curMap != value) { curMap = value; mapSince = Time.realtimeSinceStartup; }
                    break;
                case "CurMode": curMode = value; break;
            }
        }

        public static void Reset()
        {
            Open = false;
            kickOn = mapOn = modeOn = true;
            maps = modes = new string[0];
            curMap = curMode = selected = "";
        }

        public static void Close() { Open = false; selected = ""; }

        public static void Toggle()
        {
            if (Open) { Close(); return; }
            if (!ClientHandle.PlayerList || NetworkManager.client == null) return;
            if (!Available) { PlaytimeLogic.AddChat("<color=#ff7a1a>Map and gamemode voting is turned off on this server.</color>"); return; }
            if (Inventory.MenuOpen) Inventory.CloseMenu();
            PlaytimeLogic.paused = false;
            Open = true;
            selected = "";
            scroll = Vector2.zero;
            if (tab == 0 && !mapOn) tab = 1;
            if (tab == 1 && !modeOn) tab = 0;
        }

        /// <summary>"4Escape0" -> "Escape 0", custom maps stay as they are.</summary>
        public static string Pretty(string map)
        {
            if (string.IsNullOrEmpty(map)) return map;
            int i = 0;
            while (i < map.Length && char.IsDigit(map[i])) i++;
            if (i == 0 || i == map.Length) return map;
            string rest = map.Substring(i);
            int j = rest.Length;
            while (j > 0 && char.IsDigit(rest[j - 1])) j--;
            if (j == 0 || j == rest.Length) return rest;
            return rest.Substring(0, j) + " " + rest.Substring(j);
        }

        static readonly Dictionary<string, string> modeInfo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "FFA", "Free for all. Everyone has guns, kills heal you, most kills wins." },
            { "Race", "Get to the end of the level first. Guns to mess with each other." },
            { "Tag", "Taggers chase, runners run. Get tagged and you're out." },
        };

        // ---------------- map pictures ----------------

        static string ShotDir => Path.Combine(Loader.KMP_ROOT, "mapshots");
        static string ShotPath(string map)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) map = map.Replace(c, '_');
            return Path.Combine(ShotDir, map + ".png");
        }

        static readonly Dictionary<string, Texture2D> shots = new Dictionary<string, Texture2D>();
        static readonly HashSet<string> missing = new HashSet<string>();
        static readonly HashSet<string> autoTried = new HashSet<string>();
        static float mapSince;
        static string lastScene = "";
        static bool retakeQueued;

        static Texture2D Shot(string map)
        {
            if (shots.TryGetValue(map, out var t) && t != null) return t;
            if (missing.Contains(map)) return null;
            try
            {
                string p = ShotPath(map);
                if (File.Exists(p))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (tex.LoadImage(File.ReadAllBytes(p))) { shots[map] = tex; return tex; }
                }
            }
            catch (Exception e) { KMP_Console.Log("[VoteMenu] couldn't load picture: " + e.Message, true); }
            missing.Add(map);
            return null;
        }

        static bool Capture(string map)
        {
            var cam = Camera.main;
            if (cam == null || string.IsNullOrEmpty(map)) return false;
            RenderTexture rt = null, oldActive = RenderTexture.active, oldTarget = cam.targetTexture;
            try
            {
                const int w = 480, h = 270;
                rt = RenderTexture.GetTemporary(w, h, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                Directory.CreateDirectory(ShotDir);
                File.WriteAllBytes(ShotPath(map), tex.EncodeToPNG());
                if (shots.TryGetValue(map, out var old) && old != null) UnityEngine.Object.Destroy(old);
                shots[map] = tex;
                missing.Remove(map);
                KMP_Console.Log("[VoteMenu] saved a picture of " + map, true);
                return true;
            }
            catch (Exception e)
            {
                KMP_Console.Log("[VoteMenu] couldn't take a picture: " + e.Message, true);
                return false;
            }
            finally
            {
                cam.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        // ---------------- input ----------------

        public static void Update()
        {
            if (NetworkManager.client == null || !ClientHandle.PlayerList) { if (Open) Close(); return; }

            // M toggles (not while typing / paused / in the inventory)
            if (Input.GetKeyDown(KeyCode.M) && (Open || !PlaytimeLogic.InputBlocked)) Toggle();

            // the level got reloaded: wait again before taking the automatic picture
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != lastScene) { lastScene = scene; mapSince = Time.realtimeSinceStartup; }

            if (retakeQueued)
            {
                retakeQueued = false;
                if (Capture(curMap)) PlaytimeLogic.AddChat($"<color=#aaaaaa>Saved this view as the picture for {Pretty(curMap)}.</color>");
            }
            else if (curMap.Length > 0 && !autoTried.Contains(curMap) && Time.realtimeSinceStartup - mapSince > 6f
                     && !PlaytimeLogic.paused && !Open && !Inventory.MenuOpen && Shot(curMap) == null)
            {
                autoTried.Add(curMap);
                Capture(curMap);
            }
        }

        // ---------------- drawing ----------------

        public static void OnGUI()
        {
            if (!Open) return;
            float U(float v) => KmpUI.U(v);
            KmpUI.Dim();

            int cols = 4;
            float pad = U(28), gap = U(14);
            float cardW = U(220), picH = cardW * 9f / 16f, cardH = picH + U(48);
            float width = pad * 2 + cols * cardW + (cols - 1) * gap;
            float height = Mathf.Min(Screen.height - U(80), U(720));
            Rect box = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            KmpUI.Box(box, KmpUI.Panel, KmpUI.Line);
            KmpUI.Rect(new Rect(box.x, box.y, box.width, U(3)), KmpUI.Accent);

            float x0 = box.x + pad, iw = width - 2 * pad, y = box.y + U(3) + pad;
            GUI.Label(new Rect(x0, y, iw, U(34)), "VOTE", new GUIStyle(KmpUI.Title) { fontSize = KmpUI.F(26) });
            GUI.Label(new Rect(x0, y, iw, U(34)), "<b>M</b> / <b>ESC</b> to close", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            y += U(34) + U(10);

            // tabs (only the vote types the server allows)
            var names = new List<string>(); var ids = new List<int>();
            if (mapOn) { names.Add("MAPS"); ids.Add(0); }
            if (modeOn) { names.Add("GAMEMODES"); ids.Add(1); }
            int sel = Mathf.Max(0, ids.IndexOf(tab));
            int picked = KmpUI.Tabs(new Rect(x0, y, U(150) * names.Count, U(34)), sel, names.ToArray());
            if (picked != sel) { tab = ids[picked]; selected = ""; scroll = Vector2.zero; }
            string now = tab == 0 ? $"Playing  <b>{Pretty(curMap)}</b>" : $"Playing  <b>{curMode}</b>";
            GUI.Label(new Rect(x0, y, iw, U(34)), now, new GUIStyle(KmpUI.Small) { alignment = TextAnchor.MiddleRight });
            y += U(34) + U(14);

            float footerH = U(46);
            Rect listArea = new Rect(x0, y, iw, box.yMax - pad - footerH - U(14) - y);
            string[] items = tab == 0 ? maps : modes;
            if (tab == 1) { cardH = U(110); }
            int rows = (items.Length + cols - 1) / cols;
            float contentH = Mathf.Max(listArea.height, rows * (cardH + gap) - gap);
            scroll = GUI.BeginScrollView(listArea, scroll, new Rect(0, 0, iw - U(16), contentH), false, false);
            float cw = contentH > listArea.height ? (iw - U(16) - (cols - 1) * gap) / cols : cardW;
            if (tab == 0) { picH = cw * 9f / 16f; }
            for (int i = 0; i < items.Length; i++)
            {
                Rect r = new Rect((i % cols) * (cw + gap), (i / cols) * (cardH + gap), cw, cardH);
                if (tab == 0) MapCard(r, items[i], picH);
                else ModeCard(r, items[i]);
            }
            if (items.Length == 0)
                GUI.Label(new Rect(0, 0, iw, U(40)), "The server didn't send a list (it might be an older server).", KmpUI.Hint);
            GUI.EndScrollView();

            // footer
            float fy = box.yMax - pad - footerH;
            KmpUI.Rect(new Rect(x0, fy - U(10), iw, 1), KmpUI.Line);
            bool voting = VoteHud.Active;
            string cur = tab == 0 ? curMap : curMode;
            bool can = selected.Length > 0 && !selected.Equals(cur, StringComparison.OrdinalIgnoreCase) && !voting;
            string info = voting ? $"<color={KmpUI.WarnHex}>A vote is already running</color>, wait for it to end."
                : selected.Length == 0 ? "Pick a " + (tab == 0 ? "map" : "gamemode") + ", then start a vote. More than half of the players have to say yes."
                : selected.Equals(cur, StringComparison.OrdinalIgnoreCase) ? "You're already playing that."
                : $"Start a vote for <b>{(tab == 0 ? Pretty(selected) : selected)}</b>?";
            GUI.Label(new Rect(x0, fy, iw - U(420), footerH), info, new GUIStyle(KmpUI.Small) { wordWrap = true, alignment = TextAnchor.MiddleLeft });

            if (tab == 0 && curMap.Length > 0 && KmpUI.Button(new Rect(box.xMax - pad - U(400), fy, U(190), footerH), "RETAKE PICTURE"))
            {
                // the menu isn't in the picture anyway (camera only), but close it so you can see what you're saving
                retakeQueued = true;
                Close();
            }
            if (KmpUI.Button(new Rect(box.xMax - pad - U(200), fy, U(200), footerH), "START VOTE", true, can))
            {
                ClientSend.ChatMessage((tab == 0 ? "!votemap " : "!votemode ") + selected);
                Close();
            }
        }

        static void MapCard(Rect r, string map, float picH)
        {
            float U(float v) => KmpUI.U(v);
            bool hover = KmpUI.Hover(r), sel = selected == map, cur = map.Equals(curMap, StringComparison.OrdinalIgnoreCase);
            KmpUI.Rect(r, sel ? KmpUI.RowSelected : hover ? KmpUI.RowHover : KmpUI.Row);
            Rect pic = new Rect(r.x, r.y, r.width, picH);
            var tex = Shot(map);
            if (tex != null) GUI.DrawTexture(pic, tex, ScaleMode.ScaleAndCrop);
            else
            {
                KmpUI.Rect(pic, KmpUI.RowAlt);
                GUI.Label(new Rect(pic.x, pic.y + pic.height * 0.28f, pic.width, U(34)), Pretty(map).ToUpperInvariant(), new GUIStyle(KmpUI.CenterBold) { fontSize = KmpUI.F(20), normal = { textColor = KmpUI.TextFaint } });
                GUI.Label(new Rect(pic.x, pic.y + pic.height * 0.28f + U(32), pic.width, U(20)), "no picture yet, play it once", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleCenter });
            }
            GUI.Label(new Rect(r.x + U(12), pic.yMax, r.width - U(24), r.height - picH), Pretty(map), new GUIStyle(KmpUI.BodyBold) { alignment = TextAnchor.MiddleLeft });
            if (cur)
            {
                float pw = KmpUI.PillWidth("PLAYING");
                KmpUI.Pill(new Rect(r.x + U(8), r.y + U(8), pw, U(20)), "PLAYING", KmpUI.Good);
            }
            if (sel) { KmpUI.Outline(r, KmpUI.Accent, U(2)); KmpUI.Rect(new Rect(r.x, r.yMax - U(3), r.width, U(3)), KmpUI.Accent); }
            else if (hover) KmpUI.Outline(r, new Color(1f, 1f, 1f, 0.35f), 1f);
            Click(r, map);
        }

        static void ModeCard(Rect r, string mode)
        {
            float U(float v) => KmpUI.U(v);
            bool hover = KmpUI.Hover(r), sel = selected == mode, cur = mode.Equals(curMode, StringComparison.OrdinalIgnoreCase);
            KmpUI.Rect(r, sel ? KmpUI.RowSelected : hover ? KmpUI.RowHover : KmpUI.Row);
            KmpUI.Rect(new Rect(r.x, r.y, U(4), r.height), cur ? KmpUI.Good : KmpUI.Accent);
            GUI.Label(new Rect(r.x + U(16), r.y + U(10), r.width - U(28), U(30)), mode.ToUpperInvariant(), new GUIStyle(KmpUI.Heading) { fontSize = KmpUI.F(22) });
            string info;
            if (!modeInfo.TryGetValue(mode, out info)) info = "Custom gamemode.";
            GUI.Label(new Rect(r.x + U(16), r.y + U(42), r.width - U(28), r.height - U(50)), info, new GUIStyle(KmpUI.Small) { wordWrap = true, alignment = TextAnchor.UpperLeft });
            if (cur)
            {
                float pw = KmpUI.PillWidth("PLAYING");
                KmpUI.Pill(new Rect(r.xMax - pw - U(10), r.y + U(14), pw, U(20)), "PLAYING", KmpUI.Good);
            }
            if (sel) KmpUI.Outline(r, KmpUI.Accent, U(2));
            else if (hover) KmpUI.Outline(r, new Color(1f, 1f, 1f, 0.35f), 1f);
            Click(r, mode);
        }

        static void Click(Rect r, string item)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                // double click a card = start the vote straight away
                string cur = tab == 0 ? curMap : curMode;
                if (e.clickCount >= 2 && selected == item && !VoteHud.Active && !item.Equals(cur, StringComparison.OrdinalIgnoreCase))
                {
                    ClientSend.ChatMessage((tab == 0 ? "!votemap " : "!votemode ") + item);
                    Close();
                }
                else selected = item;
                e.Use();
            }
        }
    }
}
