using ServerKMP;
using ServerKMP.GamemodeApi;

namespace Tag
{
    public enum Role { None, Tagger, Runner }

    public class Player
    {
        public ushort id;
        public string username;
        public bool admin;
        public bool ready;
        public Role role = Role.None;
        public bool tagged;
        public int tags;
        public ushort spectating = 0;
        private readonly Dictionary<MessageServerToClient.MessageHUDMessage.ScreenPos, string> hudSent = new Dictionary<MessageServerToClient.MessageHUDMessage.ScreenPos, string>();

        public Player(ushort _id, string _username)
        {
            id = _id;
            username = _username;
        }

        /// <summary>Still playing this round (not tagged, not a mid-round joiner).</summary>
        public bool InGame => role == Role.Tagger || role == Role.Runner && !tagged;

        /// <summary>Send a HUD text, only if it changed (the HUD is updated every tick).</summary>
        public void Hud(MessageServerToClient.MessageHUDMessage.ScreenPos pos, string text)
        {
            if (hudSent.TryGetValue(pos, out var old) && old == text) return;
            hudSent[pos] = text;
            new MessageServerToClient.MessageHUDMessage(pos, text).Send(id);
        }
        /// <summary>The client lost its HUD (reloaded the scene): send everything again.</summary>
        public void ResetHud() { hudSent.Clear(); tagHudSent = null; }

        private string? tagHudSent;
        /// <summary>Send the Tag HUD state (newer clients draw the HUD from this), only if it changed.</summary>
        public void TagHud(string state)
        {
            if (tagHudSent == state) return;
            tagHudSent = state;
            new MessageServerToClient.MessageGamerules().AddRule(MessageServerToClient.MessageGamerules.Rules.TagHud, state).Compile().Send(id);
        }

        public void TakeWeapons()
        {
            // no guns in tag (also clears guns left over from another gamemode)
            for (int i = 0; i < 16; i++)
                new MessageServerToClient.MessageGiveTakeWeapon(0).Send(id);
        }

        public void Spawn(Vector3 pos)
        {
            new MessageServerToClient.MessageSetHP(0).Send(id); // hides the hp bar, nobody takes damage here
            new MessageServerToClient.MessageRespawn(pos).Send(id);
            TakeWeapons();
            NetworkManager.broadcastPosition[id] = true;
        }

        /// <summary>Spawn between rounds (same place as in a round: the map's spawn).</summary>
        public void RespawnLobby()
        {
            Spawn(GamemodeEntry.MapSpawn());
        }

        public void EnterSpectate(ushort target)
        {
            new MessageServerToClient.MessageSpectate(target).Send(id);
            spectating = target;
            NetworkManager.broadcastPosition[id] = false;
        }
        public void ExitSpectate()
        {
            new MessageServerToClient.MessageSpectate().Send(id);
            spectating = 0;
            NetworkManager.broadcastPosition[id] = true;
        }

        public void EnableAdmin()
        {
            if (admin) return;
            admin = true;
            Admins.Add(id);
            string plain = NetworkManager.usernameDatabase.TryGetValue(id, out var n) ? n : username;
            username = "<color=#ee4444>(A)</color> <color=#ff9494>" + plain + "</color>";
            new MessageServerToClient.MessageChatMessage($"{username} is now an admin").SendToAll();
        }

        public void DisableAdmin()
        {
            admin = false;
            username = NetworkManager.usernameDatabase.TryGetValue(id, out var n) ? n : username;
        }

        public void Destroy()
        {
            username = "";
        }
    }
}
