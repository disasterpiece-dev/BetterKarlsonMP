using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// The admin panel (F3, or ADMIN PANEL in the pause menu, only for admins).
    /// The server sends its state in the "Admin" gamerule (see ServerNET_CORE/AdminPanel.cs for the format, "" = not admin),
    /// and every button just sends the matching console command through the console channel, so the panel can't do more
    /// than an admin typing commands. The server's reply shows at the bottom of the panel (and in the console).
    /// </summary>
    public static class AdminMenu
    {
        public static bool Open { get; private set; }
        public static bool IsAdmin => isAdmin;

        // ---------------- server state ----------------
        class PlayerRow { public ushort id; public string name = "", ip = ""; public bool admin; public int timeout; public HashSet<string> weapons = new HashSet<string>(); }
        class LoadoutRow { public string name = ""; public string[] weapons = new string[0]; public bool isDefault; }
        class BanRow { public string type = "", value = "", reason = ""; }
        class SettingRow { public string label = "", kind = "", command = "", value = "", hint = ""; public float min, max, step; }

        static bool isAdmin;
        static readonly Dictionary<string, bool> rules = new Dictionary<string, bool>();
        static string mode = "", map = "";
        static bool usesWeapons;
        static string[] weaponKeys = new string[0];
        static List<PlayerRow> players = new List<PlayerRow>();
        static List<LoadoutRow> loadouts = new List<LoadoutRow>();
        static List<BanRow> bans = new List<BanRow>();
        static List<SettingRow> settings = new List<SettingRow>();

        public static void SetState(string state)
        {
            if (string.IsNullOrEmpty(state))
            {
                isAdmin = false;
                if (Open) Close();
                return;
            }
            isAdmin = true;
            var newPlayers = new List<PlayerRow>(); var newLoadouts = new List<LoadoutRow>(); var newBans = new List<BanRow>(); var newSettings = new List<SettingRow>();
            foreach (var line in state.Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length == 0 || f[0].Length == 0) continue;
                string F(int i) => i < f.Length ? f[i] : "";
                float N(int i) { float v; float.TryParse(F(i), NumberStyles.Float, CultureInfo.InvariantCulture, out v); return v; }
                switch (f[0])
                {
                    case "R": rules[F(1)] = F(2) == "on"; break;
                    case "G": mode = F(1); break;
                    case "M": map = F(1); break;
                    case "U": usesWeapons = F(1) == "1"; break;
                    case "W": weaponKeys = F(1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); break;
                    case "P":
                        ushort id; ushort.TryParse(F(1), out id);
                        int t; int.TryParse(F(5), out t);
                        newPlayers.Add(new PlayerRow { id = id, name = F(2), ip = F(3), admin = F(4) == "1", timeout = t, weapons = new HashSet<string>(F(6).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) });
                        break;
                    case "L": newLoadouts.Add(new LoadoutRow { name = F(1), weapons = F(2).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), isDefault = F(3) == "1" }); break;
                    case "B": newBans.Add(new BanRow { type = F(1), value = F(2), reason = F(3) }); break;
                    case "S": newSettings.Add(new SettingRow { label = F(1), kind = F(2), command = F(3), value = F(4), min = N(5), max = N(6), step = N(7), hint = F(8) }); break;
                }
            }
            players = newPlayers; loadouts = newLoadouts; bans = newBans; settings = newSettings;
        }

        public static void Reset()
        {
            Open = false;
            isAdmin = false;
            rules.Clear();
            players.Clear(); loadouts.Clear(); bans.Clear(); settings.Clear();
            selectedPlayer = -1;
            reply = "";
        }

        // ---------------- replies ----------------
        static string reply = "";
        static float replyAt;
        static bool waitingReply;

        /// <summary>A console reply from the server (we only show it if the panel sent the command).</summary>
        public static void OnReply(string text)
        {
            if (!waitingReply && !Open) return;
            waitingReply = false;
            reply = text.Trim();
            replyAt = Time.realtimeSinceStartup;
        }

        static void Run(string command)
        {
            if (!KMP_Console.SendRemote(command)) { reply = "<color=#f25555>Not connected.</color>"; replyAt = Time.realtimeSinceStartup; return; }
            KMP_Console.Log("[admin panel] " + command, true);
            waitingReply = true;
        }

        // confirm dangerous buttons with a second click
        static string armed = "";
        static float armedAt;
        static bool Confirmed(string key)
        {
            if (armed == key && Time.realtimeSinceStartup - armedAt < 3f) { armed = ""; return true; }
            armed = key; armedAt = Time.realtimeSinceStartup;
            return false;
        }
        static string Label(string key, string text) => armed == key && Time.realtimeSinceStartup - armedAt < 3f ? "SURE?" : text;

        // ---------------- open / close ----------------
        public static void Toggle()
        {
            if (Open) { Close(); return; }
            if (!ClientHandle.PlayerList || NetworkManager.client == null) return;
            if (!isAdmin) { PlaytimeLogic.AddChat("<color=#aaaaaa>The admin panel is for admins. Type !admin and the password, or ask the server owner to op you.</color>"); return; }
            if (Inventory.MenuOpen) Inventory.CloseMenu();
            if (VoteMenu.Open) VoteMenu.Close();
            PlaytimeLogic.paused = false;
            Open = true;
        }

        public static void Close() { Open = false; GUI.FocusControl(null); }

        public static void Update()
        {
            if (NetworkManager.client == null || !ClientHandle.PlayerList) { if (Open) Close(); return; }
            if (Input.GetKeyDown(KeyCode.F3) && (Open || !PlaytimeLogic.InputBlocked)) Toggle();
        }

        // ---------------- drawing ----------------
        enum Tab { Players, Rules, Weapons, Match, Gamemode, Bans }
        static Tab tab = Tab.Players;
        static int selectedPlayer = -1;
        static Vector2 scrollList, scrollMain;
        static string reason = "", announce = "", newLoadout = "", banName = "";
        static readonly HashSet<string> newLoadoutWeapons = new HashSet<string>();

        static float U(float v) => KmpUI.U(v);

        public static void OnGUI()
        {
            if (!Open) return;
            KmpUI.Dim();
            float width = Mathf.Min(Screen.width - U(60), U(1120)), height = Mathf.Min(Screen.height - U(60), U(720));
            Rect box = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            KmpUI.Box(box, KmpUI.Panel, KmpUI.Line);
            KmpUI.Rect(new Rect(box.x, box.y, box.width, U(3)), KmpUI.Accent);

            // header
            float pad = U(24);
            GUI.Label(new Rect(box.x + pad, box.y + U(14), U(400), U(34)), $"ADMIN <color={KmpUI.AccentHex}>PANEL</color>", new GUIStyle(KmpUI.Title) { fontSize = KmpUI.F(24) });
            GUI.Label(new Rect(box.x + pad, box.y + U(14), width - pad * 2, U(34)), $"{mode}  ·  {VoteMenu.Pretty(map)}  ·  {players.Count} online      <b>F3</b> / <b>ESC</b> to close", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });

            // sidebar
            float top = box.y + U(64), sideW = U(190);
            Rect side = new Rect(box.x, top, sideW, box.yMax - top);
            KmpUI.Rect(side, new Color(0f, 0f, 0f, 0.25f));
            KmpUI.Rect(new Rect(side.xMax - 1, side.y, 1, side.height), KmpUI.Line);
            float sy = side.y + U(10);
            SideButton(ref sy, side, Tab.Players, "PLAYERS", players.Count.ToString());
            SideButton(ref sy, side, Tab.Rules, "RULES", "");
            SideButton(ref sy, side, Tab.Weapons, "WEAPONS", usesWeapons ? loadouts.Count > 0 ? loadouts.Count + " saved" : "" : "off");
            SideButton(ref sy, side, Tab.Match, "MAP & MODE", "");
            if (settings.Count > 0) SideButton(ref sy, side, Tab.Gamemode, mode.ToUpperInvariant() + " SETTINGS", "");
            else if (tab == Tab.Gamemode) tab = Tab.Rules;
            SideButton(ref sy, side, Tab.Bans, "BANS", bans.Count > 0 ? bans.Count.ToString() : "");

            // last reply at the bottom of the sidebar
            if (reply.Length > 0)
            {
                float age = Time.realtimeSinceStartup - replyAt;
                float alpha = Mathf.Clamp01(1.5f - age / 8f);
                if (alpha > 0f)
                {
                    Rect rr = new Rect(side.x + U(12), side.yMax - U(150), side.width - U(24), U(138));
                    var st = new GUIStyle(KmpUI.Small) { wordWrap = true, alignment = TextAnchor.LowerLeft, fontSize = KmpUI.F(12) };
                    st.normal.textColor = new Color(1f, 0.75f, 0.55f, alpha);
                    GUI.Label(rr, reply.Length > 300 ? reply.Substring(0, 300) + "..." : reply, st);
                }
            }

            Rect main = new Rect(side.xMax + pad, top + U(6), box.xMax - side.xMax - pad * 2, box.yMax - top - U(6) - pad);
            switch (tab)
            {
                case Tab.Players: DrawPlayers(main); break;
                case Tab.Rules: DrawRules(main); break;
                case Tab.Weapons: DrawWeapons(main); break;
                case Tab.Match: DrawMatch(main); break;
                case Tab.Gamemode: DrawGamemode(main); break;
                case Tab.Bans: DrawBans(main); break;
            }
        }

        static void SideButton(ref float y, Rect side, Tab t, string text, string badge)
        {
            Rect r = new Rect(side.x, y, side.width - 1, U(42));
            bool on = tab == t, hover = KmpUI.Hover(r);
            if (on) KmpUI.Rect(r, KmpUI.RowSelected);
            else if (hover) KmpUI.Rect(r, KmpUI.RowHover);
            if (on) KmpUI.Rect(new Rect(r.x, r.y, U(4), r.height), KmpUI.Accent);
            var st = new GUIStyle(KmpUI.BodyBold) { alignment = TextAnchor.MiddleLeft, fontSize = KmpUI.F(14) };
            st.normal.textColor = on ? KmpUI.Text : KmpUI.TextDim;
            GUI.Label(new Rect(r.x + U(18), r.y, r.width - U(26), r.height), text, st);
            if (badge.Length > 0) GUI.Label(new Rect(r.x, r.y, r.width - U(14), r.height), badge, new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { tab = t; scrollMain = Vector2.zero; }
            y += r.height;
        }

        static void Heading(ref float y, Rect area, string text, string hint = "")
        {
            GUI.Label(new Rect(area.x, y, area.width, U(24)), text, new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            if (hint.Length > 0) GUI.Label(new Rect(area.x, y, area.width, U(24)), hint, new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            y += U(26);
        }

        /// <summary>An on/off switch. Returns true when clicked.</summary>
        static bool Switch(Rect r, bool on)
        {
            bool hover = KmpUI.Hover(r);
            Color track = on ? KmpUI.Accent : hover ? KmpUI.RowHover : KmpUI.Row;
            KmpUI.Box(r, track, on ? KmpUI.Accent : KmpUI.Line);
            float k = r.height - U(6);
            Rect knob = new Rect(on ? r.xMax - k - U(3) : r.x + U(3), r.y + U(3), k, k);
            KmpUI.Rect(knob, on ? Color.black : KmpUI.TextDim);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>A rule row: name and a line of explanation on the left, a switch on the right.</summary>
        static void SwitchRow(ref float y, Rect area, string label, string hint, bool on, string command)
        {
            Rect r = new Rect(area.x, y, area.width, U(54));
            KmpUI.Rect(r, KmpUI.Row);
            GUI.Label(new Rect(r.x + U(16), r.y + U(6), r.width - U(120), U(24)), label, KmpUI.BodyBold);
            GUI.Label(new Rect(r.x + U(16), r.y + U(28), r.width - U(120), U(20)), hint, KmpUI.Hint);
            GUI.Label(new Rect(r.xMax - U(128), r.y, U(40), r.height), on ? "ON" : "OFF", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight });
            if (Switch(new Rect(r.xMax - U(76), r.y + U(15), U(56), U(24)), on)) Run(command + (on ? " off" : " on"));
            y += r.height + U(6);
        }

        // ---- players ----
        static void DrawPlayers(Rect area)
        {
            float listW = U(280);
            float ly0 = area.y;
            Heading(ref ly0, new Rect(area.x, area.y, listW, area.height), "ONLINE");
            Rect list = new Rect(area.x, ly0, listW, area.yMax - ly0);
            float rowH = U(46);
            scrollList = GUI.BeginScrollView(list, scrollList, new Rect(0, 0, listW - U(16), Mathf.Max(list.height, players.Count * (rowH + U(4)))), false, false);
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                Rect r = new Rect(0, i * (rowH + U(4)), listW - U(16), rowH);
                bool sel = selectedPlayer == p.id, hover = KmpUI.Hover(r);
                KmpUI.Rect(r, sel ? KmpUI.RowSelected : hover ? KmpUI.RowHover : KmpUI.Row);
                if (sel) KmpUI.Rect(new Rect(r.x, r.y, U(3), r.height), KmpUI.Accent);
                bool me = NetworkManager.client != null && p.id == NetworkManager.client.Id;
                GUI.Label(new Rect(r.x + U(12), r.y + U(4), r.width - U(20), U(22)), p.name + (me ? $" <color={KmpUI.DimHex}>(you)</color>" : ""), KmpUI.BodyBold);
                GUI.Label(new Rect(r.x + U(12), r.y + U(24), r.width - U(20), U(18)), "#" + p.id, KmpUI.Hint);
                float px = r.xMax - U(8);
                if (p.admin) { float w = KmpUI.PillWidth("ADMIN"); px -= w; KmpUI.Pill(new Rect(px, r.y + U(13), w, U(20)), "ADMIN", KmpUI.Accent); px -= U(4); }
                if (p.timeout > 0) { float w = KmpUI.PillWidth("MUTED"); px -= w; KmpUI.Pill(new Rect(px, r.y + U(13), w, U(20)), "MUTED", KmpUI.Warn); }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { selectedPlayer = p.id; reason = ""; }
            }
            GUI.EndScrollView();

            Rect detail = new Rect(area.x + listW + U(20), area.y, area.width - listW - U(20), area.height);
            var sp = players.FirstOrDefault(x => x.id == selectedPlayer);
            if (sp == null)
            {
                GUI.Label(new Rect(detail.x, detail.y + U(40), detail.width, U(60)), players.Count == 0 ? "Nobody's online." : "Pick a player on the left.", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.UpperCenter, wordWrap = true });
                return;
            }
            float y = detail.y;
            GUI.Label(new Rect(detail.x, y, detail.width, U(34)), sp.name, new GUIStyle(KmpUI.Heading) { fontSize = KmpUI.F(24) });
            y += U(34);
            GUI.Label(new Rect(detail.x, y, detail.width, U(20)), $"id {sp.id}   ·   ip {sp.ip}" + (sp.timeout > 0 ? $"   ·   <color={KmpUI.WarnHex}>muted for {sp.timeout}s</color>" : ""), KmpUI.Hint);
            y += U(30);
            string who = sp.id.ToString();

            Heading(ref y, detail, "MODERATION");
            GUI.Label(new Rect(detail.x, y, U(70), U(32)), "Reason", KmpUI.Small);
            reason = GUI.TextField(new Rect(detail.x + U(70), y, detail.width - U(70), U(32)), reason, 80);
            y += U(40);
            float bw = (detail.width - U(8) * 3) / 4, bh = U(36);
            string r2 = reason.Trim();
            if (KmpUI.Button(new Rect(detail.x, y, bw, bh), Label("kick" + who, "KICK"))) { if (Confirmed("kick" + who)) Run($"kick {who} {r2}".Trim()); }
            if (KmpUI.Button(new Rect(detail.x + (bw + U(8)), y, bw, bh), Label("ban" + who, "BAN"))) { if (Confirmed("ban" + who)) Run($"ban {who} {r2}".Trim()); }
            if (sp.admin) { if (KmpUI.Button(new Rect(detail.x + (bw + U(8)) * 2, y, bw, bh), "REMOVE ADMIN")) Run("deop " + who); }
            else if (KmpUI.Button(new Rect(detail.x + (bw + U(8)) * 2, y, bw, bh), Label("op" + who, "MAKE ADMIN"))) { if (Confirmed("op" + who)) Run("op " + who); }
            y += bh + U(14);

            Heading(ref y, detail, "CHAT", sp.timeout > 0 ? "muted" : "");
            string[] mutes = { "30s", "5m", "1h" };
            for (int i = 0; i < 3; i++)
                if (KmpUI.Button(new Rect(detail.x + i * (bw + U(8)), y, bw, bh), "MUTE " + mutes[i].ToUpperInvariant())) Run($"timeout {who} {mutes[i]}");
            if (KmpUI.Button(new Rect(detail.x + 3 * (bw + U(8)), y, bw, bh), "UNMUTE", false, sp.timeout > 0)) Run("untimeout " + who);
            y += bh + U(14);

            if (!usesWeapons) return;
            Heading(ref y, detail, "WEAPONS", "click to give / take");
            y = WeaponChips(detail, y, k => sp.weapons.Contains(k), k => Run((sp.weapons.Contains(k) ? "take " : "give ") + who + " " + k));
            float hw = (detail.width - U(8)) / 2;
            if (KmpUI.Button(new Rect(detail.x, y, hw, bh), "GIVE ALL")) Run($"give {who} {string.Join(" ", weaponKeys)}");
            if (KmpUI.Button(new Rect(detail.x + hw + U(8), y, hw, bh), "TAKE ALL")) Run($"take {who} all");
            y += bh + U(10);
            if (loadouts.Count > 0)
            {
                GUI.Label(new Rect(detail.x, y, detail.width, U(22)), "Give a loadout:", KmpUI.Hint);
                y += U(22);
                float lx = detail.x;
                foreach (var l in loadouts)
                {
                    float w = Mathf.Max(U(90), KmpUI.ButtonText.CalcSize(new GUIContent(l.name.ToUpperInvariant())).x + U(24));
                    if (lx + w > detail.xMax) { lx = detail.x; y += U(38); }
                    if (KmpUI.Button(new Rect(lx, y, w, U(32)), l.name.ToUpperInvariant())) Run($"loadout apply {l.name} {who}");
                    lx += w + U(6);
                }
            }
        }

        static float WeaponChips(Rect area, float y, Func<string, bool> isOn, Action<string> click)
        {
            int cols = 5;
            float cw = (area.width - U(6) * (cols - 1)) / cols, ch = U(32);
            for (int i = 0; i < weaponKeys.Length; i++)
            {
                string k = weaponKeys[i];
                Rect r = new Rect(area.x + (i % cols) * (cw + U(6)), y + (i / cols) * (ch + U(6)), cw, ch);
                bool on = isOn(k);
                if (KmpUI.Button(r, k.ToUpperInvariant(), on)) click(k);
            }
            return y + ((weaponKeys.Length + cols - 1) / cols) * (ch + U(6)) + U(6);
        }

        // ---- rules ----
        static bool R(string k) { bool v; return rules.TryGetValue(k, out v) && v; }

        static void DrawRules(Rect area)
        {
            scrollMain = GUI.BeginScrollView(area, scrollMain, new Rect(0, 0, area.width - U(16), U(800)), false, false);
            Rect a = new Rect(0, 0, area.width - U(16), U(800));
            float y = 0;
            Heading(ref y, a, "GAMEPLAY");
            SwitchRow(ref y, a, "Sliding", "Players can crouch and slide", R("slide"), "slide");
            SwitchRow(ref y, a, "Jumping", "Players can jump", R("jump"), "jump");
            SwitchRow(ref y, a, "Inventory menu (U)", "Players can rearrange their hotbar", R("inventory"), "inventory");
            SwitchRow(ref y, a, "Laser guns", "No spread, no recoil (shotguns stay normal)", R("lasers"), "lasers");
            y += U(10);
            Heading(ref y, a, "PLAYER VOTES", "so people can sort things out without an admin");
            SwitchRow(ref y, a, "Vote kick", "!votekick <player>", R("votekick"), "votes kick");
            SwitchRow(ref y, a, "Map votes", "!votemap, or the M menu", R("votemap"), "votes map");
            SwitchRow(ref y, a, "Gamemode votes", "!votemode, or the M menu", R("votemode"), "votes mode");
            if (KmpUI.Button(new Rect(0, y, U(220), U(34)), "CANCEL RUNNING VOTE", false, VoteHud.Active)) Run("votecancel");
            y += U(50);
            Heading(ref y, a, "CHAT");
            announce = GUI.TextField(new Rect(0, y, a.width - U(150), U(36)), announce, 150);
            if (KmpUI.Button(new Rect(a.width - U(140), y, U(140), U(36)), "ANNOUNCE", true, announce.Trim().Length > 0)) { Run("announce " + announce.Trim()); announce = ""; }
            y += U(44);
            if (KmpUI.Button(new Rect(0, y, U(220), U(36)), Label("clearchat", "CLEAR EVERYONE'S CHAT"))) { if (Confirmed("clearchat")) Run("clearchat"); }
            GUI.EndScrollView();
        }

        // ---- weapons ----
        static void DrawWeapons(Rect area)
        {
            if (!usesWeapons)
            {
                GUI.Label(new Rect(area.x, area.y + U(30), area.width, U(60)), $"{mode} doesn't use weapons. Switch to FFA or Race to give guns and use loadouts.", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.UpperCenter, wordWrap = true });
                return;
            }
            float contentH = U(260) + loadouts.Count * U(58) + U(260);
            scrollMain = GUI.BeginScrollView(area, scrollMain, new Rect(0, 0, area.width - U(16), Mathf.Max(area.height, contentH)), false, false);
            Rect a = new Rect(0, 0, area.width - U(16), contentH);
            float y = 0;

            Heading(ref y, a, "EVERYONE", "lit = everyone online has it");
            y = WeaponChips(a, y, k => players.Count > 0 && players.All(p => p.weapons.Contains(k)), k =>
            {
                bool all = players.Count > 0 && players.All(p => p.weapons.Contains(k));
                Run((all ? "take all " : "give all ") + k);
            });
            float hw = (a.width - U(8)) / 2;
            if (KmpUI.Button(new Rect(0, y, hw, U(34)), "GIVE EVERYONE EVERYTHING")) Run("give all " + string.Join(" ", weaponKeys));
            if (KmpUI.Button(new Rect(hw + U(8), y, hw, U(34)), Label("takeall", "TAKE EVERYTHING FROM EVERYONE"))) { if (Confirmed("takeall")) Run("take all all"); }
            y += U(50);

            var def = loadouts.FirstOrDefault(l => l.isDefault);
            Heading(ref y, a, "SAVED LOADOUTS", def != null ? "default: " + def.name : "no default: the gamemode's own guns");
            if (loadouts.Count == 0)
            {
                GUI.Label(new Rect(0, y, a.width, U(24)), "None yet. Make one below.", KmpUI.Hint);
                y += U(30);
            }
            foreach (var l in loadouts)
            {
                Rect r = new Rect(0, y, a.width, U(52));
                KmpUI.Rect(r, KmpUI.Row);
                if (l.isDefault) KmpUI.Rect(new Rect(r.x, r.y, U(3), r.height), KmpUI.Accent);
                GUI.Label(new Rect(r.x + U(14), r.y + U(4), U(300), U(24)), l.name + (l.isDefault ? $"  <color={KmpUI.AccentHex}>DEFAULT</color>" : ""), KmpUI.BodyBold);
                GUI.Label(new Rect(r.x + U(14), r.y + U(26), r.width - U(380), U(20)), string.Join(", ", l.weapons), KmpUI.Hint);
                float bx = r.xMax - U(8);
                bx -= U(80); if (KmpUI.Button(new Rect(bx, r.y + U(10), U(80), U(32)), Label("del" + l.name, "DELETE"))) { if (Confirmed("del" + l.name)) Run("loadout delete " + l.name); }
                bx -= U(126); if (KmpUI.Button(new Rect(bx, r.y + U(10), U(120), U(32)), "GIVE TO ALL")) Run($"loadout apply {l.name} all");
                bx -= U(146); if (!l.isDefault && KmpUI.Button(new Rect(bx, r.y + U(10), U(140), U(32)), "MAKE DEFAULT", true)) Run("loadout default " + l.name);
                y += r.height + U(6);
            }
            if (def != null && KmpUI.Button(new Rect(0, y, U(260), U(34)), "NO DEFAULT (GAMEMODE'S GUNS)")) Run("loadout reset");
            y += U(50);

            Heading(ref y, a, "NEW LOADOUT", "pick the guns, name it, save");
            y = WeaponChips(a, y, k => newLoadoutWeapons.Contains(k), k => { if (!newLoadoutWeapons.Remove(k)) newLoadoutWeapons.Add(k); });
            GUI.Label(new Rect(0, y, U(60), U(36)), "Name", KmpUI.Small);
            newLoadout = GUI.TextField(new Rect(U(60), y, a.width - U(60) - U(150), U(36)), newLoadout, 24);
            string clean = new string(newLoadout.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
            if (KmpUI.Button(new Rect(a.width - U(140), y, U(140), U(36)), "SAVE", true, clean.Length > 0 && newLoadoutWeapons.Count > 0))
            {
                Run($"loadout create {clean} {string.Join(" ", weaponKeys.Where(newLoadoutWeapons.Contains))}");
                newLoadout = "";
                newLoadoutWeapons.Clear();
            }
            GUI.EndScrollView();
        }

        // ---- map & mode ----
        static void DrawMatch(Rect area)
        {
            string[] modes = VoteMenu.Modes, maps = VoteMenu.Maps;
            int cols = 4;
            float gap = U(8), cw = (area.width - U(16) - gap * (cols - 1)) / cols, ch = U(40);
            float contentH = U(40) + ((modes.Length + cols - 1) / cols) * (ch + gap) + U(60) + ((maps.Length + cols - 1) / cols) * (ch + gap);
            scrollMain = GUI.BeginScrollView(area, scrollMain, new Rect(0, 0, area.width - U(16), Mathf.Max(area.height, contentH)), false, false);
            Rect a = new Rect(0, 0, area.width - U(16), contentH);
            float y = 0;
            Heading(ref y, a, "GAMEMODE", "switches right away, no vote");
            for (int i = 0; i < modes.Length; i++)
            {
                Rect r = new Rect((i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch);
                bool cur = modes[i].Equals(mode, StringComparison.OrdinalIgnoreCase);
                if (KmpUI.Button(r, cur ? modes[i].ToUpperInvariant() + "  (NOW)" : Label("mode" + modes[i], modes[i].ToUpperInvariant()), cur) && !cur)
                    if (Confirmed("mode" + modes[i])) Run("gamemode " + modes[i]);
            }
            y += ((modes.Length + cols - 1) / cols) * (ch + gap) + U(20);
            Heading(ref y, a, "MAP", "switches right away, no vote");
            for (int i = 0; i < maps.Length; i++)
            {
                Rect r = new Rect((i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch);
                bool cur = maps[i].Equals(map, StringComparison.OrdinalIgnoreCase);
                string name = VoteMenu.Pretty(maps[i]).ToUpperInvariant();
                if (KmpUI.Button(r, cur ? name + "  (NOW)" : name, cur) && !cur) Run("map " + maps[i]);
            }
            if (maps.Length == 0) GUI.Label(new Rect(0, y, a.width, U(24)), "The server didn't send a map list.", KmpUI.Hint);
            GUI.EndScrollView();
        }

        // ---- gamemode settings ----
        static string Fmt(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        static void DrawGamemode(Rect area)
        {
            scrollMain = GUI.BeginScrollView(area, scrollMain, new Rect(0, 0, area.width - U(16), Mathf.Max(area.height, settings.Count * U(60) + U(40))), false, false);
            Rect a = new Rect(0, 0, area.width - U(16), settings.Count * U(60) + U(40));
            float y = 0;
            Heading(ref y, a, mode.ToUpperInvariant(), "saved on the server");
            foreach (var s in settings)
            {
                if (s.kind == "toggle") { SwitchRow(ref y, a, s.label, s.hint, s.value == "on", s.command); continue; }
                Rect r = new Rect(0, y, a.width, U(54));
                KmpUI.Rect(r, KmpUI.Row);
                GUI.Label(new Rect(r.x + U(16), r.y + U(6), r.width - U(300), U(24)), s.label, KmpUI.BodyBold);
                GUI.Label(new Rect(r.x + U(16), r.y + U(28), r.width - U(300), U(20)), s.hint, KmpUI.Hint);
                if (s.kind == "button")
                {
                    if (KmpUI.Button(new Rect(r.xMax - U(196), r.y + U(10), U(180), U(34)), s.label.ToUpperInvariant(), true)) Run(s.command);
                }
                else if (s.kind == "number")
                {
                    float v; float.TryParse(s.value, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
                    float step = s.step > 0 ? s.step : 1f;
                    Rect plus = new Rect(r.xMax - U(56), r.y + U(10), U(40), U(34));
                    Rect val = new Rect(plus.x - U(90), r.y + U(10), U(86), U(34));
                    Rect minus = new Rect(val.x - U(44), r.y + U(10), U(40), U(34));
                    if (KmpUI.Button(minus, "-", false, v > s.min)) Run($"{s.command} {Fmt(Mathf.Max(s.min, v - step))}");
                    KmpUI.Box(val, KmpUI.RowAlt, KmpUI.Line);
                    GUI.Label(val, Fmt(v), KmpUI.CenterBold);
                    if (KmpUI.Button(plus, "+", false, v < s.max)) Run($"{s.command} {Fmt(Mathf.Min(s.max, v + step))}");
                }
                y += r.height + U(6);
            }
            GUI.EndScrollView();
        }

        // ---- bans ----
        static void DrawBans(Rect area)
        {
            float y = area.y;
            Heading(ref y, area, "BAN SOMEONE WHO'S OFFLINE", "name or IP");
            banName = GUI.TextField(new Rect(area.x, y, area.width - U(150), U(36)), banName, 40);
            if (KmpUI.Button(new Rect(area.xMax - U(140), y, U(140), U(36)), "BAN", true, banName.Trim().Length > 0)) { Run("ban " + banName.Trim()); banName = ""; }
            y += U(50);
            Heading(ref y, area, "BANS", bans.Count + " total, saved in bans.txt");
            Rect list = new Rect(area.x, y, area.width, area.yMax - y);
            scrollList = GUI.BeginScrollView(list, scrollList, new Rect(0, 0, list.width - U(16), Mathf.Max(list.height, bans.Count * U(50))), false, false);
            float ly = 0;
            if (bans.Count == 0) GUI.Label(new Rect(0, 0, list.width, U(24)), "Nobody's banned.", KmpUI.Hint);
            foreach (var b in bans)
            {
                Rect r = new Rect(0, ly, list.width - U(16), U(44));
                KmpUI.Rect(r, KmpUI.Row);
                float pw = KmpUI.PillWidth(b.type.ToUpperInvariant());
                KmpUI.Pill(new Rect(r.x + U(10), r.y + U(12), pw, U(20)), b.type.ToUpperInvariant(), b.type == "ip" ? KmpUI.Warn : KmpUI.Bad);
                GUI.Label(new Rect(r.x + U(20) + pw, r.y, r.width - U(140) - pw, r.height), $"<b>{b.value}</b>" + (b.reason.Length > 0 ? $"  <color={KmpUI.DimHex}>{b.reason}</color>" : ""), new GUIStyle(KmpUI.Body) { alignment = TextAnchor.MiddleLeft });
                if (KmpUI.Button(new Rect(r.xMax - U(106), r.y + U(6), U(96), U(32)), "UNBAN")) Run("unban " + b.value);
                ly += r.height + U(6);
            }
            GUI.EndScrollView();
        }
    }
}
