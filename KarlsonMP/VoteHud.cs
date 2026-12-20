using UnityEngine;

namespace KarlsonMP
{
    /// <summary>
    /// The vote panel (left side of the screen) for kick / map / gamemode votes. The server sends the state in the "Vote" gamerule:
    /// title|yes|no|needed|secondsLeft|myVote|reason|kind, empty when there's no vote. F1 votes yes, F2 votes no (same as typing !yes / !no).
    /// </summary>
    public static class VoteHud
    {
        static bool active;
        static string target = "", reason = "", kind = "kick";
        public static bool Active => active;
        static int yes, no, needed, secs;
        static char mine = 'X';
        static float received;

        public static void Set(string state)
        {
            if (string.IsNullOrEmpty(state)) { active = false; return; }
            var f = state.Split(new[] { '|' }, 8);
            if (f.Length < 6) { active = false; return; }
            int I(string s) { int.TryParse(s, out int v); return v; }
            target = f[0];
            yes = I(f[1]);
            no = I(f[2]);
            needed = Mathf.Max(1, I(f[3]));
            secs = I(f[4]);
            mine = f[5].Length > 0 ? f[5][0] : 'X';
            reason = f.Length > 6 ? f[6] : "";
            kind = f.Length > 7 ? f[7] : "kick";
            if (kind == "map") target = VoteMenu.Pretty(target);
            received = Time.realtimeSinceStartup;
            active = true;
        }

        public static void Reset() => active = false;

        public static void Update()
        {
            if (!active || NetworkManager.client == null || PlaytimeLogic.InputBlocked) return;
            if (mine == 'X') return;
            if (Input.GetKeyDown(KeyCode.F1) && mine != 'Y') ClientSend.ChatMessage("!yes");
            if (Input.GetKeyDown(KeyCode.F2) && mine != 'N') ClientSend.ChatMessage("!no");
        }

        public static void OnGUI()
        {
            if (!active || !ClientHandle.PlayerList) return;
            float U(float v) => KmpUI.U(v);
            int left = Mathf.Max(0, Mathf.CeilToInt(secs - (Time.realtimeSinceStartup - received)));

            float w = U(300), h = U(reason.Length > 0 ? 176 : 154);
            Rect r = new Rect(U(32), Screen.height * 0.32f, w, h);
            KmpUI.Rect(r, KmpUI.Panel);
            KmpUI.Rect(new Rect(r.x, r.y, U(4), h), KmpUI.Accent);
            float x = r.x + U(18), iw = w - U(36), y = r.y + U(10);

            string head = kind == "map" ? "SWITCH MAP TO" : kind == "mode" ? "SWITCH GAMEMODE TO" : "VOTE KICK";
            GUI.Label(new Rect(x, y, iw, U(20)), head, new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(x, y, iw, U(20)), $"{left}s", new GUIStyle(KmpUI.Small) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight });
            y += U(20);
            GUI.Label(new Rect(x, y, iw, U(32)), target, new GUIStyle(KmpUI.Heading) { fontSize = KmpUI.F(22) });
            y += U(32);
            if (reason.Length > 0)
            {
                GUI.Label(new Rect(x, y, iw, U(20)), reason, KmpUI.Small);
                y += U(22);
            }

            // yes / no bars, against how many yes votes are needed
            y += U(4);
            float bw = iw;
            KmpUI.Bar(new Rect(x, y, bw, U(8)), (float)yes / needed, KmpUI.Good, new Color(1f, 1f, 1f, 0.08f));
            y += U(12);
            GUI.Label(new Rect(x, y, iw, U(20)), $"<color={KmpUI.GoodHex}><b>{yes}</b> yes</color>   <color={KmpUI.BadHex}><b>{no}</b> no</color>", KmpUI.Small);
            GUI.Label(new Rect(x, y, iw, U(20)), $"{needed} needed", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            y += U(28);

            // what you can do
            if (mine == 'X')
                GUI.Label(new Rect(x, y, iw, U(28)), "You can't vote on this one", KmpUI.Hint);
            else
            {
                float kw = (iw - U(8)) / 2;
                KeyButton(new Rect(x, y, kw, U(30)), "F1  YES", mine == 'Y', KmpUI.Good);
                KeyButton(new Rect(x + kw + U(8), y, kw, U(30)), "F2  NO", mine == 'N', KmpUI.Bad);
            }
        }

        static void KeyButton(Rect r, string text, bool chosen, Color c)
        {
            if (chosen)
            {
                KmpUI.Rect(r, c);
                GUI.Label(r, text, new GUIStyle(KmpUI.ButtonText) { normal = { textColor = Color.black } });
            }
            else
            {
                KmpUI.Box(r, KmpUI.Row, new Color(c.r, c.g, c.b, 0.6f));
                GUI.Label(r, text, new GUIStyle(KmpUI.ButtonText) { normal = { textColor = c } });
            }
        }
    }
}
