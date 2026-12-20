using ServerKMP;
using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Race
{
    public class Player
    {
        public ushort id;
        public string username;
        public ushort spectating = 0;
        public bool admin;
        public DateTime lastTimeInZone;
        public int score;
        public bool weapons;
        public bool show_hp;
        public bool in_zone;
        public bool sounds;
        public int pb;

        public Player(ushort _id, string _username)
        {
            id = _id;
            username = _username;
            spectating = 0;
            score = 0;
            admin = false;
            weapons = true;
            show_hp = true;
            in_zone = false;
            sounds = true;
            pb = 0;
        }

        public void SetUsername(string _username)
        {
            username = _username;
        }

        // the default loadout if an admin set one, otherwise AK + Deagle
        public void GiveWeapons() => Loadouts.GiveSpawnWeapons(id, Loadouts.RaceDefault);

        public void TakeWeapons() => Loadouts.Clear(id);

        public void RespawnPlayer()
        {
            if (show_hp)
                new MessageServerToClient.MessageSetHP(100).Send(id);
            else
                new MessageServerToClient.MessageSetHP(0).Send(id);
            var pos = MapManager.currentMap!.map_data["spawn"][0];
            new MessageServerToClient.MessageRespawn(pos.Item2).Send(id);
            if (weapons)
                GiveWeapons();
            NetworkManager.broadcastPosition[id] = true;
        }

        public void EnterSpectate(ushort target)
        {
            new MessageServerToClient.MessageSpectate(target).Send(id);
            spectating = target;

            new MessageServerToClient.MessageHUDMessage(MessageServerToClient.MessageHUDMessage.ScreenPos.TopCenter, $"<size=25>Spectating {GamemodeEntry.players[target].username}</size>").Send(id);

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
            new MessageServerToClient.MessageChatMessage($"<color=#c56cf5><b>»</b> {username} is now an admin</color>").SendToAll();
        }

        public string GetPbTime()
        {
            if (pb == 0)
                return " <color=yellow>[No PB set]</color>";
            return $" <color=yellow>[{MessageHandlers.FormatTime(pb)}]</color>";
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
