using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ServerKMP
{
    /// <summary>
    /// Players pick their own color (!color #rrggbb / default) in gamemodes that allow it (FFA, Race).
    /// The modded client sends the color picked in Settings by itself when it joins (gamerule PlayerColors=1 tells it to).
    /// Everyone gets everyone's color through colorPlayer, late joiners too.
    /// </summary>
    public static class PlayerColors
    {
        static readonly Dictionary<ushort, string> chosen = new Dictionary<ushort, string>();
        static readonly Regex HexColor = new Regex("^#[0-9a-f]{6}$");

        static bool Allowed => GamemodeManager.currentGamemode?.AllowsPlayerColors ?? false;
        static string ColorOf(ushort id) => chosen.TryGetValue(id, out var c) ? c : "yellow";

        static void Tell(ushort id, string msg) => new MessageServerToClient.MessageChatMessage($"<color=#aaaaaa>{msg}</color>").Send(id);

        public static bool HandleChat(ushort from, string message)
        {
            var args = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (args.Length == 0) return false;
            string cmd = args[0].ToLowerInvariant();
            if (cmd != "!color" && cmd != "!colour") return false;
            if (!Allowed) { Tell(from, "Player colors aren't used in this gamemode."); return true; }
            if (args.Length != 2) { Tell(from, "Usage: !color <#rrggbb|default> (or pick one in Settings > Player)"); return true; }
            string want = args[1].ToLowerInvariant();
            if (want == "default" || want == "yellow")
                chosen.Remove(from);
            else
            {
                if (!want.StartsWith("#")) want = "#" + want;
                if (want.Length == 4) want = "#" + want[1] + want[1] + want[2] + want[2] + want[3] + want[3];
                if (!HexColor.IsMatch(want)) { Tell(from, "That's not a color. Use something like #ff00aa."); return true; }
                chosen[from] = want;
            }
            new MessageServerToClient.MessageColorPlayer(from, ColorOf(from)).SendToAll();
            Tell(from, "Your color is now " + (chosen.ContainsKey(from) ? chosen[from] : "the default") + ".");
            return true;
        }

        static MessageServerToClient.MessageGamerules Rule() =>
            new MessageServerToClient.MessageGamerules().AddRule("PlayerColors", Allowed ? "1" : "0").Compile();

        /// <summary>After a player's gamemode handshake: tell them whether colors are on, and what everyone looks like.</summary>
        public static void OnJoin(ushort id)
        {
            Rule().Send(id);
            if (!Allowed) return;
            foreach (var kv in chosen.ToList())
                if (kv.Key != id) new MessageServerToClient.MessageColorPlayer(kv.Key, kv.Value).Send(id);
        }

        /// <summary>The gamemode changed: everyone's color again (the last gamemode may have painted people, like Tag does).</summary>
        public static void OnGamemodeChanged()
        {
            Rule().SendToAll();
            if (!Allowed) return;
            foreach (var id in NetworkManager.registeredOnGamemode.ToList())
                new MessageServerToClient.MessageColorPlayer(id, ColorOf(id)).SendToAll();
        }

        public static void Forget(ushort id) => chosen.Remove(id);
    }
}
