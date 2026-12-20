using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerKMP.GamemodeApi
{
    public abstract class Gamemode
    {
        public virtual void ProcessMessage(MessageClientToServer.MessageBase_C2S message) { }
        public virtual void OnPlayerDisconnect(ushort id) { }
        public virtual void OnStart() { }
        public virtual void OnStop() { }
        public virtual void ServerTick() { }
        public virtual void OnMapChange() { }
        /// <summary>
        /// A server console command the core doesn't know. Return true if the gamemode handled it.
        /// </summary>
        public virtual bool OnConsoleCommand(string[] args) => false;
        /// <summary>Extra console commands to show in 'cmds'.</summary>
        public virtual IEnumerable<string> ConsoleCommands => Array.Empty<string>();
        /// <summary>The console made someone admin ('op') or took it away ('deop'). Give/take the gamemode's admin rights.</summary>
        public virtual void OnAdminChanged(ushort id, bool admin) { }
        /// <summary>True if players get weapons through Loadouts (so give / take / loadout work).</summary>
        public virtual bool UsesLoadouts => false;
        /// <summary>True if players can pick their own color (!color, Settings > Player on the client).</summary>
        public virtual bool AllowsPlayerColors => false;
        /// <summary>The gamemode's own settings for the admin panel (F3 on the modded client). Changing one runs its Command.</summary>
        public virtual IEnumerable<AdminSetting> AdminSettings => Array.Empty<AdminSetting>();
    }

    /// <summary>
    /// One row in the admin panel's gamemode tab.
    /// toggle: the panel runs "Command on" / "Command off", Value is "on" or "off".
    /// number: the panel runs "Command &lt;value&gt;" with - / + buttons moving by Step between Min and Max.
    /// button: the panel runs Command as it is.
    /// </summary>
    public class AdminSetting
    {
        public string Label = "", Kind = "button", Command = "", Value = "", Hint = "";
        public float Min, Max, Step = 1f;
        public static AdminSetting Toggle(string label, string command, bool on, string hint = "") => new AdminSetting { Label = label, Kind = "toggle", Command = command, Value = on ? "on" : "off", Hint = hint };
        public static AdminSetting Number(string label, string command, float value, float min, float max, float step, string hint = "") => new AdminSetting { Label = label, Kind = "number", Command = command, Value = value.ToString(System.Globalization.CultureInfo.InvariantCulture), Min = min, Max = max, Step = step, Hint = hint };
        public static AdminSetting Button(string label, string command, string hint = "") => new AdminSetting { Label = label, Kind = "button", Command = command, Hint = hint };
    }
}
