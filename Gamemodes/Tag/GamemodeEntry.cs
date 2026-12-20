using ServerKMP;
using ServerKMP.GamemodeApi;

namespace Tag
{
    /// <summary>
    /// Tag: everyone presses ready, then a few random players become taggers and the rest are runners.
    /// Everyone spawns on a different random point, taggers are frozen for a short intermission,
    /// then they have to click runners from up close. Tagged runners spectate.
    /// Taggers win if they tag every runner before the time runs out, runners win if anyone is still free when it does.
    /// </summary>
    public class GamemodeEntry : Gamemode
    {
        public static readonly Random rnd = new Random();
        private static readonly Dictionary<ushort, Action<MessageClientToServer.MessageBase_C2S>> messageHandlers = new Dictionary<ushort, Action<MessageClientToServer.MessageBase_C2S>>
        {
            { Packet_C2S.handshake, MessageHandlers.Handshake },
            { Packet_C2S.position, _ => { } },
            { Packet_C2S.requestScene, MessageHandlers.RequestScene },
            { Packet_C2S.shoot, _ => { } },
            { Packet_C2S.damage, MessageHandlers.Damage },
            { Packet_C2S.chat, MessageHandlers.Chat },
            { Packet_C2S.pickup, _ => { } },
            { Packet_C2S.password, MessageHandlers.Password },
            { Packet_C2S.tag, MessageHandlers.Tag },
        };
        public static Dictionary<ushort, Player> players = new Dictionary<ushort, Player>();

        public const string TaggerColor = "#ff3333", RunnerColor = "#3399ff";
        /// <summary>
        /// How far apart two players can be on the server for a tag to count: the reach, plus the bigger hitbox,
        /// plus ping slack (you see other players a bit in the past, and in Karlson people move fast).
        /// </summary>
        public static float ServerTagRange => Reach + 0.5f * Hitbox + 4.5f;

        public enum State { Lobby, Intermission, Playing, Ending }
        public static State state = State.Lobby;
        public static DateTime phaseEnd = DateTime.Now;
        private static uint phaseTask;
        private static bool phaseTaskActive;

        // ---- settings (console: taggers / tagtime), saved in tag_settings ----
        public static int TaggerCount = 1;
        public static int RoundSeconds = 300;
        public static float Reach = 3.5f;   // meters from the tagger's camera (tagreach)
        public static float Hitbox = 1f;    // runner hitbox size multiplier (taghitbox)
        public static int HeadStart = 5;    // seconds the taggers are frozen at the start (tagheadstart)
        public static bool XRay = true;     // taggers see runners through walls (tagxray)
        public static bool Slaps = true;    // runners can slap each other away (tagslap)
        public static float SlapForce = 22f; // impulse of a slap; the shotgun's is 42 (tagslapforce)
        public static readonly string[] TagCommands = { "taggers", "tagtime", "tagreach", "taghitbox", "tagheadstart", "tagxray", "tagslap", "tagslapforce", "tagstart", "tagstop", "tagstatus" };
        private const string SettingsFile = "tag_settings";

        public static void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (var line in File.ReadAllLines(SettingsFile))
                {
                    var kv = line.Split('=');
                    if (kv.Length != 2) continue;
                    if (kv[0].Trim() == "taggers" && int.TryParse(kv[1], out int t)) TaggerCount = Math.Clamp(t, 1, 100);
                    if (kv[0].Trim() == "time" && int.TryParse(kv[1], out int s)) RoundSeconds = Math.Clamp(s, 10, 36000);
                    if (kv[0].Trim() == "reach" && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)) Reach = Math.Clamp(r, 0.5f, 50f);
                    if (kv[0].Trim() == "hitbox" && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float h)) Hitbox = Math.Clamp(h, 0.1f, 10f);
                    if (kv[0].Trim() == "headstart" && int.TryParse(kv[1], out int hs)) HeadStart = Math.Clamp(hs, 0, 120);
                    if (kv[0].Trim() == "xray") XRay = kv[1].Trim() != "0";
                    if (kv[0].Trim() == "slap") Slaps = kv[1].Trim() != "0";
                    if (kv[0].Trim() == "slapforce" && float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sf)) SlapForce = Math.Clamp(sf, 0f, 200f);
                }
            }
            catch (Exception e) { Console.WriteLine("[Tag] couldn't read settings: " + e.Message); }
        }
        public static void SaveSettings()
        {
            try { File.WriteAllText(SettingsFile, FormattableString.Invariant($"taggers={TaggerCount}\ntime={RoundSeconds}\nreach={Reach}\nhitbox={Hitbox}\nheadstart={HeadStart}\nxray={(XRay ? 1 : 0)}\nslap={(Slaps ? 1 : 0)}\nslapforce={SlapForce}\n")); }
            catch (Exception e) { Console.WriteLine("[Tag] couldn't save settings: " + e.Message); }
        }

        public override void OnStart()
        {
            KMP_TaskScheduler.scheduledTasks.Clear();
            LoadSettings();
            state = State.Lobby;
            phaseTaskActive = false;
            NetworkManager.MOTD = Config.MOTD + " / Tag | Map " + MapManager.currentMap!.name;
        }
        public override void OnStop()
        {
            CancelPhaseTask();
            // leave clients clean for the next gamemode
            foreach (var id in players.Keys)
            {
                new MessageServerToClient.MessageGamerules().AddRule(MessageServerToClient.MessageGamerules.Rules.TagXRay, "").AddRule(MessageServerToClient.MessageGamerules.Rules.TagHud, "").AddRule(MessageServerToClient.MessageGamerules.Rules.TagMode, "0").Compile().Send(id);
                new MessageServerToClient.MessageFreeze(0f).Send(id);
                new MessageServerToClient.MessageNametagColor(id, "").SendToAll();
                new MessageServerToClient.MessageColorPlayer(id, "yellow").SendToAll();
                new MessageServerToClient.MessageHUDMessage(MessageServerToClient.MessageHUDMessage.ScreenPos.TopCenter, "").Send(id);
                new MessageServerToClient.MessageHUDMessage(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, "").Send(id);
                if (players[id].spectating != 0) players[id].ExitSpectate();
            }
            players.Clear();
            state = State.Lobby;
        }

        public override void ProcessMessage(MessageClientToServer.MessageBase_C2S message)
        {
            if (!messageHandlers.ContainsKey(message.RiptideId))
            {
                Console.WriteLine("[WARNING] Received known packet, but not registered in messageHandlers dictionary.");
                Console.WriteLine("[WARNING] Packet ID: " + message.RiptideId + " . Sent by client: " + message.fromId);
            }
            else if (message.RiptideId == Packet_C2S.handshake || players.ContainsKey(message.fromId))
                messageHandlers[message.RiptideId](message);
        }

        public override void OnPlayerDisconnect(ushort id)
        {
            if (!players.ContainsKey(id)) return;
            new MessageServerToClient.MessageKillFeed($"<color=red>({id}) {players[id].username} disconnected</color>").SendToAll();
            players[id].Destroy();
            players.Remove(id);
            new MessageServerToClient.MessagePlayerJoinLeave(id).SendToAll();
            // whoever was watching them needs someone else to watch
            foreach (var p in players.Values)
                if (p.spectating == id)
                    SpectateSomeone(p, 0);
            if (state == State.Intermission || state == State.Playing)
            {
                SendXRay();
                CheckRoundOver();
            }
            else if (state == State.Lobby)
                TryStartRound();
            UpdateScoreboard();
        }

        public override void OnAdminChanged(ushort id, bool admin)
        {
            if (!players.ContainsKey(id)) return;
            if (admin) players[id].EnableAdmin();
            else players[id].DisableAdmin();
            UpdateScoreboard();
        }

        public override void OnMapChange()
        {
            if (MapManager.currentMap!.isDefault)
                new MessageServerToClient.MessageMapChange(true, MapManager.currentMap.name, true).SendToAll();
            else
            {
                new MessageServerToClient.MessageMapChange(false, MapManager.currentMap.name, MapManager.currentMap.isLegacy).SendToAll();
                FileUploader.SendMapUploadRequest();
            }
            NetworkManager.MOTD = Config.MOTD + " / Tag | Map " + MapManager.currentMap!.name;
            if (state != State.Lobby)
            {
                new MessageServerToClient.MessageChatMessage("<color=yellow>Map changed, round cancelled.</color>").SendToAll();
                BackToLobby(false); // clients respawn themselves when the new map asks for the scene
            }
        }

        // ---------------- console ----------------
        public override IEnumerable<string> ConsoleCommands => TagCommands;

        public override IEnumerable<AdminSetting> AdminSettings => new[]
        {
            AdminSetting.Button(state == State.Lobby ? "Start round now" : "Stop round", state == State.Lobby ? "tagstart" : "tagstop",
                state == State.Lobby ? "skips the ready check (needs 2 players)" : $"round running, {FormatTime(SecondsLeft())} left"),
            AdminSetting.Number("Taggers per round", "taggers", TaggerCount, 1, 10, 1, "from the next round"),
            AdminSetting.Number("Round length (s)", "tagtime", RoundSeconds, 30, 1800, 30, "from the next round"),
            AdminSetting.Number("Head start (s)", "tagheadstart", HeadStart, 0, 60, 1, "how long taggers stay frozen"),
            AdminSetting.Number("Tag reach (m)", "tagreach", Reach, 0.5f, 15f, 0.5f, "how far taggers can tag"),
            AdminSetting.Number("Runner hitbox (x)", "taghitbox", Hitbox, 0.5f, 5f, 0.25f, "bigger = easier to tag"),
            AdminSetting.Toggle("Taggers see through walls", "tagxray", XRay),
            AdminSetting.Toggle("Runners can slap", "tagslap", Slaps, "click another runner to knock them away"),
            AdminSetting.Number("Slap force", "tagslapforce", SlapForce, 0f, 100f, 2f, "the shotgun is 42"),
        };
        public override bool OnConsoleCommand(string[] args)
        {
            if (!TagCommands.Contains(args[0].ToLower())) return false;
            Console.WriteLine(Command(args[0].ToLower(), args));
            return true;
        }

        /// <summary>Reach and hitbox size for the clients (they do the aiming).</summary>
        public static MessageServerToClient.MessageGamerules ClientRules() => new MessageServerToClient.MessageGamerules()
            .AddRule(MessageServerToClient.MessageGamerules.Rules.TagMode, "1")
            .AddRule(MessageServerToClient.MessageGamerules.Rules.TagReach, Reach.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .AddRule(MessageServerToClient.MessageGamerules.Rules.TagHitbox, Hitbox.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Compile();

        private static bool TryParseFloat(string s, out float v)
            => float.TryParse(s.Replace(',', '.').TrimEnd('m', 'x'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);

        /// <summary>Shared by the console and admins in chat (!taggers, !tagtime, ...).</summary>
        public static string Command(string cmd, string[] args)
        {
            switch (cmd)
            {
                case "taggers":
                    if (args.Length != 2 || !int.TryParse(args[1], out int t) || t < 1 || t > 100)
                        return $"taggers <1-100> - how many taggers each round (now {TaggerCount}, always at least 1 runner is left)";
                    TaggerCount = t;
                    SaveSettings();
                    return $"Taggers per round: {TaggerCount} (from the next round)";
                case "tagtime":
                    if (args.Length != 2 || !TryParseTime(args[1], out int s))
                        return $"tagtime <seconds | 90s | 5m> - round length (now {FormatTime(RoundSeconds)})";
                    RoundSeconds = s;
                    SaveSettings();
                    return $"Round length: {FormatTime(RoundSeconds)} (from the next round)";
                case "tagreach":
                    if (args.Length != 2 || !TryParseFloat(args[1], out float r) || r < 0.5f || r > 50f)
                        return $"tagreach <0.5-50> - how far taggers can tag, in meters (now {Reach:0.##})";
                    Reach = r;
                    SaveSettings();
                    ClientRules().SendToAll();
                    return $"Tag reach: {Reach:0.##}m (right away)";
                case "taghitbox":
                    if (args.Length != 2 || !TryParseFloat(args[1], out float h) || h < 0.1f || h > 10f)
                        return $"taghitbox <0.1-10> - runner hitbox size multiplier, 1 = normal, 2 = twice as big (now {Hitbox:0.##}x)";
                    Hitbox = h;
                    SaveSettings();
                    ClientRules().SendToAll();
                    return $"Hitbox: {Hitbox:0.##}x (right away)";
                case "tagheadstart":
                    if (args.Length != 2 || !int.TryParse(args[1].TrimEnd('s'), out int hs) || hs < 0 || hs > 120)
                        return $"tagheadstart <0-120> - seconds runners get before taggers are released (now {HeadStart})";
                    HeadStart = hs;
                    SaveSettings();
                    return $"Head start: {HeadStart}s (from the next round)";
                case "tagxray":
                    bool? on = args.Length == 2 ? Moderation.ParseOnOff(args[1]) : null;
                    if (on == null)
                        return $"tagxray on|off - taggers see runners through walls (now {(XRay ? "on" : "off")})";
                    XRay = on.Value;
                    SaveSettings();
                    SendXRay();
                    return $"Taggers see runners through walls: {(XRay ? "on" : "off")} (right away)";
                case "tagslap":
                {
                    bool? s2 = args.Length == 2 ? Moderation.ParseOnOff(args[1]) : null;
                    if (s2 == null) return $"tagslap on|off - runners can slap each other by clicking them (now {(Slaps ? "on" : "off")})";
                    Slaps = s2.Value;
                    SaveSettings();
                    return $"Slapping: {(Slaps ? "on" : "off")} (right away)";
                }
                case "tagslapforce":
                    if (args.Length != 2 || !TryParseFloat(args[1], out float f) || f < 0f || f > 200f)
                        return $"tagslapforce <0-200> - how hard a slap pushes, the shotgun is 42 (now {SlapForce:0.#})";
                    SlapForce = f;
                    SaveSettings();
                    return $"Slap force: {SlapForce:0.#} (right away)";
                case "tagstart":
                    if (state != State.Lobby) return "A round is already running.";
                    if (players.Count < 2) return "Need at least 2 players.";
                    StartRound();
                    return "Round started (ready check skipped).";
                case "tagstop":
                    if (state == State.Lobby) return "No round running.";
                    new MessageServerToClient.MessageChatMessage("<color=yellow>Round stopped by an admin.</color>").SendToAll();
                    BackToLobby(true);
                    return "Round stopped.";
                case "tagstatus":
                    return $"State: {state}, taggers per round: {TaggerCount}, round length: {FormatTime(RoundSeconds)}, reach: {Reach:0.##}m, hitbox: {Hitbox:0.##}x, head start: {HeadStart}s, x-ray: {(XRay ? "on" : "off")}, slaps: {(Slaps ? $"on ({SlapForce:0.#})" : "off")}, players: {players.Count}, ready: {players.Values.Count(x => x.ready)}"
                        + (state == State.Playing ? $", time left: {FormatTime(SecondsLeft())}, runners left: {RunnersLeft()}" : "");
            }
            return "";
        }

        private static bool TryParseTime(string s, out int seconds)
        {
            seconds = 0;
            s = s.Trim().ToLower();
            int mul = 1;
            if (s.EndsWith("m")) { mul = 60; s = s[..^1]; }
            else if (s.EndsWith("s")) s = s[..^1];
            if (!int.TryParse(s, out int v)) return false;
            seconds = v * mul;
            return seconds >= 10 && seconds <= 36000;
        }

        public static string FormatTime(int seconds) => $"{seconds / 60:D2}:{seconds % 60:D2}";
        public static int SecondsLeft() => Math.Max(0, (int)Math.Ceiling((phaseEnd - DateTime.Now).TotalSeconds));
        public static int RunnersLeft() => players.Values.Count(x => x.role == Role.Runner && !x.tagged);
        public static int TaggersLeft() => players.Values.Count(x => x.role == Role.Tagger);

        // ---------------- round flow ----------------
        private static void CancelPhaseTask()
        {
            if (phaseTaskActive) KMP_TaskScheduler.CancelTask(phaseTask);
            phaseTaskActive = false;
        }
        private static void SchedulePhase(Action a, DateTime when)
        {
            CancelPhaseTask();
            phaseTaskActive = true;
            phaseTask = KMP_TaskScheduler.Schedule(() => { phaseTaskActive = false; a(); }, when);
        }

        /// <summary>Starts the round once there are at least 2 players and all of them are ready.</summary>
        public static void TryStartRound()
        {
            if (state != State.Lobby) return;
            if (players.Count < 2) return;
            if (players.Values.All(x => x.ready))
                StartRound();
        }

        public static void StartRound()
        {
            var ids = players.Keys.OrderBy(_ => rnd.Next()).ToList();
            int taggers = Math.Clamp(TaggerCount, 1, ids.Count - 1);

            for (int i = 0; i < ids.Count; i++)
            {
                var p = players[ids[i]];
                p.role = i < taggers ? Role.Tagger : Role.Runner;
                p.tagged = false;
                p.ready = false;
                if (p.spectating != 0) p.ExitSpectate();
                p.Spawn(MapSpawn());
                string color = p.role == Role.Tagger ? TaggerColor : RunnerColor;
                new MessageServerToClient.MessageNametagColor(p.id, color).SendToAll();
                new MessageServerToClient.MessageColorPlayer(p.id, p.role == Role.Tagger ? "red" : "blue").SendToAll();
                if (p.role == Role.Tagger)
                    if (HeadStart > 0) new MessageServerToClient.MessageFreeze(HeadStart).Send(p.id);
                p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair,
                    $"<size=30><b>You're a</b></size>\n<size=72><b><color={color}>{(p.role == Role.Tagger ? "TAGGER" : "RUNNER")}</color></b></size>");
            }
            var taggerNames = string.Join(", ", players.Values.Where(x => x.role == Role.Tagger).Select(x => x.username));
            new MessageServerToClient.MessageChatMessage($"<color=yellow><b>»</b> Round started! Taggers: <color={TaggerColor}>{taggerNames}</color>. They're released in {HeadStart} seconds.</color>").SendToAll();

            state = State.Intermission;
            SendXRay(); // taggers see the runners through walls from the start
            phaseEnd = DateTime.Now.AddSeconds(HeadStart);
            SchedulePhase(() =>
            {
                state = State.Playing;
                phaseEnd = DateTime.Now.AddSeconds(RoundSeconds);
                foreach (var p in players.Values)
                {
                    if (p.role == Role.Tagger) new MessageServerToClient.MessageFreeze(0f).Send(p.id);
                    p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, p.role == Role.Tagger
                        ? $"<size=40><b><color={TaggerColor}>GO! Tag them!</color></b></size>"
                        : $"<size=40><b><color={RunnerColor}>The taggers are coming!</color></b></size>");
                }
                KMP_TaskScheduler.Schedule(() =>
                {
                    if (state != State.Playing) return;
                    foreach (var p in players.Values) p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, "");
                }, DateTime.Now.AddSeconds(2));
                SchedulePhase(() => EndRound(false, "Time's up!"), phaseEnd);
            }, phaseEnd);
            UpdateScoreboard();
        }

        /// <summary>
        /// Where everyone spawns: the original levels' own start point (where the vanilla game puts you),
        /// custom maps' spawn point (a random one if the map has several).
        /// </summary>
        public static Vector3 MapSpawn()
        {
            if (MapManager.currentMap!.isDefault)
                return MapManager.LevelStartSpawn;
            var spawns = MapManager.currentMap.map_data["spawn"];
            return spawns[rnd.Next(spawns.Count)].Item2;
        }

        public static void CheckRoundOver()
        {
            if (state != State.Intermission && state != State.Playing) return;
            if (players.Count < 2 || TaggersLeft() == 0 && RunnersLeft() == 0)
                EndRound(null, "Not enough players left.");
            else if (TaggersLeft() == 0)
                EndRound(false, "All taggers left.");
            else if (RunnersLeft() == 0)
                EndRound(true, "Everyone got tagged!");
        }

        /// <param name="taggersWon">true: taggers won, false: runners won, null: nobody</param>
        public static void EndRound(bool? taggersWon, string reason)
        {
            if (state != State.Intermission && state != State.Playing) return;
            state = State.Ending;
            SendXRay(); // off for everyone
            string result = taggersWon == null ? "<color=yellow>Round over</color>"
                : taggersWon.Value ? $"<color={TaggerColor}>TAGGERS WIN</color>" : $"<color={RunnerColor}>RUNNERS WIN</color>";
            foreach (var p in players.Values)
            {
                new MessageServerToClient.MessageFreeze(0f).Send(p.id);
                p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, $"<size=60><b>{result}</b></size>\n<size=25>{reason}</size>");
            }
            var survivors = players.Values.Where(x => x.role == Role.Runner && !x.tagged).Select(x => x.username).ToList();
            new MessageServerToClient.MessageChatMessage($"<color=yellow><b>»</b></color> <b>{result}</b> <color=yellow>{reason}" +
                (survivors.Count > 0 && taggersWon == false ? $" Survivors: {string.Join(", ", survivors)}." : "") + "</color>").SendToAll();
            SchedulePhase(() => BackToLobby(true), DateTime.Now.AddSeconds(6));
            UpdateScoreboard();
        }

        /// <summary>Everyone back to normal, unready, waiting for the next round.</summary>
        public static void BackToLobby(bool respawn)
        {
            CancelPhaseTask();
            state = State.Lobby;
            SendXRay(); // off (before the colors go back to yellow)
            foreach (var p in players.Values)
            {
                p.role = Role.None;
                p.tagged = false;
                p.ready = false;
                new MessageServerToClient.MessageFreeze(0f).Send(p.id);
                new MessageServerToClient.MessageNametagColor(p.id, "").SendToAll();
                new MessageServerToClient.MessageColorPlayer(p.id, "yellow").SendToAll();
                p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, "");
                if (respawn)
                {
                    if (p.spectating != 0) p.ExitSpectate();
                    p.RespawnLobby();
                }
            }
            UpdateScoreboard();
        }

        /// <summary>
        /// Tell every tagger which runners to show through walls (the ones still free), everyone else gets nothing.
        /// Sent at round start and whenever the runners change; an empty list turns it off.
        /// </summary>
        public static void SendXRay()
        {
            bool live = XRay && (state == State.Intermission || state == State.Playing);
            string runners = string.Join(",", players.Values.Where(x => x.role == Role.Runner && !x.tagged).Select(x => x.id));
            foreach (var p in players.Values)
                SendXRayTo(p, live && p.role == Role.Tagger ? runners : "");
        }
        public static void SendXRayTo(Player p, string ids)
            => new MessageServerToClient.MessageGamerules().AddRule(MessageServerToClient.MessageGamerules.Rules.TagXRay, ids).Compile().Send(p.id);

        public static void Tagged(Player tagger, Player victim)
        {
            victim.tagged = true;
            tagger.tags++;
            new MessageServerToClient.MessageKillFeed($"<color={TaggerColor}>{tagger.username}</color> tagged <color={RunnerColor}>{victim.username}</color>").SendToAll();
            new MessageServerToClient.MessageConfirmKill(victim.id).Send(tagger.id); // hit sound for the tagger
            victim.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, $"<size=45><b><color={TaggerColor}>You got tagged!</color></b></size>");
            ushort vid = victim.id;
            KMP_TaskScheduler.Schedule(() =>
            {
                if (players.TryGetValue(vid, out var v) && v.tagged && state == State.Playing)
                    v.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.AboveCrosshair, "");
            }, DateTime.Now.AddSeconds(3));
            SendXRay();
            SpectateSomeone(victim, tagger.id);
            foreach (var p in players.Values)
                if (p.spectating == victim.id)
                    SpectateSomeone(p, tagger.id);
            UpdateScoreboard();
            CheckRoundOver();
        }

        /// <summary>Spectate a player who's still in the game (preferred first if they are).</summary>
        public static void SpectateSomeone(Player p, ushort preferred)
        {
            var candidates = players.Values.Where(x => x.id != p.id && x.InGame).Select(x => x.id).ToList();
            if (candidates.Count == 0)
            {
                if (p.spectating != 0) p.ExitSpectate();
                return;
            }
            ushort target = candidates.Contains(preferred) ? preferred : candidates[rnd.Next(candidates.Count)];
            p.EnterSpectate(target);
        }

        // ---------------- HUD ----------------
        public override void ServerTick()
        {
            int ready = players.Values.Count(x => x.ready);
            foreach (var p in players.Values)
            {
                p.Hud(MessageServerToClient.MessageHUDMessage.ScreenPos.TopCenter, TopText(p, ready)); // older clients
                p.TagHud(HudState(p, ready));
            }
        }

        /// <summary>phase,seconds,role,tagged,runnersLeft,ready,players,meReady,roundSeconds (see the client's TagMode.SetHud)</summary>
        private static string HudState(Player p, int ready)
        {
            string phase = state == State.Lobby ? "L" : state == State.Intermission ? "I" : state == State.Playing ? "P" : "E";
            int secs = state == State.Intermission || state == State.Playing ? SecondsLeft() : 0;
            string role = p.role == Role.Tagger ? "T" : p.role == Role.Runner ? "R" : state == State.Lobby ? "N" : "S";
            return $"{phase},{secs},{role},{(p.tagged ? 1 : 0)},{RunnersLeft()},{ready},{players.Count},{(p.ready ? 1 : 0)},{RoundSeconds}";
        }

        private static string RoleLine(Player p)
        {
            if (p.role == Role.Tagger) return $"<size=26><b><color={TaggerColor}>TAGGER</color></b></size>";
            if (p.role == Role.Runner) return p.tagged
                ? $"<size=26><b><color={RunnerColor}>RUNNER</color></b> <color=#aaaaaa>(tagged, spectating)</color></size>"
                : $"<size=26><b><color={RunnerColor}>RUNNER</color></b></size>";
            return "<size=26><color=#aaaaaa>SPECTATING</color></size>"; // joined mid-round
        }

        private static string TopText(Player p, int ready)
        {
            switch (state)
            {
                case State.Lobby:
                    if (players.Count < 2)
                        return "<size=30><b>TAG</b></size>\n<size=20>Waiting for players (need at least 2)</size>";
                    return $"<size=30><b>TAG</b></size>\n<size=20>Ready: {ready}/{players.Count} - press <b>F</b> or type !ready</size>\n" +
                        (p.ready ? "<size=22><color=#44ff44><b>READY</b></color></size>" : "<size=22><color=#ff5555><b>NOT READY</b></color></size>");
                case State.Intermission:
                    return $"<size=35>{FormatTime(RoundSeconds)}</size>\n{RoleLine(p)}\n<size=20>Taggers released in {SecondsLeft()}</size>";
                case State.Playing:
                    return $"<size=35>{FormatTime(SecondsLeft())}</size>\n{RoleLine(p)}\n<size=20>Runners left: {RunnersLeft()}</size>";
                default:
                    return $"<size=35>{FormatTime(0)}</size>\n{RoleLine(p)}";
            }
        }

        public static void UpdateScoreboard()
        {
            new MessageServerToClient.MessageUpdateScoreboard(players.Select(x => (x.Key, x.Value.username + ScoreTag(x.Value), int.MinValue, int.MinValue, x.Value.tags)).ToList())
                .AddEntry(ushort.MaxValue, "<color=#00FF00>" + Config.MOTD + $" / Tag</color> <color=#777777>●</color> Map <color=yellow>{MapManager.currentMap!.name}</color>", int.MinValue, int.MinValue, int.MinValue)
                .Compile().SendToAll();
        }
        private static string ScoreTag(Player p)
        {
            if (p.role == Role.Tagger) return $" <color={TaggerColor}>[TAGGER]</color>";
            if (p.role == Role.Runner) return p.tagged ? " <color=#888888>[TAGGED]</color>" : $" <color={RunnerColor}>[RUNNER]</color>";
            if (state == State.Lobby) return p.ready ? " <color=#44ff44>[READY]</color>" : " <color=#888888>[not ready]</color>";
            return " <color=#888888>[spectating]</color>";
        }
    }
}
