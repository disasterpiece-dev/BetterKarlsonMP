using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ServerKMP
{
    /// <summary>
    /// Feeds the modded client's admin panel (F3). Every few ticks, each online admin gets the whole server state in the
    /// "Admin" gamerule (only when it changed); non-admins get "" so the panel closes when someone is deopped.
    /// The panel changes things by sending ordinary commands through the console channel (RemoteConsole), so it can't do
    /// anything an admin couldn't already type.
    ///
    /// Format: lines split by \n, fields by \t. First field says what the line is:
    ///   R key on|off          core rules (slide, jump, inventory, lasers, votekick, votemap, votemode)
    ///   G gamemode | M map | U 1/0 (gamemode uses weapons) | W weapon,keys
    ///   P id name ip admin(1/0) timeoutSeconds weapon,keys
    ///   L name weapon,keys default(1/0)
    ///   B type value reason
    ///   S label kind(toggle/number/button) command value min max step hint   (the gamemode's own settings)
    /// </summary>
    public static class AdminPanel
    {
        const int EveryTicks = 15;
        static int tick;
        static readonly Dictionary<ushort, string> sent = new Dictionary<ushort, string>();

        static string Clean(string? s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        static string Num(float f) => f.ToString(CultureInfo.InvariantCulture);
        static string OnOff(bool b) => b ? "on" : "off";

        public static string BuildState()
        {
            var sb = new StringBuilder();
            void Line(params string[] f) => sb.Append(string.Join("\t", f.Select(Clean))).Append('\n');
            Line("R", "slide", OnOff(Config.ALLOW_SLIDE));
            Line("R", "jump", OnOff(Config.ALLOW_JUMP));
            Line("R", "inventory", OnOff(Config.ALLOW_INVENTORY));
            Line("R", "lasers", OnOff(Config.LASERS));
            Line("R", "votekick", OnOff(Votes.KickEnabled));
            Line("R", "votemap", OnOff(Votes.MapEnabled));
            Line("R", "votemode", OnOff(Votes.ModeEnabled));
            var gm = GamemodeManager.currentGamemode;
            Line("G", Config.GAMEMODE);
            Line("M", MapManager.currentMap?.name ?? "");
            Line("U", gm != null && gm.UsesLoadouts ? "1" : "0");
            Line("W", string.Join(",", Loadouts.WeaponKeys));
            foreach (var id in NetworkManager.registeredOnGamemode.ToList())
                Line("P", id.ToString(), Moderation.GetName(id), Moderation.GetIp(id) ?? "?", Admins.IsAdmin(id) ? "1" : "0",
                    Moderation.TimeoutLeft(id).ToString(), string.Join(",", Loadouts.HeldOf(id)));
            foreach (var l in Loadouts.SavedLoadouts)
                Line("L", l.Key, string.Join(",", l.Value), l.Key.Equals(Loadouts.DefaultName, StringComparison.OrdinalIgnoreCase) ? "1" : "0");
            foreach (var b in Moderation.ListBans())
                Line("B", b.type, b.value, b.reason);
            if (gm != null)
            {
                IEnumerable<AdminSetting> settings;
                try { settings = gm.AdminSettings.ToList(); } catch { settings = Array.Empty<AdminSetting>(); }
                foreach (var s in settings)
                    Line("S", s.Label, s.Kind, s.Command, s.Value, Num(s.Min), Num(s.Max), Num(s.Step), s.Hint);
            }
            return sb.ToString();
        }

        public static void Tick()
        {
            if (++tick < EveryTicks) return;
            tick = 0;
            string? state = null;
            foreach (var id in NetworkManager.registeredOnGamemode.ToList())
            {
                string mine = Admins.IsAdmin(id) ? (state ??= BuildState()) : "";
                if (sent.TryGetValue(id, out var old) ? old == mine : mine == "") continue;
                sent[id] = mine;
                new MessageServerToClient.MessageGamerules().AddRule("Admin", mine).Compile().Send(id);
            }
        }

        public static void Forget(ushort id) => sent.Remove(id);
    }
}
