using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;

namespace KarlsonMP
{
    public static class ServerBrowser
    {
        static GameObject go;
        static ServerBrowserBehaviour behaviour;

        public static void Start()
        {
            go = new GameObject("ServerBrowser");
            behaviour = go.AddComponent<ServerBrowserBehaviour>();
        }
        public static void Destroy()
        {
            if (go) UnityEngine.Object.Destroy(go);
            go = null;
            ServerBrowserBehaviour.QueryClient?.Disconnect();
            ServerBrowserBehaviour.QueryClient = null;
        }
        public static void Connect(string ip)
        {
            if (go)
                behaviour.Connect(ip);
            else
            {
                var browser = new ServerBrowserBehaviour();
                browser.LoadPrefs();
                browser.Connect(ip);
            }
        }
    }

    public class ServerBrowserBehaviour : MonoBehaviour
    {
        public void Start()
        {
            grayTx = new Texture2D(1, 1);
            grayTx.SetPixel(0, 0, new Color(35f / 255f, 31f / 255f, 32f / 255f));
            grayTx.Apply();
            blackTx = new Texture2D(1, 1);
            blackTx.SetPixel(0, 0, new Color(0, 0, 0));
            blackTx.Apply();
            listTx = new Texture2D(1, 1);
            listTx.SetPixel(0, 0, new Color(25f / 255f, 21f / 255f, 22f / 255f));
            listTx.Apply();
            listAlt = new Texture2D(1, 1);
            listAlt.SetPixel(0, 0, new Color(15f / 255f, 11f / 255f, 12f / 255f));
            listAlt.Apply();

            LoadPrefs();
        }
        public void LoadPrefs()
        {
            if (File.Exists(Path.Combine(Loader.KMP_ROOT, "prefs")))
            {
                using (BinaryReader br = new BinaryReader(File.OpenRead(Path.Combine(Loader.KMP_ROOT, "prefs"))))
                {
                    userName = br.ReadString();
                    ushort x = br.ReadUInt16();
                    while (x-- > 0)
                        favorites.Add(br.ReadString());
                    x = br.ReadUInt16();
                    while (x-- > 0)
                        recent.Add(br.ReadString());
                }
            }
        }

        void SavePrefs()
        {
            using (BinaryWriter bw = new BinaryWriter(File.OpenWrite(Path.Combine(Loader.KMP_ROOT, "prefs"))))
            {
                bw.Write(userName);
                bw.Write((ushort)favorites.Count);
                foreach (var x in favorites)
                    bw.Write(x);
                bw.Write((ushort)recent.Count);
                foreach (var x in recent)
                    bw.Write(x);
            }
        }

        public void Connect(string ip)
        {
            PlaytimeLogic.Disconnect();
            if (!ip.Contains(':'))
                ip += ":11337";
            // add server to recent
            if (recent.Contains(ip))
                recent.Remove(ip);
            recent.Insert(0, ip);
            SavePrefs();
            ServerBrowser.Destroy();
            // resolve server name
            try
            {
                string hostname = ip.Split(':')[0];
                NetworkManager.Connect(Loader.ToIPAddress(hostname).ToString() + ':' + ip.Split(':')[1], userName);
            }
            catch (Exception ex)
            {
                KMP_Console.Log($"[ServerBrowser] Failed to connect to '{ip}': " + ex.ToString());
                PlaytimeLogic.DisconnectToBrowser();
            }
        }

        string userName;
        List<string> favorites = new List<string>(), recent = new List<string>();
        Texture2D grayTx, blackTx, listTx, listAlt;
        GUIStyle vAlign = null, listBtn;

        int tab = 0;
        string[] toolbar = new string[] { "Favorites", "Recent", "Public" };
        string selectedServer = "";
        Vector2 scrollPos = new Vector2(0, 0);
        bool addServer = false;
        string sbAddr = "";

        Dictionary<string, (string, ushort, ushort, ulong)> ServerQueryCache = new Dictionary<string, (string, ushort, ushort, ulong)>();
        public static Riptide.Client QueryClient;
        string QueryServerAddr;
        void QueryServer(string addr)
        {
            if (QueryClient != null) return; // already querying a server
            QueryServerAddr = addr;
            QueryClient = new Riptide.Client("QueryClient");
            QueryClient.Connect(Loader.ToIPAddress(addr.Split(':')[0]).ToString() + ':' + addr.Split(':')[1]);
            QueryClient.MessageReceived += QueryClient_MessageReceived;
            QueryClient.ConnectionFailed += QueryClient_ConnectionFailed;
        }

        private void QueryClient_ConnectionFailed(object sender, Riptide.ConnectionFailedEventArgs e)
        {
            ServerQueryCache.Add(QueryServerAddr, (QueryServerAddr + " | <color=red>Failed to ping server</color>", 0, 0, ulong.MaxValue));
            QueryClient = null;
        }

        static string EscapeMOTD(string str)
        {
            str = str.Trim();
            // we allow at most one '\n' and all tags except <size>
            if (str.Contains("\n"))
            {
                int idx = str.IndexOf("\n");
                if (str.Substring(idx + 1).Contains("\n"))
                    str = str.Substring(0, idx) + "\n" + str.Substring(idx + 1).Replace("\n", " ");
            }
            return str.Replace("<size", "<<i></i>size").Replace("</size", "<<i></i>/size");
        }

        private void QueryClient_MessageReceived(object sender, Riptide.MessageReceivedEventArgs e)
        {
            try
            {
                ServerQueryCache.Add(QueryServerAddr, (EscapeMOTD(e.Message.GetString()), e.Message.GetUShort(), e.Message.GetUShort(), e.Message.GetULong()));
            }
            catch
            {
                try
                {
                    ServerQueryCache.Add(QueryServerAddr, (EscapeMOTD(e.Message.GetString()), e.Message.GetUShort(), e.Message.GetUShort(), 0));
                }
                catch
                {
                    try
                    {
                        ServerQueryCache.Add(QueryServerAddr, (EscapeMOTD(e.Message.GetString()), 0, 0, 0));
                    }
                    catch
                    {
                        ServerQueryCache.Add(QueryServerAddr, (QueryServerAddr + " | <color=red>Query error</color>", 0, 0, ulong.MaxValue));
                    }
                }
            }
            QueryClient.Disconnect();
            QueryClient = null;
        }

        string[] emptyText = new string[] {
            "No favorites yet. Click <b>+ ADD SERVER</b> and enter an IP.",
            "Servers you join show up here.",
            "There's no public server list yet. Ask whoever hosts for their IP and add it to your favorites.",
        };

        // what a row shows, worked out from the ping result
        void Describe(string addr, out string title, out string sub, out string status, out Color statusColor, out string players)
        {
            title = addr; sub = addr; players = "";
            if (!ServerQueryCache.TryGetValue(addr, out var q))
            {
                status = "PINGING"; statusColor = KmpUI.Warn;
                return;
            }
            if (q.Item4 == ulong.MaxValue)
            {
                status = "OFFLINE"; statusColor = KmpUI.Bad;
                return;
            }
            string motd = q.Item1 ?? "";
            int nl = motd.IndexOf('\n');
            title = nl >= 0 ? motd.Substring(0, nl) : motd;
            if (title.Trim().Length == 0) title = addr;
            if (nl >= 0) sub = addr + "   <color=#5c5c66>|</color>   " + motd.Substring(nl + 1);
            players = q.Item3 > 0 ? $"{q.Item2} <color=#5c5c66>/</color> {q.Item3}" : "";
            if (q.Item4 < NetworkManager.ProtocolVersion) { status = "OLD SERVER"; statusColor = KmpUI.Bad; }
            else if (q.Item4 > NetworkManager.ProtocolVersion) { status = "OLD CLIENT"; statusColor = KmpUI.Bad; }
            else { status = "ONLINE"; statusColor = KmpUI.Good; }
        }

        public void OnGUI()
        {
            KmpUI.Begin();
            float W = Screen.width, H = Screen.height;
            float U(float v) => KmpUI.U(v);
            Event e = Event.current;

            // keyboard: Esc closes the popup, Enter connects / adds
            if (e.type == EventType.KeyDown)
            {
                if (addServer && e.keyCode == KeyCode.Escape) { addServer = false; e.Use(); }
                else if (addServer && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { AddServerConfirm(); e.Use(); }
                else if (!addServer && selectedServer != "" && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUIUtility.keyboardControl == 0)
                { Connect(selectedServer); e.Use(); return; }
            }

            KmpUI.Rect(new Rect(0, 0, W, H), KmpUI.Bg);
            GUI.enabled = !addServer;

            // ---- header ----
            float headH = U(64), side = U(28);
            KmpUI.Rect(new Rect(0, 0, W, headH), KmpUI.Hex("08080a"));
            KmpUI.Rect(new Rect(0, headH - 1, W, 1), KmpUI.Line);
            string logo = $"KARLSON<color={KmpUI.AccentHex}>MP</color>";
            float logoW = KmpUI.Title.CalcSize(new GUIContent("KARLSONMP")).x;
            GUI.Label(new Rect(side, 0, logoW + U(10), headH), logo, KmpUI.Title);
            int newTab = KmpUI.Tabs(new Rect(side + logoW + U(40), 0, U(360), headH), tab, toolbar);
            if (newTab != tab) { tab = newTab; selectedServer = ""; scrollPos = Vector2.zero; }

            float bx = W - side - U(90);
            if (KmpUI.Button(new Rect(bx, (headH - U(34)) / 2, U(90), U(34)), "EXIT")) Application.Quit();
            float fieldW = U(220);
            float fx = bx - U(24) - fieldW;
            GUI.Label(new Rect(fx - U(90), 0, U(84), headH), "NAME", new GUIStyle(KmpUI.Small) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold });
            userName = GUI.TextField(new Rect(fx, (headH - U(34)) / 2, fieldW, U(34)), userName ?? "", 32, KmpUI.Field);

            // ---- column header + actions ----
            float colY = headH, colH = U(52);
            float listX = side, listW = W - side * 2;
            float statusW = U(120), playersW = U(110);
            float statusX = listX + listW - statusW - U(16);
            float playersX = statusX - U(20) - playersW;
            GUI.Label(new Rect(listX + U(20), colY, U(200), colH), "SERVER", KmpUI.Hint);
            GUI.Label(new Rect(playersX, colY, playersW, colH), "PLAYERS", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });
            GUI.Label(new Rect(statusX, colY, statusW, colH), "STATUS", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleCenter });
            float ax = listX + listW;
            if (tab == 0)
            {
                ax -= U(150);
                if (KmpUI.Button(new Rect(ax, colY + (colH - U(32)) / 2, U(150), U(32)), "+ ADD SERVER", true))
                {
                    addServer = true;
                    sbAddr = "";
                }
            }
            if (tab != 2)
            {
                ax -= U(110);
                if (KmpUI.Button(new Rect(ax, colY + (colH - U(32)) / 2, U(100), U(32)), "REFRESH", false, QueryClient == null))
                    ServerQueryCache.Clear();
            }

            // ---- server list ----
            List<string> serverList = tab == 0 ? favorites : tab == 1 ? recent : null;
            float footH = U(80);
            float listY = colY + colH;
            float listH = H - listY - footH - U(12);
            float rowH = U(66), gap = U(4);
            if (serverList == null || serverList.Count == 0)
            {
                var empty = new GUIStyle(KmpUI.Body) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                empty.normal.textColor = KmpUI.TextDim;
                GUI.Label(new Rect(listX + U(40), listY, listW - U(80), listH * 0.6f), emptyText[tab], empty);
            }
            else
            {
                float contentH = serverList.Count * (rowH + gap);
                bool scroll = contentH > listH;
                scrollPos = GUI.BeginScrollView(new Rect(listX, listY, listW, listH), scrollPos, new Rect(0, 0, listW - (scroll ? U(16) : 0), contentH));
                float rw = listW - (scroll ? U(16) : 0);
                float pX = playersX - listX, sX = statusX - listX - (scroll ? U(16) : 0);
                pX -= scroll ? U(16) : 0;
                string toConnect = null;
                for (int i = 0; i < serverList.Count; i++)
                {
                    string addr = serverList[i];
                    if (!ServerQueryCache.ContainsKey(addr) && QueryServerAddr != addr) QueryServer(addr);
                    Describe(addr, out string title, out string sub, out string status, out Color sc, out string players);

                    Rect r = new Rect(0, i * (rowH + gap), rw, rowH);
                    bool sel = selectedServer == addr;
                    bool hover = GUI.enabled && KmpUI.Hover(r);
                    KmpUI.Rect(r, sel ? KmpUI.RowSelected : hover ? KmpUI.RowHover : (i % 2 == 0 ? KmpUI.Row : KmpUI.RowAlt));
                    if (sel) KmpUI.Rect(new Rect(r.x, r.y, U(4), r.height), KmpUI.Accent);

                    float tx = r.x + U(20), tw = pX - U(30) - tx;
                    GUI.Label(new Rect(tx, r.y + U(10), tw, U(26)), title, new GUIStyle(KmpUI.BodyBold) { fontSize = KmpUI.F(17) });
                    GUI.Label(new Rect(tx, r.y + U(36), tw, U(20)), sub, KmpUI.Small);
                    if (players != "")
                        GUI.Label(new Rect(pX, r.y, playersW, rowH), players, new GUIStyle(KmpUI.RightBold) { fontSize = KmpUI.F(17) });
                    float pw = KmpUI.PillWidth(status);
                    KmpUI.Pill(new Rect(sX + (statusW - pw) / 2, r.y + (rowH - U(22)) / 2, pw, U(22)), status, sc);

                    if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    {
                        if (sel && e.clickCount >= 2) toConnect = addr;
                        selectedServer = addr;
                        GUIUtility.keyboardControl = 0;
                    }
                }
                GUI.EndScrollView();
                if (toConnect != null) { GUI.enabled = true; Connect(toConnect); return; }
            }

            // ---- footer: selected server + actions ----
            float footY = H - footH;
            KmpUI.Rect(new Rect(0, footY, W, footH), KmpUI.Hex("08080a"));
            KmpUI.Rect(new Rect(0, footY, W, 1), KmpUI.Line);
            float btnH = U(42), btnY = footY + (footH - btnH) / 2;
            float cx = W - side - U(170);
            bool nameOk = !string.IsNullOrEmpty(userName) && userName.Trim().Length >= 3;
            if (selectedServer != "")
            {
                Describe(selectedServer, out string title, out string sub, out _, out _, out _);
                float infoW = cx - U(230) - side - U(20);
                GUI.Label(new Rect(side, footY + U(14), infoW, U(28)), title, KmpUI.Heading);
                GUI.Label(new Rect(side, footY + U(42), infoW, U(22)), nameOk ? selectedServer + "   <color=#5c5c66>double-click or Enter to join</color>" : $"<color={KmpUI.BadHex}>Pick a name first (at least 3 characters)</color>", KmpUI.Small);

                if (KmpUI.Button(new Rect(cx, btnY, U(170), btnH), "CONNECT", true, nameOk))
                { GUI.enabled = true; Connect(selectedServer); return; }
                bool fav = favorites.Contains(selectedServer);
                if (KmpUI.Button(new Rect(cx - U(220), btnY, U(210), btnH), fav ? "REMOVE FAVORITE" : "ADD TO FAVORITES"))
                {
                    if (fav) { favorites.Remove(selectedServer); if (tab == 0) selectedServer = ""; }
                    else favorites.Add(selectedServer);
                    SavePrefs();
                }
            }
            else
            {
                GUI.Label(new Rect(side, footY, W - side * 2, footH), tab == 2 ? "" : "Select a server", KmpUI.Small);
            }
            GUI.Label(new Rect(0, footY - U(26), W - side, U(22)), "BetterKarlsonMP", new GUIStyle(KmpUI.Hint) { alignment = TextAnchor.MiddleRight });

            GUI.enabled = true;

            // ---- add server popup ----
            if (addServer)
            {
                KmpUI.Dim();
                float pw = U(460), ph = U(210);
                Rect p = new Rect((W - pw) / 2, (H - ph) / 2, pw, ph);
                KmpUI.Box(p, KmpUI.Hex("111114"), KmpUI.Line);
                KmpUI.Rect(new Rect(p.x, p.y, p.width, U(3)), KmpUI.Accent);
                GUI.Label(new Rect(p.x + U(24), p.y + U(18), pw, U(30)), "ADD SERVER", KmpUI.Heading);
                GUI.Label(new Rect(p.x + U(24), p.y + U(48), pw - U(48), U(20)), "IP or IP:port. The port is 11337 if you leave it out.", KmpUI.Small);
                GUI.SetNextControlName("kmpAddServer");
                sbAddr = GUI.TextField(new Rect(p.x + U(24), p.y + U(80), pw - U(48), U(38)), sbAddr ?? "", 128, KmpUI.Field);
                GUI.FocusControl("kmpAddServer");
                float bw = (pw - U(48) - U(12)) / 2;
                if (KmpUI.Button(new Rect(p.x + U(24), p.yMax - U(24) - U(40), bw, U(40)), "CANCEL")) addServer = false;
                if (KmpUI.Button(new Rect(p.x + U(36) + bw, p.yMax - U(24) - U(40), bw, U(40)), "ADD", true, sbAddr.Trim().Length > 0)) AddServerConfirm();
            }
        }

        void AddServerConfirm()
        {
            sbAddr = (sbAddr ?? "").Replace("\n", "").Trim();
            if (sbAddr.Length == 0) return;
            if (!sbAddr.Contains(':'))
                sbAddr += ":11337";
            if (favorites.Contains(sbAddr))
                favorites.Remove(sbAddr); // move server to top of list
            favorites.Insert(0, sbAddr);
            selectedServer = sbAddr;
            addServer = false;
            GUIUtility.keyboardControl = 0;
            SavePrefs();
        }

        public void Update()
        {
            QueryClient?.Update();
        }
    }
}
