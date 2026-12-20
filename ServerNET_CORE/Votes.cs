using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ServerKMP
{
    /// <summary>
    /// Player votes, so a server without an admin online still works:
    ///   !votekick &lt;id|name&gt; [reason]  kick someone (blocked from rejoining for a few minutes)
    ///   !votemap &lt;map&gt;                 switch map
    ///   !votemode &lt;gamemode&gt;            switch gamemode
    /// then !yes / !no (F1 / F2 on the modded client, which also has a map/gamemode picker on M).
    /// One vote at a time. Admins can turn each kind on or off ('votes' command / votekick, votemap, votemode config keys).
    /// Works in every gamemode: chat goes through here before the gamemode sees it.
    /// </summary>
    public static class Votes
    {
        public enum Kind { Kick, Map, Mode }

        public static bool KickEnabled = true, MapEnabled = true, ModeEnabled = true;
        public const int KickMinPlayers = 3;      // including the target
        public const int VoteSeconds = 30;
        public const int KickCooldownSeconds = 90;
        public const int SwitchCooldownSeconds = 45;
        public const int RejoinBlockMinutes = 5;
        public const int SwitchDelaySeconds = 3;

        class Vote
        {
            public Kind kind;
            public ushort target;                 // kick
            public string targetName = "", targetIp = "", reason = "";
            public string choice = "";            // map / gamemode name
            public ushort starter;
            public HashSet<ushort> voters = new HashSet<ushort>(); // who may vote
            public Dictionary<ushort, bool> votes = new Dictionary<ushort, bool>();
            public DateTime ends;
            public int Yes => votes.Count(v => v.Value);
            public int No => votes.Count(v => !v.Value);
            public int Needed => voters.Count / 2 + 1;
            public string Title => kind == Kind.Kick ? targetName : choice;
            public string What => kind == Kind.Kick ? $"kick <b>{targetName}</b>" : kind == Kind.Map ? $"switch the map to <b>{choice}</b>" : $"switch the gamemode to <b>{choice}</b>";
            public string WhatPlain => kind == Kind.Kick ? $"kick {targetName}" : kind == Kind.Map ? $"switch map to {choice}" : $"switch gamemode to {choice}";
        }

        static Vote? current;
        static (Kind kind, string choice, DateTime at)? pendingSwitch;
        static readonly Dictionary<ushort, DateTime> cooldown = new Dictionary<ushort, DateTime>();
        static readonly List<(string name, string ip, DateTime until)> blocked = new List<(string, string, DateTime)>();
        static readonly Dictionary<ushort, string> hudSent = new Dictionary<ushort, string>();

        static void Say(string msg) => new MessageServerToClient.MessageChatMessage($"<color=#ff7a1a><b>»</b></color> <color=#dddddd>{msg}</color>").SendToAll();
        static void Tell(ushort id, string msg) => new MessageServerToClient.MessageChatMessage($"<color=#aaaaaa>{msg}</color>").Send(id);

        public static bool IsEnabled(Kind k) => k == Kind.Kick ? KickEnabled : k == Kind.Map ? MapEnabled : ModeEnabled;

        // ---------------- what can be voted for ----------------

        /// <summary>Gamemodes the server has (Gamemodes/*.dll).</summary>
        public static List<string> AvailableModes()
        {
            var dir = Path.Combine(Directory.GetCurrentDirectory(), "Gamemodes");
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir, "*.dll").Select(Path.GetFileNameWithoutExtension).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).OrderBy(n => n).ToList();
        }

        static string? Match(IEnumerable<string> options, string wanted)
        {
            var list = options.ToList();
            var exact = list.FirstOrDefault(o => o.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            // "escape0" -> "4Escape0", "sky 2" -> "10Sky2"
            string w = wanted.Replace(" ", "").ToLowerInvariant();
            var loose = list.Where(o => o.ToLowerInvariant().TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') == w).ToList();
            if (loose.Count == 1) return loose[0];
            var starts = list.Where(o => o.ToLowerInvariant().Contains(w)).ToList();
            return starts.Count == 1 ? starts[0] : null;
        }

        /// <summary>
        /// For the modded client's vote menu: which votes are on, the maps and gamemodes and what's current.
        /// Sent on join and whenever any of it changes.
        /// </summary>
        public static MessageServerToClient.MessageGamerules InfoRules()
        {
            var on = new List<string>();
            if (KickEnabled) on.Add("kick");
            if (MapEnabled) on.Add("map");
            if (ModeEnabled) on.Add("mode");
            return new MessageServerToClient.MessageGamerules()
                .AddRule("VoteTypes", string.Join(",", on))
                .AddRule("MapList", string.Join("|", MapManager.AllMapNames()))
                .AddRule("ModeList", string.Join("|", AvailableModes()))
                .AddRule("CurMap", MapManager.currentMap?.name ?? "")
                .AddRule("CurMode", Config.GAMEMODE)
                .Compile();
        }

        public static void BroadcastInfo()
        {
            try { InfoRules().SendToAll(); } catch (Exception e) { Console.WriteLine("[VOTES] " + e.Message); }
        }

        // ---------------- chat ----------------

        /// <summary>Called for every chat message before the gamemode sees it. Returns true if it was a vote command.</summary>
        public static bool HandleChat(ushort from, string message)
        {
            if (!message.StartsWith("!")) return false;
            var args = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (args.Length == 0) return false;
            string cmd = args[0].ToLowerInvariant();
            switch (cmd)
            {
                case "!votekick":
                case "!vk":
                    StartKick(from, args);
                    return true;
                case "!votemap":
                case "!vm":
                    StartSwitch(from, Kind.Map, args);
                    return true;
                case "!votemode":
                case "!votegamemode":
                case "!vg":
                    StartSwitch(from, Kind.Mode, args);
                    return true;
                case "!yes":
                case "!y":
                case "!no":
                case "!n":
                    if (current == null) return false; // let the gamemode have it
                    Cast(from, cmd == "!yes" || cmd == "!y");
                    return true;
            }
            return false;
        }

        static bool CanStart(ushort from, Kind kind)
        {
            if (!IsEnabled(kind)) { Tell(from, $"{(kind == Kind.Kick ? "Vote kicking" : kind == Kind.Map ? "Map voting" : "Gamemode voting")} is turned off on this server."); return false; }
            if (current != null) { Tell(from, $"There's already a vote going on ({current.WhatPlain}). Vote with !yes or !no."); return false; }
            if (pendingSwitch != null) { Tell(from, "Hang on, the server is switching right now."); return false; }
            if (cooldown.TryGetValue(from, out var cd) && cd > DateTime.Now)
            { Tell(from, $"Wait {(int)Math.Ceiling((cd - DateTime.Now).TotalSeconds)}s before starting another vote."); return false; }
            return true;
        }

        static void StartKick(ushort from, string[] args)
        {
            if (args.Length < 2) { Tell(from, "Usage: !votekick <id|name> [reason]"); return; }
            if (!CanStart(from, Kind.Kick)) return;
            var online = NetworkManager.registeredOnGamemode.ToList();
            if (online.Count < KickMinPlayers) { Tell(from, $"Vote kicking needs at least {KickMinPlayers} players online."); return; }
            ushort target = Moderation.FindPlayer(args[1]);
            if (target == 0 || !online.Contains(target)) { Tell(from, $"Player '{args[1]}' not found."); return; }
            if (target == from) { Tell(from, "You can't vote kick yourself."); return; }
            if (Admins.IsAdmin(target)) { Tell(from, "You can't vote kick an admin."); return; }

            var v = new Vote
            {
                kind = Kind.Kick,
                target = target,
                targetName = Moderation.GetName(target),
                targetIp = Moderation.GetIp(target) ?? "",
                reason = args.Length > 2 ? string.Join(' ', args.Skip(2)) : "",
            };
            foreach (var id in online) if (id != target) v.voters.Add(id);
            Begin(from, v, KickCooldownSeconds);
        }

        static void StartSwitch(ushort from, Kind kind, string[] args)
        {
            bool map = kind == Kind.Map;
            var options = map ? MapManager.AllMapNames() : AvailableModes();
            if (args.Length < 2)
            {
                Tell(from, $"Usage: {(map ? "!votemap <map>" : "!votemode <gamemode>")}, or press M for the menu. Options: {string.Join(", ", options)}");
                return;
            }
            if (!CanStart(from, kind)) return;
            string wanted = string.Join(' ', args.Skip(1));
            string? choice = Match(options, wanted);
            if (choice == null) { Tell(from, $"No {(map ? "map" : "gamemode")} called '{wanted}'. Options: {string.Join(", ", options)}"); return; }
            string cur = map ? MapManager.currentMap?.name ?? "" : Config.GAMEMODE;
            if (choice.Equals(cur, StringComparison.OrdinalIgnoreCase)) { Tell(from, $"You're already playing {choice}."); return; }

            var v = new Vote { kind = kind, choice = choice };
            foreach (var id in NetworkManager.registeredOnGamemode) v.voters.Add(id);
            Begin(from, v, SwitchCooldownSeconds);
        }

        static void Begin(ushort from, Vote v, int cooldownSecs)
        {
            v.starter = from;
            v.ends = DateTime.Now.AddSeconds(VoteSeconds);
            v.voters.Add(from);
            v.votes[from] = true;
            current = v;
            cooldown[from] = DateTime.Now.AddSeconds(cooldownSecs);
            Console.WriteLine($"[VOTE] {Moderation.GetName(from)} started a vote to {v.WhatPlain}" + (v.reason.Length > 0 ? $" ({v.reason})" : ""));
            if (v.Yes < v.Needed) // a lone player doesn't need the speech
                Say($"<b>{Moderation.GetName(from)}</b> wants to {v.What}" + (v.reason.Length > 0 ? $" ({v.reason})" : "") +
                    $". Type <b>!yes</b> or <b>!no</b> (or press F1 / F2). {v.Needed} yes votes needed, {VoteSeconds}s.");
            Check();
        }

        static void Cast(ushort from, bool yes)
        {
            var v = current!;
            if (v.kind == Kind.Kick && from == v.target) { Tell(from, "You can't vote on your own kick."); return; }
            if (!v.voters.Contains(from)) { Tell(from, "You joined after the vote started, so you can't vote on this one."); return; }
            if (v.votes.TryGetValue(from, out bool old) && old == yes) return;
            v.votes[from] = yes;
            Tell(from, $"You voted {(yes ? "yes" : "no")}. ({v.Yes} yes / {v.No} no, {v.Needed} needed)");
            Check();
        }

        static void Check()
        {
            var v = current;
            if (v == null) return;
            if (v.Yes >= v.Needed) { Pass(); return; }
            int undecided = v.voters.Count - v.votes.Count;
            if (v.Yes + undecided < v.Needed) { Fail("not enough yes votes"); return; }
            if (DateTime.Now >= v.ends) Fail("time's up");
        }

        static void Pass()
        {
            var v = current!;
            current = null;
            SendHud();
            Console.WriteLine($"[VOTE] vote to {v.WhatPlain} passed ({v.Yes} yes / {v.No} no)");
            switch (v.kind)
            {
                case Kind.Kick:
                    blocked.Add((v.targetName.ToLowerInvariant(), v.targetIp, DateTime.Now.AddMinutes(RejoinBlockMinutes)));
                    if (NetworkManager.registeredOnGamemode.Contains(v.target))
                        Moderation.Kick(v.target, (v.reason.Length > 0 ? v.reason + ", " : "") + $"vote kicked ({v.Yes}-{v.No}), back in {RejoinBlockMinutes} min", "vote");
                    else
                        Say($"<b>{v.targetName}</b> left before the vote ended. They can't rejoin for {RejoinBlockMinutes} minutes.");
                    break;
                default:
                    Say($"Vote passed ({v.Yes}-{v.No}): switching {(v.kind == Kind.Map ? "map" : "gamemode")} to <b>{v.choice}</b> in {SwitchDelaySeconds}s.");
                    pendingSwitch = (v.kind, v.choice, DateTime.Now.AddSeconds(SwitchDelaySeconds));
                    break;
            }
        }

        static void Fail(string why)
        {
            var v = current!;
            current = null;
            SendHud();
            Console.WriteLine($"[VOTE] vote to {v.WhatPlain} failed: {why} ({v.Yes} yes / {v.No} no)");
            Say($"Vote to {v.What} failed: {why} ({v.Yes} yes / {v.No} no).");
        }

        /// <summary>Main loop, every tick: time out the vote, do a voted switch, keep the clients' vote panel up to date.</summary>
        public static void Tick()
        {
            if (current != null) Check();
            if (current != null) SendHud();
            if (blocked.Count > 0) blocked.RemoveAll(b => b.until < DateTime.Now);
            if (pendingSwitch != null && pendingSwitch.Value.at <= DateTime.Now)
            {
                var s = pendingSwitch.Value;
                pendingSwitch = null;
                if (s.kind == Kind.Map) MapManager.LoadMap(s.choice);
                else GamemodeManager.LoadGamemode(s.choice);
            }
        }

        /// <summary>A player left: they can't vote anymore (if it was the kick target, leaving doesn't dodge the block).</summary>
        public static void OnLeave(ushort id)
        {
            hudSent.Remove(id);
            cooldown.Remove(id);
            var v = current;
            if (v == null) return;
            if (v.kind == Kind.Kick && id == v.target)
            {
                if (v.Yes >= 2 && v.Yes > v.No) Pass();
                else Fail("they left");
                return;
            }
            v.voters.Remove(id);
            v.votes.Remove(id);
            if (v.voters.Count == 0) { Fail("everyone left"); return; }
            Check();
        }

        /// <summary>Recently vote kicked (by name or IP): the reason to show, or null if they can join.</summary>
        public static string? RejoinBlock(string username, string? ip)
        {
            string n = username.ToLowerInvariant();
            foreach (var b in blocked)
                if (b.until > DateTime.Now && (b.name == n || (ip != null && b.ip.Length > 0 && b.ip == ip)))
                    return $"You were vote kicked. Try again in {Math.Max(1, (int)Math.Ceiling((b.until - DateTime.Now).TotalMinutes))} min.";
            return null;
        }

        /// <summary>
        /// The vote panel for modded clients (gamerule "Vote"): title|yes|no|needed|secondsLeft|myVote|reason|kind, empty = no vote.
        /// myVote: Y / N / - (not voted yet) / X (can't vote). kind: kick / map / mode.
        /// </summary>
        static void SendHud()
        {
            var v = current;
            foreach (var id in NetworkManager.registeredOnGamemode.ToList())
            {
                string state = "";
                if (v != null)
                {
                    string mine = (v.kind == Kind.Kick && id == v.target) || !v.voters.Contains(id) ? "X" : v.votes.TryGetValue(id, out bool y) ? (y ? "Y" : "N") : "-";
                    int secs = Math.Max(0, (int)Math.Ceiling((v.ends - DateTime.Now).TotalSeconds));
                    string kind = v.kind == Kind.Kick ? "kick" : v.kind == Kind.Map ? "map" : "mode";
                    state = $"{v.Title.Replace('|', '/')}|{v.Yes}|{v.No}|{v.Needed}|{secs}|{mine}|{v.reason.Replace('|', '/')}|{kind}";
                }
                if (hudSent.TryGetValue(id, out var old) && old == state) continue;
                if (!hudSent.ContainsKey(id) && state == "") continue; // nothing to clear
                hudSent[id] = state;
                new MessageServerToClient.MessageGamerules().AddRule("Vote", state).Compile().Send(id);
            }
        }

        // ---------------- admin ----------------

        public static string Cancel()
        {
            if (current == null && pendingSwitch == null) return "No vote is running.";
            if (current == null) { pendingSwitch = null; Say("The switch was cancelled by an admin."); return "Cancelled the pending switch."; }
            var what = current.What;
            var plain = current.WhatPlain;
            current = null;
            SendHud();
            Say($"The vote to {what} was cancelled.");
            return $"Cancelled the vote to {plain}.";
        }

        public static string Status()
        {
            var v = current;
            string s = $"Votes: kick {(KickEnabled ? "on" : "off")}, map {(MapEnabled ? "on" : "off")}, gamemode {(ModeEnabled ? "on" : "off")}.";
            if (v != null) s += $" Vote to {v.WhatPlain}: {v.Yes} yes / {v.No} no, {v.Needed} needed, {(int)Math.Max(0, (v.ends - DateTime.Now).TotalSeconds)}s left.";
            if (blocked.Count > 0) s += " Blocked from rejoining: " + string.Join(", ", blocked.Select(b => $"{b.name} ({(int)Math.Ceiling((b.until - DateTime.Now).TotalMinutes)} min)"));
            return s;
        }

        public static string SetEnabled(Kind kind, bool on)
        {
            if (kind == Kind.Kick) KickEnabled = on;
            else if (kind == Kind.Map) MapEnabled = on;
            else ModeEnabled = on;
            if (!on && current != null && current.kind == kind) Cancel();
            BroadcastInfo();
            string name = kind == Kind.Kick ? "Vote kicking" : kind == Kind.Map ? "Map voting" : "Gamemode voting";
            return $"{name} {(on ? "enabled" : "disabled")}.";
        }

        /// <summary>votes [kick|map|mode|all] [on|off]</summary>
        public static string Command(string[] args)
        {
            const string usage = "votes <kick|map|mode|all> <on|off> - let players vote (!votekick, !votemap, !votemode)";
            if (args.Length != 3) return Status() + "\n" + usage;
            bool? on = Moderation.ParseOnOff(args[2]);
            if (on == null) return usage;
            switch (args[1].ToLowerInvariant())
            {
                case "kick": case "kicks": case "votekick": return SetEnabled(Kind.Kick, on.Value);
                case "map": case "maps": return SetEnabled(Kind.Map, on.Value);
                case "mode": case "modes": case "gamemode": case "gamemodes": return SetEnabled(Kind.Mode, on.Value);
                case "all":
                    SetEnabled(Kind.Kick, on.Value); SetEnabled(Kind.Map, on.Value); SetEnabled(Kind.Mode, on.Value);
                    return $"All votes {(on.Value ? "enabled" : "disabled")}.";
            }
            return usage;
        }

        /// <summary>Lets a kicked player back in early.</summary>
        public static string Unblock(string name)
        {
            int n = blocked.RemoveAll(b => b.name == name.ToLowerInvariant() || b.ip == name);
            return n > 0 ? $"{name} can rejoin now." : $"{name} isn't blocked.";
        }
    }
}
