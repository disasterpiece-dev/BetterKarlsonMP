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
    }
}
