using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace ServerKMP
{
    public static class CommandManager
    {
        private static Dictionary<string, Action<string[]>> commands = new Dictionary<string, Action<string[]>>();

        public static void Init()
        {
            commands.Add("exit", (_) =>
            {
                Console.WriteLine("Quitting server..");
                Program.ExitServer();
            });
            commands.Add("map", (args) =>
            {
                if (args.Length != 2) Console.WriteLine("map [mapname] - change map to [mapname]");
                else MapManager.LoadMap(args[1]);
            });
            commands.Add("maps", (args) =>
            {
                Console.WriteLine("Default maps:");
                foreach (var x in MapManager.defaultMaps)
                    Console.WriteLine(x.name);
                Console.WriteLine("Custom maps:");
                foreach (var x in Directory.GetFiles(Path.Combine(Directory.GetCurrentDirectory(), "Maps")))
                    if (x.EndsWith(".kme_raw") && File.Exists(x.Replace(".kme_raw", ".kme_data")) ||
                        x.EndsWith(".kme") && File.Exists(x.Replace(".kme", ".kme_data")))
                        Console.WriteLine(Path.GetFileNameWithoutExtension(x));
            });
            commands.Add("gamemode", (args) =>
            {
                if (args.Length != 2) Console.WriteLine("gamemode [mode] - change gamemode to [mode]");
                else GamemodeManager.LoadGamemode(args[1]);
            });

            // moderation + movement rules (shared with in-game admin commands)
            foreach (var name in Moderation.CommandNames)
                commands.Add(name, (args) => Console.WriteLine(Moderation.HandleCommand(args, "Console")));
            // weapons + loadouts
            foreach (var name in Loadouts.CommandNames)
                commands.Add(name, (args) => Console.WriteLine(Loadouts.HandleCommand(args)));

            // admins: they can use every console command from chat with ! in front
            commands.Add("op", (args) =>
            {
                if (args.Length != 2) Console.WriteLine("op <id|name> - make a player admin (until they disconnect)");
                else Console.WriteLine(Admins.Op(args[1]));
            });
            commands.Add("deop", (args) =>
            {
                if (args.Length != 2) Console.WriteLine("deop <id|name> - take admin away");
                else Console.WriteLine(Admins.Deop(args[1]));
            });
            commands.Add("admins", (_) => Console.WriteLine(Admins.List()));

            // vote kick (players start votes with !votekick in chat)
            commands.Add("votekicks", (args) =>
            {
                bool? on = args.Length == 2 ? Moderation.ParseOnOff(args[1]) : null;
                if (on != null) Console.WriteLine(VoteKick.SetEnabled(on.Value));
                else Console.WriteLine(VoteKick.Status() + "\nvotekicks on|off - let players vote kick (!votekick <player>)");
            });
            commands.Add("votecancel", (_) => Console.WriteLine(VoteKick.Cancel()));
            commands.Add("voteunblock", (args) =>
            {
                if (args.Length != 2) Console.WriteLine("voteunblock <name|ip> - let a vote kicked player back in before the 5 minutes are up");
                else Console.WriteLine(VoteKick.Unblock(args[1]));
            });

            commands.Add("cmds", (_) =>
            {
                Console.WriteLine("List of commands:");
                foreach (var x in commands)
                    Console.WriteLine(x.Key);
                if (GamemodeManager.currentGamemode != null)
                    foreach (var x in GamemodeManager.currentGamemode.ConsoleCommands)
                        Console.WriteLine(x + " (gamemode)");
            });
        }

        /// <summary>A console command (the core's or the current gamemode's).</summary>
        public static bool IsCommand(string label)
            => commands.ContainsKey(label) || (GamemodeManager.currentGamemode != null && GamemodeManager.currentGamemode.ConsoleCommands.Contains(label));

        /// <summary>Run a console command and return what it printed instead of printing it (for admins in chat).</summary>
        public static string ExecuteCaptured(string label, string[] args)
        {
            var old = Console.Out;
            var sw = new StringWriter();
            Console.SetOut(sw);
            try { Execute(label, args); }
            catch (Exception e) { sw.WriteLine("Error: " + e.Message); }
            finally { Console.SetOut(old); }
            return sw.ToString();
        }

        public static void Execute(string label, string[] args)
        {
            if (commands.TryGetValue(label, out var value))
                value(args);
            else if (GamemodeManager.currentGamemode != null && GamemodeManager.currentGamemode.OnConsoleCommand(args))
                return;
            else
                Console.WriteLine($"Unknown command {label}. Run 'cmds' for a list of commands");
        }
    }
}

