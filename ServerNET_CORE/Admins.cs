using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ServerKMP
{
    /// <summary>
    /// Who is an admin right now (by player id, so it ends when they disconnect).
    /// Admins come from the admin password (!admin) or from the console ('op').
    /// Admins can run every server console command from chat by putting ! in front (!maps, !cmds, !taggers 2, ...).
    /// </summary>
    public static class Admins
    {
        private static readonly HashSet<ushort> ids = new HashSet<ushort>();

        public static bool IsAdmin(ushort id) => ids.Contains(id);
        /// <summary>Gamemodes call this when someone becomes admin with the password.</summary>
        public static void Add(ushort id) => ids.Add(id);
        public static void Forget(ushort id) => ids.Remove(id);

        public static string Op(string who)
        {
            ushort id = Moderation.FindPlayer(who);
            if (id == 0) return $"Player '{who}' not found.";
            string name = Moderation.GetName(id);
            if (ids.Contains(id)) return $"{name} is already an admin.";
            ids.Add(id);
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.OnAdminChanged(id, true));
            new MessageServerToClient.MessageChatMessage("<color=#aaaaaa>You're an admin now: you can use every server console command in chat with ! in front (!cmds lists them, !help for the gamemode's).</color>").Send(id);
            return $"{name} is now an admin.";
        }

        public static string Deop(string who)
        {
            ushort id = Moderation.FindPlayer(who);
            if (id == 0) return $"Player '{who}' not found.";
            string name = Moderation.GetName(id);
            if (!ids.Remove(id)) return $"{name} isn't an admin.";
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.OnAdminChanged(id, false));
            new MessageServerToClient.MessageChatMessage("<color=yellow>You're not an admin anymore.</color>").Send(id);
            return $"{name} is no longer an admin.";
        }

        public static string List()
        {
            var online = ids.Where(NetworkManager.registeredOnGamemode.Contains).ToList();
            if (online.Count == 0) return "No admins online.";
            return "Admins:\n" + string.Join("\n", online.Select(x => $"({x}) {Moderation.GetName(x)}"));
        }

        /// <summary>
        /// An admin typed !something the gamemode didn't handle: if it's a server console command, run it and send them its output.
        /// Returns false if it isn't a console command (or it's in <paramref name="skip"/>, commands the gamemode handles itself).
        /// The gamemode must only call this for admins.
        /// </summary>
        public static bool RunFromChat(ushort from, string[] chatArgs, params string[] skip)
        {
            if (chatArgs.Length == 0 || !chatArgs[0].StartsWith("!")) return false;
            string label = chatArgs[0].Substring(1).ToLower();
            if (label.Length == 0 || skip.Contains(label) || !CommandManager.IsCommand(label)) return false;
            var args = (string[])chatArgs.Clone();
            args[0] = label;
            string by = Moderation.GetName(from);
            string output;
            if (Moderation.CommandNames.Contains(label))
                output = Moderation.HandleCommand(args, by) ?? ""; // so kicks/bans say who did it
            else
                output = CommandManager.ExecuteCaptured(label, args);
            Console.WriteLine($"[ADMIN] {by} ran: {string.Join(' ', args)}");
            output = output.Trim();
            if (output.Length == 0) output = "Done.";
            if (output.Length > 1500) output = output.Substring(0, 1500) + "\n...";
            new MessageServerToClient.MessageChatMessage("<color=#aaaaaa>" + output.Replace("<", "<<i></i>") + "</color>").Send(from);
            return true;
        }
    }
}
