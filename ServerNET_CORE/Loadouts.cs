using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ServerKMP
{
    /// <summary>
    /// Every weapon the server can hand out, who has what right now, and loadouts (named weapon lists) admins can save and make the default.
    /// Gamemodes with guns (FFA, Race) give spawn weapons through here, so 'give' / 'take' / 'loadout' work the same everywhere.
    /// Saved in the 'loadouts' file: one line per loadout, "name=weapon,weapon,...", and "default=name" for the default.
    /// </summary>
    public static class Loadouts
    {
        const string File_ = "loadouts";

        // ---------------- the weapons ----------------
        // order matters: the first 5 a player gets go in their hotbar (unless they saved their own layout with the U menu)
        // extra values after the 16 base stats: aim FOV, spread multiplier while aiming, display name, kind (gun / explosive / grapple),
        // view kick while moving, blast radius, and an optional nudge + size multiplier for how the gun sits in OTHER players' hands
        static readonly (string key, Func<MessageServerToClient.MessageGiveTakeWeapon> make)[] catalog =
        {
            ("ak47", () => new MessageServerToClient.MessageGiveTakeWeapon("ak47", new Vector3(50f, 50f, 2.5f), new Vector3(0f, 180f, 0f), new Vector3(-0.015f, -0f, 0f), Vector3.zero, "smg", 0.2f, 0.15f, 20, 1, 0.01f, 0.2f, 0, 40f, 0, 0.1f,
                55f, 0.4f, "AK-47", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 1.5f)),
            ("shotgun", () => new MessageServerToClient.MessageGiveTakeWeapon("shotty", new Vector3(40f, 50f, 2.5f), new Vector3(0f, 180f, 0f), Vector3.zero, new Vector3(0f, 0.2f, 0.2f), "shotgun", 0.5f, 1, 8, 6, 0.075f, 0.5f, 7f, 40f, 50f, 1f,
                70f, 0.6f, "Shotgun")),
            // always 100 damage, knocks you back harder than the shotgun (boostRecoil is per bullet: shotgun 6 x 7, sniper 1 x 60). A scaled up AK.
            ("sniper", () => new MessageServerToClient.MessageGiveTakeWeapon("ak47", new Vector3(65f, 65f, 3.25f), new Vector3(0f, 180f, 0f), new Vector3(-0.015f, -0f, 0f), Vector3.zero, "pistol", 0.6f, 1.2f, 5, 1, 0.08f, 0.6f, 60f, 100f, 0, 0,
                20f, 0f, "Sniper", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 3f)),
            ("deagle", () => new MessageServerToClient.MessageGiveTakeWeapon("deagle", new Vector3(1.44f, 1.44f, 0.527f), new Vector3(-90f, 0f, 0f), new Vector3(-0.3f, -0.3f, 0f), new Vector3(0f, 0.2f, 0.2f), "pistol", 0.3f, 0.4f, 1, 1, 0, 0.7f, 0, 100f, 0, 0,
                50f, 0.3f, "Deagle")),
            // the real Karlson grappler (stats are ignored)
            ("grappler", () => new MessageServerToClient.MessageGiveTakeWeapon("grappler", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "", 0f, 0f, 0, 0, 0f, 0.2f, 0f, 0f, 0f, 0f,
                0f, 1f, "Grappler", "grapple", 0f, 0f)),
            ("uzi", () => new MessageServerToClient.MessageGiveTakeWeapon("uzi", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "smg", 0.1f, 0.07f, 30, 1, 0.03f, 0.15f, 0, 22f, 60f, 0.25f,
                60f, 0.5f, "Uzi", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 1f)),
            ("pistol", () => new MessageServerToClient.MessageGiveTakeWeapon("pistol", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "pistol", 0.25f, 0.18f, 12, 1, 0.008f, 0.2f, 0, 34f, 0, 0.1f,
                55f, 0.4f, "Pistol")),
            ("pump", () => new MessageServerToClient.MessageGiveTakeWeapon("shotgun", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "shotgun", 0.5f, 0.8f, 5, 8, 0.05f, 0.5f, 4f, 22f, 70f, 0.3f,
                65f, 0.6f, "Pump Shotgun", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 2f)),
            // the real Karlson boomer: the game fires its own rocket; 90 on a direct hit, splash falling off over 6m
            ("boomer", () => new MessageServerToClient.MessageGiveTakeWeapon("boomer", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "shotgun", 0.6f, 1.0f, 3, 1, 0.005f, 0.6f, 0f, 90f, 0f, 0f,
                55f, 0.5f, "Boomer", "explosive", 0f, 6f)),
        };

        public static IEnumerable<string> WeaponKeys => catalog.Select(c => c.key);
        public static readonly string[] FfaDefault = { "ak47", "shotgun", "sniper", "deagle", "grappler", "uzi", "pistol", "pump", "boomer" };
        public static readonly string[] RaceDefault = { "ak47", "deagle" };

        static string? Resolve(string name)
        {
            string n = name.ToLowerInvariant().Replace("-", "").Replace("_", "");
            switch (n)
            {
                case "ak": return "ak47";
                case "pumpshotgun": return "pump";
                case "shotty": return "shotgun";
                case "grapple": return "grappler";
                case "rocket": case "rpg": return "boomer";
            }
            return catalog.Any(c => c.key == n) ? n : null;
        }

        // ---------------- state ----------------
        static readonly Dictionary<ushort, List<string>> held = new Dictionary<ushort, List<string>>();
        static readonly Dictionary<string, List<string>> saved = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        static string? defaultName;

        /// <summary>The weapons everyone spawns with right now: the default loadout, or the gamemode's own list.</summary>
        public static List<string> SpawnList(IEnumerable<string> gamemodeDefault)
            => defaultName != null && saved.TryGetValue(defaultName, out var l) ? l.ToList() : gamemodeDefault.ToList();

        public static void Load()
        {
            saved.Clear();
            defaultName = null;
            if (!File.Exists(File_)) return;
            foreach (var raw in File.ReadAllLines(File_))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k == "default") { defaultName = v.Length > 0 ? v : null; continue; }
                saved[k] = v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Resolve(x.Trim())).Where(x => x != null).Select(x => x!).ToList();
            }
            if (defaultName != null && !saved.ContainsKey(defaultName)) defaultName = null;
            Console.WriteLine($"Loaded {saved.Count} loadouts" + (defaultName != null ? $", default: {defaultName}" : "") + ".");
        }

        static void Save()
        {
            var lines = new List<string> { "# name=weapon,weapon,...  (weapons: " + string.Join(", ", WeaponKeys) + ")", "default=" + (defaultName ?? "") };
            lines.AddRange(saved.Select(s => $"{s.Key}={string.Join(",", s.Value)}"));
            File.WriteAllLines(File_, lines);
        }

        // ---------------- giving ----------------
        static void Send(ushort id, string key)
        {
            var c = catalog.FirstOrDefault(x => x.key == key);
            if (c.make != null) c.make().Send(id);
        }

        /// <summary>Respawn: the client drops its weapons by itself when it respawns, so just send the list.</summary>
        public static void GiveSpawnWeapons(ushort id, IEnumerable<string> gamemodeDefault)
        {
            var list = SpawnList(gamemodeDefault);
            held[id] = list;
            foreach (var k in list) Send(id, k);
        }

        /// <summary>Takes everything away from the client (it ignores takes past the end of its list).</summary>
        public static void Clear(ushort id)
        {
            int n = held.TryGetValue(id, out var l) ? l.Count : 0;
            for (int i = 0; i < Math.Max(n, 16); i++)
                new MessageServerToClient.MessageGiveTakeWeapon(0).Send(id);
            held[id] = new List<string>();
        }

        /// <summary>Replace what a player has right now with this list (without respawning them).</summary>
        public static void Set(ushort id, List<string> list)
        {
            Clear(id);
            held[id] = list.ToList();
            foreach (var k in list) Send(id, k);
        }

        public static void Forget(ushort id) => held.Remove(id);

        // for the admin panel
        public static IReadOnlyList<string> HeldOf(ushort id) => held.TryGetValue(id, out var l) ? l : (IReadOnlyList<string>)Array.Empty<string>();
        public static IEnumerable<KeyValuePair<string, List<string>>> SavedLoadouts => saved;
        public static string? DefaultName => defaultName;

        // ---------------- commands ----------------
        public static readonly string[] CommandNames = { "give", "take", "loadout", "weapons" };

        static List<ushort> Targets(string who)
        {
            if (who == "all" || who == "*") return NetworkManager.registeredOnGamemode.ToList();
            ushort id = Moderation.FindPlayer(who);
            return id == 0 ? new List<ushort>() : new List<ushort> { id };
        }

        static string Names(IEnumerable<string> keys) => keys.Any() ? string.Join(", ", keys) : "(nothing)";

        public static string? HandleCommand(string[] args)
        {
            if (args.Length == 0) return null;
            if (!(GamemodeManager.currentGamemode?.UsesLoadouts ?? false))
                return "This gamemode doesn't use weapons.";
            switch (args[0].ToLower())
            {
                case "weapons":
                    if (args.Length == 1) return "Weapons: " + string.Join(", ", WeaponKeys);
                    {
                        var t = Targets(args[1]);
                        if (t.Count == 0) return $"Player '{args[1]}' not found.";
                        return string.Join("\n", t.Select(id => $"{Moderation.GetName(id)}: {Names(held.TryGetValue(id, out var l) ? l : new List<string>())}"));
                    }
                case "give":
                {
                    if (args.Length < 3) return "Usage: give <id|name|all> <weapon> [weapon...]   (weapons: " + string.Join(", ", WeaponKeys) + ")";
                    var t = Targets(args[1]);
                    if (t.Count == 0) return $"Player '{args[1]}' not found.";
                    var keys = new List<string>();
                    foreach (var a in args.Skip(2))
                    {
                        var k = Resolve(a);
                        if (k == null) return $"Unknown weapon '{a}'. Weapons: " + string.Join(", ", WeaponKeys);
                        keys.Add(k);
                    }
                    foreach (var id in t)
                    {
                        if (!held.TryGetValue(id, out var l)) held[id] = l = new List<string>();
                        foreach (var k in keys)
                        {
                            if (l.Contains(k)) continue; // one of each
                            l.Add(k);
                            Send(id, k);
                        }
                    }
                    return $"Gave {string.Join(", ", keys)} to {(t.Count == 1 ? Moderation.GetName(t[0]) : $"{t.Count} players")}.";
                }
                case "take":
                {
                    if (args.Length < 3) return "Usage: take <id|name|all> <weapon|all> [weapon...]";
                    var t = Targets(args[1]);
                    if (t.Count == 0) return $"Player '{args[1]}' not found.";
                    bool everything = args[2].ToLower() == "all";
                    var keys = new List<string>();
                    if (!everything)
                        foreach (var a in args.Skip(2))
                        {
                            var k = Resolve(a);
                            if (k == null) return $"Unknown weapon '{a}'.";
                            keys.Add(k);
                        }
                    foreach (var id in t)
                    {
                        var l = held.TryGetValue(id, out var cur) ? cur : new List<string>();
                        Set(id, everything ? new List<string>() : l.Where(k => !keys.Contains(k)).ToList());
                    }
                    return $"Took {(everything ? "everything" : string.Join(", ", keys))} from {(t.Count == 1 ? Moderation.GetName(t[0]) : $"{t.Count} players")}.";
                }
                case "loadout":
                    return LoadoutCommand(args);
            }
            return null;
        }

        static string LoadoutCommand(string[] args)
        {
            string usage = "loadout list | show <name> | save <name> <player> | create <name> <weapon...> | default <name> | reset | apply <name> <player|all> | delete <name>";
            if (args.Length < 2) return "Usage: " + usage;
            string sub = args[1].ToLower();
            string? name = args.Length > 2 ? args[2] : null;
            switch (sub)
            {
                case "list":
                    if (saved.Count == 0) return "No saved loadouts. Give/take weapons to someone, then 'loadout save <name> <player>'.";
                    return "Loadouts:\n" + string.Join("\n", saved.Select(s => $"{s.Key}{(s.Key.Equals(defaultName, StringComparison.OrdinalIgnoreCase) ? " (default)" : "")}: {Names(s.Value)}"));
                case "show":
                    if (name == null || !saved.TryGetValue(name, out var show)) return $"No loadout called '{name}'.";
                    return $"{name}: {Names(show)}";
                case "save":
                {
                    if (name == null || args.Length < 4) return "Usage: loadout save <name> <player>  (saves what that player has right now)";
                    if (name.Equals("default", StringComparison.OrdinalIgnoreCase)) return "Pick another name.";
                    ushort id = Moderation.FindPlayer(args[3]);
                    if (id == 0) return $"Player '{args[3]}' not found.";
                    saved[name] = held.TryGetValue(id, out var l) ? l.ToList() : new List<string>();
                    Save();
                    return $"Saved loadout '{name}': {Names(saved[name])}." + (name.Equals(defaultName, StringComparison.OrdinalIgnoreCase) ? " It's the default, so it applies from the next respawn." : $" Make it the default with 'loadout default {name}'.");
                }
                case "create":
                {
                    if (name == null || args.Length < 4) return "Usage: loadout create <name> <weapon> [weapon...]";
                    if (name.Equals("default", StringComparison.OrdinalIgnoreCase)) return "Pick another name.";
                    var keys = new List<string>();
                    foreach (var a in args.Skip(3))
                    {
                        var k = Resolve(a);
                        if (k == null) return $"Unknown weapon '{a}'. Weapons: " + string.Join(", ", WeaponKeys);
                        if (!keys.Contains(k)) keys.Add(k);
                    }
                    saved[name] = keys;
                    Save();
                    return $"Saved loadout '{name}': {Names(keys)}.";
                }
                case "default":
                {
                    if (name == null) return $"Default loadout: {defaultName ?? "none (the gamemode's own weapons)"}. Set it with 'loadout default <name>', 'loadout reset' to go back.";
                    if (!saved.ContainsKey(name)) return $"No loadout called '{name}'.";
                    defaultName = saved.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
                    Save();
                    // everyone who's armed right now gets it now (not Race players who turned weapons off with !w), and everyone who joins or respawns later
                    foreach (var id in NetworkManager.registeredOnGamemode.ToList())
                        if (held.TryGetValue(id, out var has) && has.Count > 0) Set(id, saved[defaultName]);
                    new MessageServerToClient.MessageChatMessage($"<color=yellow>* Weapons changed to the '{defaultName}' loadout: {Names(saved[defaultName])}</color>").SendToAll();
                    return $"'{defaultName}' is now the default loadout. Everyone has it now and gets it when they join or respawn.";
                }
                case "reset":
                case "clear":
                    defaultName = null;
                    Save();
                    return "No default loadout anymore: players get the gamemode's own weapons from their next respawn.";
                case "apply":
                {
                    if (name == null || args.Length < 4) return "Usage: loadout apply <name> <player|all>  (just for now: respawning gives the default again)";
                    if (!saved.TryGetValue(name, out var l)) return $"No loadout called '{name}'.";
                    var t = Targets(args[3]);
                    if (t.Count == 0) return $"Player '{args[3]}' not found.";
                    foreach (var id in t) Set(id, l);
                    return $"Gave the '{name}' loadout to {(t.Count == 1 ? Moderation.GetName(t[0]) : $"{t.Count} players")}.";
                }
                case "delete":
                case "remove":
                {
                    if (name == null || !saved.Remove(name)) return $"No loadout called '{name}'.";
                    if (name.Equals(defaultName, StringComparison.OrdinalIgnoreCase)) defaultName = null;
                    Save();
                    return $"Deleted loadout '{name}'.";
                }
            }
            return "Usage: " + usage;
        }
    }
}
