using Riptide;
using Riptide.Transports.Udp;
using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ServerKMP
{
    /// <summary>
    /// Server-wide moderation (kick, ban, chat timeout) and movement rules (slide / jump).
    /// Lives in the core so it works the same in every gamemode.
    /// </summary>
    public static class Moderation
    {
        private const string BanFile = "bans.txt";

        public class BanEntry
        {
            public string type = "name"; // "name" or "ip"
            public string value = "";
            public string reason = "";
            public string linkedName = ""; // for ip bans made together with a name ban, so unbanning the name lifts both
        }

        private static readonly List<BanEntry> bans = new List<BanEntry>();
        // chat timeouts, keyed by lowercase username and by ip (so reconnecting doesn't clear it)
        private static readonly Dictionary<string, DateTime> mutedNames = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, DateTime> mutedIps = new Dictionary<string, DateTime>();

        public static void Init()
        {
            LoadBans();
        }

        // ---------------- helpers ----------------

        public static string? GetIp(ushort id)
        {
            if (NetworkManager.server == null) return null;
            if (NetworkManager.server.TryGetClient(id, out Connection connection) && connection is UdpConnection udp)
                return udp.RemoteEndPoint.Address.ToString();
            return null;
        }
        public static string? GetIp(Connection connection)
            => connection is UdpConnection udp ? udp.RemoteEndPoint.Address.ToString() : null;

        public static string GetName(ushort id)
            => NetworkManager.usernameDatabase.TryGetValue(id, out var name) ? name : "";

        /// <summary>Find an online player by id or (case-insensitive) username. Returns 0 if not found.</summary>
        public static ushort FindPlayer(string idOrName)
        {
            if (ushort.TryParse(idOrName, out ushort id) && NetworkManager.registeredOnGamemode.Contains(id))
                return id;
            foreach (var x in NetworkManager.registeredOnGamemode)
                if (GetName(x).Equals(idOrName, StringComparison.OrdinalIgnoreCase))
                    return x;
            return 0;
        }

        private static void Announce(string msg)
        {
            Console.WriteLine("[MOD] " + msg);
            new MessageServerToClient.MessageChatMessage($"<color=yellow>* {msg}</color>").SendToAll();
        }

        // ---------------- kick ----------------

        public static string Kick(ushort id, string reason, string by)
        {
            if (!NetworkManager.registeredOnGamemode.Contains(id) && !NetworkManager.clientsAwaitingHandshake.Contains(id))
                return $"No player with id {id}.";
            string name = GetName(id);
            if (reason.Length == 0) reason = "No reason given";
            Announce($"{name} was kicked by {by} ({reason})");
            NetManager.KickClient(id, $"Kicked by {by}: {reason}");
            return $"Kicked ({id}) {name}.";
        }

        // ---------------- bans ----------------

        private static void LoadBans()
        {
            bans.Clear();
            if (!File.Exists(BanFile)) return;
            foreach (var line in File.ReadAllLines(BanFile))
            {
                if (line.Trim().Length == 0 || line.StartsWith("#")) continue;
                var split = line.Split('\t');
                if (split.Length < 2) continue;
                bans.Add(new BanEntry { type = split[0], value = split[1], reason = split.Length > 2 ? split[2] : "", linkedName = split.Length > 3 ? split[3] : "" });
            }
            Console.WriteLine($"Loaded {bans.Count} ban entries.");
        }

        private static void SaveBans()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# type<TAB>value<TAB>reason<TAB>linked name   (type is 'name' or 'ip')");
            foreach (var b in bans)
                sb.AppendLine($"{b.type}\t{b.value}\t{b.reason.Replace('\t', ' ').Replace('\n', ' ')}\t{b.linkedName}");
            File.WriteAllText(BanFile, sb.ToString());
        }

        public static BanEntry? GetNameBan(string username)
            => bans.FirstOrDefault(x => x.type == "name" && x.value.Equals(username, StringComparison.OrdinalIgnoreCase));
        public static BanEntry? GetIpBan(string? ip)
            => ip == null ? null : bans.FirstOrDefault(x => x.type == "ip" && x.value == ip);

        /// <summary>Ban an online player (by name and ip) and kick them.</summary>
        public static string Ban(ushort id, string reason, string by)
        {
            if (!NetworkManager.registeredOnGamemode.Contains(id))
                return $"No player with id {id}.";
            string name = GetName(id);
            string? ip = GetIp(id);
            if (reason.Length == 0) reason = "No reason given";
            if (GetNameBan(name) == null)
                bans.Add(new BanEntry { type = "name", value = name, reason = reason });
            if (ip != null && GetIpBan(ip) == null)
                bans.Add(new BanEntry { type = "ip", value = ip, reason = reason, linkedName = name });
            SaveBans();
            Announce($"{name} was banned by {by} ({reason})");
            NetManager.KickClient(id, $"You are banned from this server: {reason}");
            return $"Banned ({id}) {name}" + (ip != null ? $" [{ip}]" : "") + ".";
        }

        /// <summary>Ban a username or ip that is not online.</summary>
        public static string BanOffline(string nameOrIp, string reason)
        {
            bool isIp = System.Net.IPAddress.TryParse(nameOrIp, out _);
            if (reason.Length == 0) reason = "No reason given";
            if ((isIp ? GetIpBan(nameOrIp) : GetNameBan(nameOrIp)) != null)
                return $"{nameOrIp} is already banned.";
            bans.Add(new BanEntry { type = isIp ? "ip" : "name", value = nameOrIp, reason = reason });
            SaveBans();
            return $"Banned {(isIp ? "ip" : "name")} {nameOrIp}.";
        }

        /// <summary>Remove all bans matching a username or ip.</summary>
        public static string Unban(string nameOrIp)
        {
            // unbanning a name also lifts the ip ban that was added together with it
            int removed = bans.RemoveAll(x => x.value.Equals(nameOrIp, StringComparison.OrdinalIgnoreCase)
                                           || (x.type == "ip" && x.linkedName.Equals(nameOrIp, StringComparison.OrdinalIgnoreCase)));
            if (removed == 0) return $"No ban found for {nameOrIp}.";
            SaveBans();
            return $"Unbanned {nameOrIp}.";
        }

        public static IEnumerable<BanEntry> ListBans() => bans;

        // ---------------- chat timeout ----------------

        public static string Timeout(ushort id, int seconds, string by)
        {
            if (!NetworkManager.registeredOnGamemode.Contains(id))
                return $"No player with id {id}.";
            if (seconds <= 0) return "Seconds must be > 0.";
            var until = DateTime.Now.AddSeconds(seconds);
            string name = GetName(id);
            mutedNames[name.ToLower()] = until;
            var ip = GetIp(id);
            if (ip != null) mutedIps[ip] = until;
            Announce($"{name} was timed out from chat for {FormatTime(seconds)} by {by}");
            return $"Timed out ({id}) {name} for {seconds}s.";
        }

        public static string Untimeout(ushort id)
        {
            string name = GetName(id);
            bool any = mutedNames.Remove(name.ToLower());
            var ip = GetIp(id);
            if (ip != null) any |= mutedIps.Remove(ip);
            if (!any) return $"{name} is not timed out.";
            new MessageServerToClient.MessageChatMessage("<color=yellow>* Your chat timeout was removed.</color>").Send(id);
            return $"Removed chat timeout for {name}.";
        }

        /// <summary>Seconds left on a player's chat timeout, 0 if they can talk.</summary>
        public static int TimeoutLeft(ushort id)
        {
            DateTime until = DateTime.MinValue;
            if (mutedNames.TryGetValue(GetName(id).ToLower(), out var a) && a > until) until = a;
            var ip = GetIp(id);
            if (ip != null && mutedIps.TryGetValue(ip, out var b) && b > until) until = b;
            var left = until - DateTime.Now;
            return left.TotalSeconds > 0 ? (int)Math.Ceiling(left.TotalSeconds) : 0;
        }

        public static string FormatTime(int seconds)
        {
            if (seconds < 60) return seconds + "s";
            if (seconds < 3600) return $"{seconds / 60}m {seconds % 60}s";
            return $"{seconds / 3600}h {seconds / 60 % 60}m";
        }

        /// <summary>Parse "30", "30s", "5m", "2h" into seconds. Returns -1 on failure.</summary>
        public static int ParseDuration(string s)
        {
            s = s.Trim().ToLower();
            int mul = 1;
            if (s.EndsWith("s")) { s = s[..^1]; }
            else if (s.EndsWith("m")) { mul = 60; s = s[..^1]; }
            else if (s.EndsWith("h")) { mul = 3600; s = s[..^1]; }
            return int.TryParse(s, out int v) && v > 0 ? v * mul : -1;
        }

        // ---------------- movement rules ----------------

        public static MessageServerToClient.MessageGamerules MovementRules()
            => new MessageServerToClient.MessageGamerules()
                .AddRule(MessageServerToClient.MessageGamerules.Rules.AllowSlide, Config.ALLOW_SLIDE ? "1" : "0")
                .AddRule(MessageServerToClient.MessageGamerules.Rules.AllowJump, Config.ALLOW_JUMP ? "1" : "0")
                .AddRule(MessageServerToClient.MessageGamerules.Rules.Inventory, Config.ALLOW_INVENTORY ? "1" : "0")
                .AddRule(MessageServerToClient.MessageGamerules.Rules.Lasers, Config.LASERS ? "1" : "0")
                .AddRule(MessageServerToClient.MessageGamerules.Rules.RemoteConsole, "1") // admin commands work from the ` console
                .Compile();

        /// <summary>Wipes the chat of every modded client.</summary>
        public static string ClearChat(string by)
        {
            new MessageServerToClient.MessageGamerules()
                .AddRule(MessageServerToClient.MessageGamerules.Rules.ClearChat, DateTime.Now.Ticks.ToString())
                .Compile().SendToAll();
            Console.WriteLine($"[MODERATION] {by} cleared the chat");
            return "Chat cleared for everyone.";
        }

        public static string SetInventory(bool allow)
        {
            Config.ALLOW_INVENTORY = allow;
            MovementRules().SendToAll();
            Announce("The inventory (U) is now " + (allow ? "enabled" : "disabled"));
            return "Inventory " + (allow ? "enabled" : "disabled") + ".";
        }

        public static string SetLasers(bool on)
        {
            Config.LASERS = on;
            MovementRules().SendToAll();
            Announce(on ? "Laser guns: no spread, no recoil (shotguns stay normal)" : "Laser guns off: normal spread and recoil");
            return "Lasers " + (on ? "on" : "off") + ".";
        }

        public static string SetSlide(bool allow)
        {
            Config.ALLOW_SLIDE = allow;
            MovementRules().SendToAll();
            Announce("Sliding is now " + (allow ? "enabled" : "disabled"));
            return "Sliding " + (allow ? "enabled" : "disabled") + ".";
        }

        public static string SetJump(bool allow)
        {
            Config.ALLOW_JUMP = allow;
            MovementRules().SendToAll();
            Announce("Jumping is now " + (allow ? "enabled" : "disabled"));
            return "Jumping " + (allow ? "enabled" : "disabled") + ".";
        }

        public static bool? ParseOnOff(string s)
        {
            switch (s.ToLower())
            {
                case "on": case "1": case "true": case "enable": case "yes": return true;
                case "off": case "0": case "false": case "disable": case "no": return false;
                default: return null;
            }
        }

        // ---------------- shared admin command handler ----------------

        /// <summary>
        /// Handles moderation commands. Used by the server console and by gamemodes for in-game admins.
        /// <paramref name="args"/>[0] is the command without prefix (e.g. "ban").
        /// Returns null if the command isn't a moderation command, otherwise the reply text.
        /// </summary>
        public static string? HandleCommand(string[] args, string by)
        {
            if (args.Length == 0) return null;
            string rest(int from) => args.Length > from ? string.Join(' ', args.Skip(from)) : "";
            switch (args[0].ToLower())
            {
                case "kick":
                {
                    if (args.Length < 2) return "Usage: kick <id|name> [reason]";
                    ushort id = FindPlayer(args[1]);
                    if (id == 0) return $"Player '{args[1]}' not found.";
                    return Kick(id, rest(2), by);
                }
                case "ban":
                {
                    if (args.Length < 2) return "Usage: ban <id|name|ip> [reason]";
                    ushort id = FindPlayer(args[1]);
                    if (id != 0) return Ban(id, rest(2), by);
                    if (ushort.TryParse(args[1], out _)) return $"No player with id {args[1]}.";
                    return BanOffline(args[1], rest(2)) + " (player is offline)";
                }
                case "unban":
                    if (args.Length != 2) return "Usage: unban <name|ip>";
                    return Unban(args[1]);
                case "bans":
                {
                    if (bans.Count == 0) return "No bans.";
                    return "Bans:\n" + string.Join("\n", bans.Select(b => $"[{b.type}] {b.value} - {b.reason}" + (b.linkedName.Length > 0 ? $" (linked to {b.linkedName})" : "")));
                }
                case "timeout":
                case "mute":
                {
                    if (args.Length < 3) return "Usage: timeout <id|name> <duration, e.g. 30s / 5m / 1h>";
                    ushort id = FindPlayer(args[1]);
                    if (id == 0) return $"Player '{args[1]}' not found.";
                    int secs = ParseDuration(args[2]);
                    if (secs < 0) return "Invalid duration. Examples: 30, 30s, 5m, 1h";
                    return Timeout(id, secs, by);
                }
                case "untimeout":
                case "unmute":
                {
                    if (args.Length != 2) return "Usage: untimeout <id|name>";
                    ushort id = FindPlayer(args[1]);
                    if (id == 0) return $"Player '{args[1]}' not found.";
                    return Untimeout(id);
                }
                case "slide":
                {
                    if (args.Length != 2 || ParseOnOff(args[1]) == null) return $"Usage: slide <on|off> (currently {(Config.ALLOW_SLIDE ? "on" : "off")})";
                    return SetSlide(ParseOnOff(args[1])!.Value);
                }
                case "jump":
                {
                    if (args.Length != 2 || ParseOnOff(args[1]) == null) return $"Usage: jump <on|off> (currently {(Config.ALLOW_JUMP ? "on" : "off")})";
                    return SetJump(ParseOnOff(args[1])!.Value);
                }
                case "clearchat":
                    return ClearChat(by);
                case "announce":
                {
                    if (args.Length < 2) return "Usage: announce <message> - a big message in everyone's chat";
                    string msg = rest(1).Replace("<", "<<i></i>");
                    new MessageServerToClient.MessageChatMessage($"<size=22><color=#ff7a1a><b>(!)</b></color> <b>{msg}</b></size>").SendToAll();
                    Console.WriteLine($"[ANNOUNCE] {by}: {msg}");
                    return "Announced.";
                }
                case "inventory":
                {
                    if (args.Length != 2 || ParseOnOff(args[1]) == null) return $"Usage: inventory <on|off> (currently {(Config.ALLOW_INVENTORY ? "on" : "off")}) - lets players open the U menu to change their hotbar";
                    return SetInventory(ParseOnOff(args[1])!.Value);
                }
                case "lasers":
                {
                    if (args.Length != 2 || ParseOnOff(args[1]) == null) return $"Usage: lasers <on|off> (currently {(Config.LASERS ? "on" : "off")}) - guns shoot perfectly straight, no spread or recoil (shotguns stay normal)";
                    return SetLasers(ParseOnOff(args[1])!.Value);
                }
                case "players":
                {
                    if (NetworkManager.registeredOnGamemode.Count == 0) return "No players online.";
                    return "Players:\n" + string.Join("\n", NetworkManager.registeredOnGamemode.Select(x =>
                    {
                        int t = TimeoutLeft(x);
                        return $"({x}) {GetName(x)} [{GetIp(x) ?? "?"}]" + (t > 0 ? $" (timed out {FormatTime(t)})" : "");
                    }));
                }
            }
            return null;
        }

        public static readonly string[] CommandNames = { "kick", "ban", "unban", "bans", "timeout", "mute", "untimeout", "unmute", "slide", "jump", "inventory", "lasers", "clearchat", "announce", "players" };
    }
}
