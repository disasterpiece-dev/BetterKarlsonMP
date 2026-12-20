using Riptide;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace KarlsonMP
{
    public class Scoreboard
    {
        private static List<ScoreboardEntry> entries = new List<ScoreboardEntry>();
        public static void UpdateScoreboard(Message message)
        {
            entries.Clear();
            int count = message.GetInt();
            while (count-- > 0)
                entries.Add(new ScoreboardEntry(message.GetUShort(), message.GetString(), message.GetInt(), message.GetInt(), message.GetInt()));
            //entries = entries.OrderByDescending(x => x.score).ToList();
        }

        private static Texture2D _grayTx, _blackTx;
        private static GUIStyle hAlign = null;

        public static void GuiCtor()
        {
            _grayTx = new Texture2D(1, 1);
            _grayTx.SetPixel(0, 0, new Color(0.3f, 0.3f, 0.3f, 0.5f));
            _grayTx.Apply();
            _blackTx = new Texture2D(1, 1);
            _blackTx.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.5f));
            _blackTx.Apply();
        }

        private static bool scoreboardOpened = false;
        public static void Update()
        {
            scoreboardOpened = Input.GetKey(KeyCode.Tab);
        }

        public static void OnGUI()
        {
            if (!scoreboardOpened) return;
            float U(float v) => KmpUI.U(v);

            // rows with id == ushort.MaxValue are info lines from the server (server name, map), not players
            var info = entries.Where(e => e.id == ushort.MaxValue).ToList();
            var rows = entries.Where(e => e.id != ushort.MaxValue).ToList();
            bool showK = rows.Any(e => e.kills != int.MinValue), showD = rows.Any(e => e.deaths != int.MinValue), showS = rows.Any(e => e.score != int.MinValue);
            ushort me = NetworkManager.client != null ? NetworkManager.client.Id : (ushort)0;

            float width = U(680), rowH = U(36), headH = U(64), colH = U(30);
            float height = headH + colH + Math.Max(1, rows.Count) * rowH + U(8) + info.Count * U(26) + U(12);
            float x = (Screen.width - width) / 2f, y = Mathf.Max(U(60), Screen.height * 0.12f);
            Rect box = new Rect(x, y, width, height);
            KmpUI.Box(box, KmpUI.Panel, KmpUI.Line);
            KmpUI.Rect(new Rect(x, y, width, U(3)), KmpUI.Accent);

            float pad = U(20);
            GUI.Label(new Rect(x + pad, y + U(3), width, headH - U(3)), "PLAYERS", new GUIStyle(KmpUI.Title) { fontSize = KmpUI.F(24) });
            GUI.Label(new Rect(x + pad, y + U(3), width - 2 * pad, headH - U(3)), $"{rows.Count} online", new GUIStyle(KmpUI.Small) { alignment = TextAnchor.MiddleRight });
            y += headH;

            // columns, right to left
            float cw = U(80);
            float sX = x + width - pad - cw, dX = sX - (showS ? cw : 0), kX = dX - (showD ? cw : 0);
            var colStyle = new GUIStyle(KmpUI.Hint) { fontStyle = FontStyle.Bold };
            var colRight = new GUIStyle(colStyle) { alignment = TextAnchor.MiddleRight };
            KmpUI.Rect(new Rect(x, y, width, colH), new Color(0f, 0f, 0f, 0.35f));
            GUI.Label(new Rect(x + pad, y, U(50), colH), "ID", colStyle);
            GUI.Label(new Rect(x + pad + U(56), y, U(200), colH), "NAME", colStyle);
            if (showS) GUI.Label(new Rect(sX, y, cw, colH), "SCORE", colRight);
            if (showD) GUI.Label(new Rect(dX, y, cw, colH), "DEATHS", colRight);
            if (showK) GUI.Label(new Rect(kX, y, cw, colH), "KILLS", colRight);
            y += colH;

            var cell = new GUIStyle(KmpUI.Body);
            var cellR = new GUIStyle(KmpUI.RightBold);
            var idStyle = new GUIStyle(KmpUI.Small);
            int i = 0;
            foreach (var score in rows)
            {
                Rect r = new Rect(x, y, width, rowH);
                bool mine = score.id == me;
                KmpUI.Rect(r, mine ? KmpUI.RowSelected : (i % 2 == 0 ? new Color(1f, 1f, 1f, 0.03f) : new Color(0f, 0f, 0f, 0f)));
                if (mine) KmpUI.Rect(new Rect(x, y, U(4), rowH), KmpUI.Accent);
                GUI.Label(new Rect(x + pad, y, U(50), rowH), score.id.ToString(), idStyle);
                cell.fontStyle = mine ? FontStyle.Bold : FontStyle.Normal;
                GUI.Label(new Rect(x + pad + U(56), y, kX - x - pad - U(60), rowH), score.name, cell);
                if (showS && score.score != int.MinValue) GUI.Label(new Rect(sX, y, cw, rowH), score.score.ToString(), cellR);
                if (showD && score.deaths != int.MinValue) GUI.Label(new Rect(dX, y, cw, rowH), score.deaths.ToString(), cellR);
                if (showK && score.kills != int.MinValue) GUI.Label(new Rect(kX, y, cw, rowH), score.kills.ToString(), cellR);
                y += rowH;
                i++;
            }
            if (rows.Count == 0) y += rowH;
            y += U(8);
            foreach (var line in info)
            {
                GUI.Label(new Rect(x + pad, y, width - 2 * pad, U(26)), line.name, new GUIStyle(KmpUI.Small) { alignment = TextAnchor.MiddleCenter });
                y += U(26);
            }
        }

        public class ScoreboardEntry
        {
            public int id;
            public string name;
            public int kills;
            public int deaths;
            public int score;
            public ScoreboardEntry(int id, string name, int kills, int deaths, int score)
            {
                this.id = id;
                this.name = name;
                this.kills = kills;
                this.deaths = deaths;
                this.score = score;
            }
        }
    }
}
