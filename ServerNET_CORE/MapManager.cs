using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerKMP
{
    public static class MapManager
    {
        public static List<Map> defaultMaps = new List<Map>();

        public static void Init()
        {
            defaultMaps.Add(new Map("1Sandbox0", new Dictionary<string, List<(string, Vector3, Vector3, Vector3)>> {
                { "spawn", new List<(string, Vector3, Vector3, Vector3)>() { ("spawn", new Vector3(0f, 0f, -50f), Vector3.zero, Vector3.zero) }
                } }, true, true));
            // the rest of the original Karlson levels. we don't know good spawn points for these server-side,
            // so they use the AutoSpawn marker: the client picks a spot itself (level start or where an enemy stood)
            foreach (var level in new[] { "0Tutorial", "2Sandbox1", "3Sandbox2", "4Escape0", "5Escape1", "6Escape2", "7Escape3", "8Sky0", "9Sky1", "10Sky2" })
                defaultMaps.Add(new Map(level, new Dictionary<string, List<(string, Vector3, Vector3, Vector3)>> {
                    { "spawn", new List<(string, Vector3, Vector3, Vector3)>() { ("spawn", AutoSpawn, Vector3.zero, Vector3.zero) } }
                }, true, true));
            Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "Maps"));
            currentMap = defaultMaps[0];
        }

        public static Map? currentMap = null;

        /// <summary>Custom maps in the Maps folder (a .kme or .kme_raw with its .kme_data).</summary>
        public static List<string> CustomMapNames()
        {
            var dir = Path.Combine(Directory.GetCurrentDirectory(), "Maps");
            var list = new List<string>();
            if (!Directory.Exists(dir)) return list;
            foreach (var x in Directory.GetFiles(dir))
                if (x.EndsWith(".kme_raw") && File.Exists(x.Replace(".kme_raw", ".kme_data")) ||
                    x.EndsWith(".kme") && File.Exists(x.Replace(".kme", ".kme_data")))
                    list.Add(Path.GetFileNameWithoutExtension(x));
            return list.Distinct().OrderBy(n => n).ToList();
        }

        /// <summary>Every map that can be loaded: the original levels, then custom maps.</summary>
        public static List<string> AllMapNames() => defaultMaps.Select(m => m.name).Concat(CustomMapNames()).ToList();

        /// <summary>
        /// Spawn position marker meaning "let the client choose a spawn point in the level".
        /// Send it in MessageRespawn like any other position.
        /// </summary>
        public static readonly Vector3 AutoSpawn = new Vector3(0f, -99999f, 0f);

        /// <summary>
        /// Like AutoSpawn, but every client builds the same list of random points on the level (from the seed)
        /// and takes point number [index]. Give players different indexes to spread them out.
        /// </summary>
        public static Vector3 SharedRandomSpawn(int seed, int index) => new Vector3(seed % 1000000, -99998f, index);

        /// <summary>
        /// Original levels: spawn where the vanilla game puts you at the start of the level (the client remembers it when the level loads).
        /// </summary>
        public static readonly Vector3 LevelStartSpawn = new Vector3(0f, -99997f, 0f);

        public static void LoadMap(string mapName)
        {
            if (defaultMaps.Count(x => x.name == mapName) == 1)
            {
                currentMap = (from x in defaultMaps where x.name == mapName select x).First();
                Console.WriteLine("Switched map to default map " + mapName);
            }
            else
            {
                if (!File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme_data")))
                    Console.WriteLine($"File '{mapName}.kme_data' doesn't exist!");
                else
                {
                    // load metadata
                    Dictionary<string, List<(string, Vector3, Vector3, Vector3)>> map_data = new Dictionary<string, List<(string, Vector3, Vector3, Vector3)>>();
                    using (FileStream fs = File.OpenRead(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme_data")))
                    using (BinaryReader br = new BinaryReader(fs))
                    {
                        int len = br.ReadInt32();
                        while (len-- > 0)
                        {
                            string keyName = br.ReadString();
                            int keyCount = br.ReadInt32();
                            List<(string, Vector3, Vector3, Vector3)> values = new List<(string, Vector3, Vector3, Vector3)>();
                            while (keyCount-- > 0)
                                values.Add((br.ReadString(), br.ReadVector3(), br.ReadVector3(), br.ReadVector3()));
                            map_data.Add(keyName, values);
                        }
                    }
                    if (File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme")))
                    {
                        Map map = new Map(mapName, map_data, false, false);
                        currentMap = map;
                        Console.WriteLine("Switched map to custom map " + mapName);
                        FileUploader.mapData = File.ReadAllBytes(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme"));
                    }
                    else if (File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme_raw")))
                    {
                        Map map = new Map(mapName, map_data, false, true);
                        currentMap = map;
                        Console.WriteLine("Switched map to custom legacy map " + mapName);
                        FileUploader.mapData = File.ReadAllBytes(Path.Combine(Directory.GetCurrentDirectory(), "Maps", mapName + ".kme_raw"));
                    }
                    else
                    {
                        Console.WriteLine($"File '{mapName}.kme' or '{mapName}.kme_raw' doesn't exist!");
                    }
                }
            }
            GamemodeManager.SafeCall(GamemodeManager.currentGamemode!.OnMapChange);
            Votes.BroadcastInfo();
        }

        public class Map
        {
            public string name;
            public Dictionary<string, List<(string, Vector3, Vector3, Vector3)>> map_data;
            public bool isDefault = false;
            public bool isLegacy = true;
            public Map(string name, Dictionary<string, List<(string, Vector3, Vector3, Vector3)>> map_data, bool isDefault, bool isLegacy)
            {
                this.name = name;
                this.map_data = map_data;
                this.isDefault = isDefault;
                this.isLegacy = isLegacy;
            }
        }
    }
}
