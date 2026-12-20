using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerKMP
{
    public static class Config
    {
        public static void LoadConfig()
        {
            if (!File.Exists("config"))
                File.WriteAllText("config", "#port to be used by Riptide\nport=11337\n\n#startup gamemode\ngamemode=FFA\n\n#movement rules (true/false), can be changed live with the 'slide' / 'jump' commands\nallow_slide=true\nallow_jump=true\n\n#players can open the U menu to change their hotbar (true/false), live with the 'inventory' command\nallow_inventory=true\n\n#player votes (true/false), live with 'votes <kick|map|mode|all> <on|off>'\n#!votekick <player>, !votemap <map>, !votemode <gamemode> (modded clients also get a menu on M)\nvotekick=true\nvotemap=true\nvotemode=true");
            string[] lines = File.ReadAllLines("config");
            foreach (var line in lines)
            {
                if (line.Length == 0 || line.Trim().Length == 0 || line.StartsWith("#")) continue;
                var split = line.Split('=');
                switch (split[0].Trim())
                {
                    case "tps":
                        TPS = int.Parse(split[1].Trim());
                        break;
                    case "port":
                        PORT = ushort.Parse(split[1].Trim());
                        break;
                    case "gamemode":
                        GAMEMODE = split[1].Trim();
                        break;
                    case "max_players":
                        MAX_PLAYERS = ushort.Parse(split[1].Trim());
                        break;
                    case "motd":
                        MOTD = NetworkManager.MOTD = split[1].Trim();
                        break;
                    case "allow_slide":
                        ALLOW_SLIDE = ParseBool(split[1]);
                        break;
                    case "allow_jump":
                        ALLOW_JUMP = ParseBool(split[1]);
                        break;
                    case "allow_inventory":
                        ALLOW_INVENTORY = ParseBool(split[1]);
                        break;
                    case "votekick":
                        Votes.KickEnabled = ParseBool(split[1]);
                        break;
                    case "votemap":
                        Votes.MapEnabled = ParseBool(split[1]);
                        break;
                    case "votemode":
                        Votes.ModeEnabled = ParseBool(split[1]);
                        break;
                    default:
                        Console.WriteLine($"[ERROR] Found unknown key in config '{split[0]}'");
                        Console.WriteLine($"[ERROR] Line: '{line}'");
                        break;
                }
            }
        }

        public static int TPS { get; private set; } = 50; // match TPS with Unity's Time.fixedDeltaTime
        public static int MSPT => 1000 / TPS;
        public static ushort PORT { get; private set; } = 11337;
        public static string GAMEMODE { get; set; } = "FFA";
        public static ushort MAX_PLAYERS { get; private set; } = 16;
        public static string MOTD = "<MOTD>";
        public static bool ALLOW_SLIDE = true;
        public static bool ALLOW_JUMP = true;
        public static bool ALLOW_INVENTORY = true;

        private static bool ParseBool(string s)
        {
            s = s.Trim().ToLower();
            return s == "true" || s == "1" || s == "on" || s == "yes";
        }
    }
}
