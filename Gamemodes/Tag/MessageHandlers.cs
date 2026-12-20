using ServerKMP;
using ServerKMP.GamemodeApi;
using System.Text.RegularExpressions;
using static Tag.GamemodeEntry;

namespace Tag
{
    public static class MessageHandlers
    {
        public static void Handshake(MessageClientToServer.MessageBase_C2S _base)
        {
            var handshake = (MessageClientToServer.MessageHandshake)_base;
            if (!Regex.IsMatch(handshake.username, "^[a-zA-Z0-9_\\.]+$"))
            {
                NetManager.KickClient(handshake.fromId, "Invalid username. Please use only alphanumerical and '_', '.'.");
                return;
            }
            if (handshake.username.Length < 3 || handshake.username.Length > 32)
            {
                NetManager.KickClient(handshake.fromId, "Invalid username. Username can only be 3-32 characters long.");
                return;
            }
            if (players.Any(x => NetworkManager.usernameDatabase[x.Key].ToLower() == handshake.username.ToLower()))
            {
                NetManager.KickClient(handshake.fromId, "Someone else is already using that username.");
                return;
            }
            players.Add(handshake.fromId, new Player(handshake.fromId, handshake.username));
            if (Admins.IsAdmin(handshake.fromId)) players[handshake.fromId].EnableAdmin(); // stays admin when the gamemode changes

            new MessageServerToClient.MessagePlayerJoinLeave(handshake.fromId, handshake.username).SendToAll(handshake.fromId);
            new MessageServerToClient.MessageKillFeed($"<color=green>({handshake.fromId}) {handshake.username} connected</color>").SendToAll(handshake.fromId);

            // turn on the tag controls (left click to tag, F to ready)
            ClientRules().Send(handshake.fromId);

            if (MapManager.currentMap!.isDefault)
                new MessageServerToClient.MessageMapChange(true, MapManager.currentMap.name, true).Send(handshake.fromId);
            else
            {
                new MessageServerToClient.MessageMapChange(false, MapManager.currentMap.name, MapManager.currentMap.isLegacy).Send(handshake.fromId);
                FileUploader.SendMapUploadRequest(handshake.fromId);
            }
            if (state != State.Lobby)
                new MessageServerToClient.MessageChatMessage("<color=yellow>A round is running, you'll spectate until the next one.</color>").Send(handshake.fromId);
            else
                new MessageServerToClient.MessageChatMessage("<color=yellow>This is <b>Tag</b>. Press <b>F</b> (or type !ready) when you're ready.</color>").Send(handshake.fromId);
            UpdateScoreboard();
        }

        public static void RequestScene(MessageClientToServer.MessageBase_C2S _base)
        {
            ushort from = _base.fromId;
            new MessageServerToClient.MessageInitialPlayerList(players.Where(x => x.Key != from).Select(x => (x.Key, NetworkManager.usernameDatabase[x.Key])).ToList()).Send(from);
            var p = players[from];
            p.ResetHud();
            // everyone else's colors
            foreach (var o in players.Values)
                if (o.id != from && o.role != Role.None)
                {
                    new MessageServerToClient.MessageNametagColor(o.id, o.role == Role.Tagger ? TaggerColor : RunnerColor).Send(from);
                    new MessageServerToClient.MessageColorPlayer(o.id, o.role == Role.Tagger ? "red" : "blue").Send(from);
                }
            if (p.role == Role.Tagger && (state == State.Intermission || state == State.Playing))
                SendXRay(); // reloaded mid-round: show the runners again
            if (state == State.Lobby || state == State.Ending)
                p.RespawnLobby();
            else if (p.InGame)
                p.Spawn(MapSpawn()); // reloaded mid-round (map file download etc.)
            else
            {
                p.Spawn(MapSpawn());
                SpectateSomeone(p, 0);
            }
        }

        public static void Damage(MessageClientToServer.MessageBase_C2S _base)
        {
            var damage = (MessageClientToServer.MessageDamage)_base;
            // nobody shoots in tag, the only "damage" is dying on your own (falling off the map): put them back somewhere
            if (damage.victim != damage.fromId) return;
            var p = players[damage.fromId];
            if (p.spectating != 0) return;
            p.Spawn(MapSpawn());
        }

        public static void Tag(MessageClientToServer.MessageBase_C2S _base)
        {
            var tag = (MessageClientToServer.MessageTag)_base;
            if (!players.TryGetValue(tag.fromId, out var tagger) || !players.TryGetValue(tag.victim, out var victim)) return;
            if (TrySlap(tagger, victim)) return;
            if (state != State.Playing) return;
            if (tagger.role != Role.Tagger || tagger.spectating != 0) return;
            if (victim.role != Role.Runner || victim.tagged) return;
            // the client only lets you tag within the reach, check it here too (with a lot of room for ping)
            if (!TickManager.netObjects.TryGetValue(tagger.id, out var a) || !TickManager.netObjects.TryGetValue(victim.id, out var b)) return;
            Vector3 d = a.pos - b.pos;
            float dist = MathF.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
            if (dist > ServerTagRange)
            {
                Console.WriteLine($"[Tag] ignored tag {tagger.username} -> {victim.username}, {dist:0.0}m apart");
                return;
            }
            Tagged(tagger, victim);
        }

        static readonly Dictionary<ushort, DateTime> nextSlap = new Dictionary<ushort, DateTime>();
        const double SlapCooldown = 0.8;

        /// <summary>
        /// A runner clicked another runner (or anyone clicked anyone outside a round): slap them away from you.
        /// Only the one who gets slapped moves, like getting hit by a weaker shotgun blast.
        /// </summary>
        static bool TrySlap(Player from, Player victim)
        {
            bool playing = state == State.Playing;
            bool runners = from.role == Role.Runner && !from.tagged && victim.role == Role.Runner && !victim.tagged;
            if (playing && !runners) return false; // a tagger's click is a tag, not a slap
            if (!Slaps || from.id == victim.id || from.spectating != 0 || victim.spectating != 0) return true;
            if (nextSlap.TryGetValue(from.id, out var t) && t > DateTime.Now) return true;
            if (!TickManager.netObjects.TryGetValue(from.id, out var a) || !TickManager.netObjects.TryGetValue(victim.id, out var b)) return true;
            Vector3 d = b.pos - a.pos;
            float dist = MathF.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
            if (dist > ServerTagRange) return true;
            nextSlap[from.id] = DateTime.Now.AddSeconds(SlapCooldown);
            // straight away from the slapper, flat, plus a little lift so friction doesn't eat it
            float flat = MathF.Sqrt(d.x * d.x + d.z * d.z);
            Vector3 dir = flat > 0.01f ? new Vector3(d.x / flat, 0f, d.z / flat) : new Vector3(1f, 0f, 0f);
            Vector3 impulse = new Vector3(dir.x * SlapForce, SlapForce * 0.35f, dir.z * SlapForce);
            new MessageServerToClient.MessagePush(impulse, from.id).Send(victim.id);
            new MessageServerToClient.MessageKillFeed($"{from.username} slapped {victim.username}").Send(victim.id);
            new MessageServerToClient.MessageKillFeed($"{from.username} slapped {victim.username}").Send(from.id);
            return true;
        }

        public static void Chat(MessageClientToServer.MessageBase_C2S _base)
        {
            var chat = (MessageClientToServer.MessageChat)_base;
            var me = players[chat.fromId];
            if (chat.message.StartsWith("!"))
            {
                var args = chat.message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (args.Length == 0) return;
                string cmd = args[0].ToLower();
                if (cmd == "!ready" || cmd == "!r")
                {
                    if (state != State.Lobby)
                    {
                        new MessageServerToClient.MessageChatMessage("<color=yellow>A round is running, wait for the next one.</color>").Send(chat.fromId);
                        return;
                    }
                    me.ready = !me.ready;
                    UpdateScoreboard();
                    TryStartRound();
                    return;
                }
                if (cmd == "!admin")
                {
                    if (me.admin)
                        new MessageServerToClient.MessageChatMessage("You are already an admin!").Send(chat.fromId);
                    else
                        NetManager.RequestPassword(chat.fromId, "Enter the admin password");
                    return;
                }
                if (!me.admin) return;
                if (cmd == "!map")
                {
                    if (args.Length == 1) new MessageServerToClient.MessageChatMessage("Usage: !map <map_name>").Send(chat.fromId);
                    else MapManager.LoadMap(args[1]);
                    return;
                }
                if (cmd == "!gamemode")
                {
                    if (args.Length == 1) new MessageServerToClient.MessageChatMessage("Usage: !gamemode <gamemode>").Send(chat.fromId);
                    else GamemodeManager.LoadGamemode(args[1]);
                    return;
                }
                if (TagCommands.Contains(cmd.Substring(1)))
                {
                    string reply = Command(cmd.Substring(1), args);
                    new MessageServerToClient.MessageChatMessage("<color=#aaaaaa>" + reply.Replace("<", "<<i></i>") + "</color>").Send(chat.fromId);
                    return;
                }
                if (cmd.Length > 1 && Moderation.CommandNames.Contains(cmd.Substring(1)))
                {
                    var modArgs = (string[])args.Clone();
                    modArgs[0] = cmd.Substring(1);
                    string? reply = Moderation.HandleCommand(modArgs, NetworkManager.usernameDatabase[chat.fromId]);
                    if (reply != null)
                        new MessageServerToClient.MessageChatMessage("<color=#aaaaaa>" + reply.Replace("<", "<<i></i>") + "</color>").Send(chat.fromId);
                    return;
                }
                if (cmd == "!help")
                {
                    new MessageServerToClient.MessageChatMessage("<color=#aaaaaa>Everyone: !ready. Admin: !taggers <n> !tagtime <90s|5m> !tagreach <m> !taghitbox <x> !tagheadstart <s> !tagxray on|off !tagstart !tagstop !tagstatus !map !gamemode !o !kick !ban !unban !bans !timeout !untimeout !slide !jump !players, plus every server console command (!cmds)</color>").Send(chat.fromId);
                    return;
                }
                if (cmd == "!o")
                {
                    if (chat.message.Length < 4) new MessageServerToClient.MessageChatMessage("Usage: !o <message>").Send(chat.fromId);
                    else new MessageServerToClient.MessageChatMessage(me.username + " has an announcment:\n<size=25><color=red>(!)</color> " + chat.message.Substring(3) + "</size>").SendToAll();
                    return;
                }
                // anything else the server console knows (!maps, !cmds, !op, ...)
                Admins.RunFromChat(chat.fromId, args);
                return;
            }
            string msg = chat.message.Replace("<", "<<i></i>");
            Console.WriteLine($"[CHAT] {me.username} : {msg}");
            new MessageServerToClient.MessageChatMessage($"{me.username} : {msg}").SendToAll();
        }

        public static void Password(MessageClientToServer.MessageBase_C2S _base)
        {
            var password = (MessageClientToServer.MessagePassword)_base;
            if (password.password != File.ReadAllText("adminpass"))
                NetManager.KickClient(password.fromId, "Invalid admin password.");
            else
            {
                players[password.fromId].EnableAdmin();
                UpdateScoreboard();
            }
        }
    }
}
