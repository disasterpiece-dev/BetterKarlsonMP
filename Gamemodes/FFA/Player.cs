using ServerKMP;
using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FFA
{
    public class Player
    {
        public ushort id;
        public string username;
        public int hp;
        public int kills, deaths, score;
        public DateTime invicibleUntil;
        public int spectating = 0;
        public uint respawnTaskId;
        public bool respawnTaskActive;
        public bool admin;

        public Player(ushort _id, string _username)
        {
            id = _id;
            username = _username;
            hp = 100;
            kills = 0;
            deaths = 0;
            score = 0;
            invicibleUntil = DateTime.Now;
            spectating = 0;
            respawnTaskActive = false;
            admin = false;
        }

        public void SetUsername(string _username)
        {
            username = _username;
        }

        public void SetHP(int _hp)
        {
            hp = _hp;
            new MessageServerToClient.MessageSetHP(hp).Send(id);
        }

        public void RespawnPlayer()
        {
            // reset hp
            SetHP(100);
            // pick random spawn location
            int count = MapManager.currentMap!.map_data["spawn"].Count;
            var pos = MapManager.currentMap.map_data["spawn"][new Random().Next(count)];
            invicibleUntil = DateTime.Now.AddSeconds(3);
            new MessageServerToClient.MessageRespawn(pos.Item2).Send(id);
            // weapons: the default loadout if an admin set one, otherwise all 9 (definitions in ServerNET_CORE/Loadouts.cs)
            Loadouts.GiveSpawnWeapons(id, Loadouts.FfaDefault);

            NetworkManager.broadcastPosition[id] = true;
        }

        public void EnterSpectate(ushort target)
        {
            new MessageServerToClient.MessageSpectate(target).Send(id);
            spectating = target;

            // send fake position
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
            if (respawnTaskActive)
                KMP_TaskScheduler.CancelTask(respawnTaskId);
            username = "";
        }
    }
}
