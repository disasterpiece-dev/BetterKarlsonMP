using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ServerKMP
{
    /// <summary>
    /// Players vote someone off the server: !votekick &lt;id|name&gt; [reason], then !yes / !no (F1 / F2 on the modded client).
    /// More than half of the players who were online when the vote started (minus the target) have to say yes.
    /// Kicked players can't come back for a few minutes (name and IP). Works in every gamemode: chat goes through here first.
    /// </summary>
    public static class VoteKick
    {
        public static bool Enabled = true;
        public const int MinPlayers = 3;          // including the target
        public const int VoteSeconds = 30;
        public const int StarterCooldownSeconds = 90;
        public const int RejoinBlockMinutes = 5;

        class Vote
        {
            public ushort target;
            public string targetName = "", targetIp = "", reason = "";
            public ushort starter;
            public HashSet<ushort> voters = new HashSet<ushort>(); // who may vote
            public Dictionary<ushort, bool> votes = new Dictionary<ushort, bool>();
            public DateTime ends;
            public int Yes => votes.Count(v => v.Value);
            public int No => votes.Count(v => !v.Value);
            public int Needed => voters.Count / 2 + 1;
        }

        static Vote? current;
        static readonly Dictionary<ushort, DateTime> cooldown = new Dictionary<ushort, DateTime>();
        static readonly List<(string name, string ip, DateTime until)> blocked = new List<(string, string, DateTime)>();
        static readonly Dictionary<ushort, string> hudSent = new Dictionary<ushort, string>();

        static void Say(string msg) => new MessageServerToClient.MessageChatMessage($"<color=#ff7a1a><b>»</b></color> <color=#dddddd>{msg}</color>").SendToAll();
        static void Tell(ushort id, string msg) => new MessageServerToClient.MessageChatMessage($"<color=#aaaaaa>{msg}</color>").Send(id);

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
                    Start(from, args);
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

        static void Start(ushort from, string[] args)
        {
            if (!Enabled) { Tell(from, "Vote kicking is turned off on this server."); return; }
            if (args.Length < 2) { Tell(from, "Usage: !votekick <id|name> [reason]"); return; }
            if (current != null) { Tell(from, $"There's already a vote going on ({current.targetName}). Vote with !yes or !no."); return; }
            if (cooldown.TryGetValue(from, out var cd) && cd > DateTime.Now)
            { Tell(from, $"Wait {(int)Math.Ceiling((cd - DateTime.Now).TotalSeconds)}s before starting another vote."); return; }
            var online = NetworkManager.registeredOnGamemode.ToList();
            if (online.Count < MinPlayers) { Tell(from, $"Vote kicking needs at least {MinPlayers} players online."); return; }
            ushort target = Moderation.FindPlayer(args[1]);
            if (target == 0 || !online.Contains(target)) { Tell(from, $"Player '{args[1]}' not found."); return; }
            if (target == from) { Tell(from, "You can't vote kick yourself."); return; }
            if (Admins.IsAdmin(target)) { Tell(from, "You can't vote kick an admin."); return; }

            current = new Vote
            {
                target = target,
                targetName = Moderation.GetName(target),
                targetIp = Moderation.GetIp(target) ?? "",
                reason = args.Length > 2 ? string.Join(' ', args.Skip(2)) : "",
                starter = from,
                ends = DateTime.Now.AddSeconds(VoteSeconds),
            };
            foreach (var id in online) if (id != target) current.voters.Add(id);
            current.votes[from] = true;
            cooldown[from] = DateTime.Now.AddSeconds(StarterCooldownSeconds);
            Console.WriteLine($"[VOTEKICK] {Moderation.GetName(from)} started a vote to kick {current.targetName}" + (current.reason.Length > 0 ? $" ({current.reason})" : ""));
            Say($"<b>{Moderation.GetName(from)}</b> wants to kick <b>{current.targetName}</b>" + (current.reason.Length > 0 ? $" ({current.reason})" : "") +
                $". Type <b>!yes</b> or <b>!no</b> (or press F1 / F2). {current.Needed} yes votes needed, {VoteSeconds}s.");
            Check();
        }

        static void Cast(ushort from, bool yes)
        {
            var v = current!;
            if (from == v.target) { Tell(from, "You can't vote on your own kick."); return; }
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
            blocked.Add((v.targetName.ToLowerInvariant(), v.targetIp, DateTime.Now.AddMinutes(RejoinBlockMinutes)));
            Console.WriteLine($"[VOTEKICK] vote passed, kicking {v.targetName} ({v.Yes} yes / {v.No} no)");
            if (NetworkManager.registeredOnGamemode.Contains(v.target))
                Moderation.Kick(v.target, (v.reason.Length > 0 ? v.reason + ", " : "") + $"vote kicked ({v.Yes}-{v.No}), back in {RejoinBlockMinutes} min", "vote");
            else
                Say($"<b>{v.targetName}</b> left before the vote ended. They can't rejoin for {RejoinBlockMinutes} minutes.");
        }

        static void Fail(string why)
        {
            var v = current!;
            current = null;
            SendHud();
            Console.WriteLine($"[VOTEKICK] vote to kick {v.targetName} failed: {why} ({v.Yes} yes / {v.No} no)");
            Say($"Vote to kick <b>{v.targetName}</b> failed: {why} ({v.Yes} yes / {v.No} no).");
        }

        /// <summary>Main loop, every tick: time out the vote, keep the clients' vote panel up to date.</summary>
        public static void Tick()
        {
            if (current != null) Check();
            if (current != null) SendHud();
            if (blocked.Count > 0) blocked.RemoveAll(b => b.until < DateTime.Now);
        }

        /// <summary>A player left: they can't vote anymore (if it was the target, the vote goes on so leaving doesn't dodge the block).</summary>
        public static void OnLeave(ushort id)
        {
            hudSent.Remove(id);
            cooldown.Remove(id);
            var v = current;
            if (v == null) return;
            if (id == v.target)
            {
                // leaving to dodge a vote that was going against them still gets them blocked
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
        /// The vote panel for modded clients (gamerule "Vote"): name|yes|no|needed|secondsLeft|myVote|reason, empty = no vote.
        /// myVote: Y / N / - (not voted yet) / X (can't vote).
        /// </summary>
        static void SendHud()
        {
            var v = current;
            foreach (var id in NetworkManager.registeredOnGamemode.ToList())
            {
                string state = "";
                if (v != null)
                {
                    string mine = id == v.target || !v.voters.Contains(id) ? "X" : v.votes.TryGetValue(id, out bool y) ? (y ? "Y" : "N") : "-";
                    int secs = Math.Max(0, (int)Math.Ceiling((v.ends - DateTime.Now).TotalSeconds));
                    state = $"{v.targetName}|{v.Yes}|{v.No}|{v.Needed}|{secs}|{mine}|{v.reason.Replace('|', '/')}";
                }
                if (hudSent.TryGetValue(id, out var old) && old == state) continue;
                if (!hudSent.ContainsKey(id) && state == "") continue; // nothing to clear
                hudSent[id] = state;
                new MessageServerToClient.MessageGamerules().AddRule("Vote", state).Compile().Send(id);
            }
        }

        public static string Cancel()
        {
            if (current == null) return "No vote is running.";
            var name = current.targetName;
            current = null;
            SendHud();
            Say($"The vote to kick <b>{name}</b> was cancelled.");
            return $"Cancelled the vote to kick {name}.";
        }

        public static string Status()
        {
            var v = current;
            string s = $"Vote kicking is {(Enabled ? "on" : "off")}.";
            if (v != null) s += $" Vote to kick {v.targetName}: {v.Yes} yes / {v.No} no, {v.Needed} needed, {(int)Math.Max(0, (v.ends - DateTime.Now).TotalSeconds)}s left.";
            if (blocked.Count > 0) s += " Blocked from rejoining: " + string.Join(", ", blocked.Select(b => $"{b.name} ({(int)Math.Ceiling((b.until - DateTime.Now).TotalMinutes)} min)"));
            return s;
        }

        public static string SetEnabled(bool on)
        {
            Enabled = on;
            if (!on && current != null) Cancel();
            return $"Vote kicking {(on ? "enabled" : "disabled")}.";
        }

        /// <summary>Lets a kicked player back in early.</summary>
        public static string Unblock(string name)
        {
            int n = blocked.RemoveAll(b => b.name == name.ToLowerInvariant() || b.ip == name);
            return n > 0 ? $"{name} can rejoin now." : $"{name} isn't blocked.";
        }
    }
}
