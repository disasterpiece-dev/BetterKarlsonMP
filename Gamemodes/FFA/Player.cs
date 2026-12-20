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
            // send weapons
            // order matters: the first 5 go in the player's hotbar unless they saved their own layout (U menu), the rest stay in the inventory
            // extra values after the 16 base stats: aim FOV (right click zoom), spread multiplier while aiming, display name
            // and on some: weapon kind ("gun" / "explosive" / "grapple"), view kick while moving, blast radius,
            // and how the gun sits in the hand on OTHER players' screens. Clients already line every gun up on the hand by itself,
            // on the spot where the default pistol sits, sized per model, so these are only an optional extra nudge: offset in meters
            // (x = right/-left, y = up, z = forward/-back) and a size multiplier on top of the model's own size (AK 1.5, sniper 3, pump 2).
            // They only need a server restart (players have to switch guns or respawn to see the change).
            // 1. AK-47 (KarlsonMP model)
            new MessageServerToClient.MessageGiveTakeWeapon("ak47", new Vector3(50f, 50f, 2.5f), new Vector3(0f, 180f, 0f), new Vector3(-0.015f, -0f, 0f), Vector3.zero, "smg", 0.2f, 0.15f, 20, 1, 0.01f, 0.2f, 0, 40f, 0, 0.1f,
                55f, 0.4f, "AK-47", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 1.5f).Send(id);
            // 2. Shotgun (KarlsonMP model)
            new MessageServerToClient.MessageGiveTakeWeapon("shotty", new Vector3(40f, 50f, 2.5f), new Vector3(0f, 180f, 0f), Vector3.zero, new Vector3(0f, 0.2f, 0.2f), "shotgun", 0.5f, 1, 8, 6, 0.075f, 0.5f, 7f, 40f, 50f, 1f,
                70f, 0.6f, "Shotgun").Send(id);
            // 3. Sniper: always 100 damage (no dropoff), inaccurate from the hip, perfect when scoped.
            //    Knocks you back like the shotgun, but harder: boostRecoil is applied per bullet, so the shotgun pushes 6 x 7 = 42, the sniper 1 x 60 = 60
            //    (no model of its own, it's a scaled up AK)
            new MessageServerToClient.MessageGiveTakeWeapon("ak47", new Vector3(65f, 65f, 3.25f), new Vector3(0f, 180f, 0f), new Vector3(-0.015f, -0f, 0f), Vector3.zero, "pistol", 0.6f, 1.2f, 5, 1, 0.08f, 0.6f, 60f, 100f, 0, 0,
                20f, 0f, "Sniper", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 3f).Send(id);
            // 4. Deagle (KarlsonMP model)
            new MessageServerToClient.MessageGiveTakeWeapon("deagle", new Vector3(1.44f, 1.44f, 0.527f), new Vector3(-90f, 0f, 0f), new Vector3(-0.3f, -0.3f, 0f), new Vector3(0f, 0.2f, 0.2f), "pistol", 0.3f, 0.4f, 1, 1, 0, 0.7f, 0, 100f, 0, 0,
                50f, 0.3f, "Deagle").Send(id);
            // 5. Grappler: the real Karlson grappler (stats are ignored)
            new MessageServerToClient.MessageGiveTakeWeapon("grappler", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "", 0f, 0f, 0, 0, 0f, 0.2f, 0f, 0f, 0f, 0f,
                0f, 1f, "Grappler", "grapple", 0f, 0f).Send(id);
            // ---- inventory only by default ----
            // Uzi (Karlson's Ak47 model): fast, low damage, falls off at range
            new MessageServerToClient.MessageGiveTakeWeapon("uzi", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "smg", 0.1f, 0.07f, 30, 1, 0.03f, 0.15f, 0, 22f, 60f, 0.25f,
                60f, 0.5f, "Uzi", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 1f).Send(id);
            // Pistol (Karlson model): accurate semi-auto
            new MessageServerToClient.MessageGiveTakeWeapon("pistol", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "pistol", 0.25f, 0.18f, 12, 1, 0.008f, 0.2f, 0, 34f, 0, 0.1f,
                55f, 0.4f, "Pistol").Send(id);
            // Pump Shotgun (Karlson model): tighter than the KMP shotgun, more pellets, less per pellet
            new MessageServerToClient.MessageGiveTakeWeapon("shotgun", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "shotgun", 0.5f, 0.8f, 5, 8, 0.05f, 0.5f, 4f, 22f, 70f, 0.3f,
                65f, 0.6f, "Pump Shotgun", "gun", 0f, 0f, new Vector3(0f, 0f, 0f), 2f).Send(id);
            // Boomer: the real Karlson boomer, the game fires its own rocket (it drops with gravity, and the explosion launches you if it's close),
            // other players take 90 on a direct hit and splash damage falling off over 6m. Of the stats only magazine, cooldown, damage and radius are used.
            new MessageServerToClient.MessageGiveTakeWeapon("boomer", Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, "shotgun", 0.6f, 1.0f, 3, 1, 0.005f, 0.6f, 0f, 90f, 0f, 0f,
                55f, 0.5f, "Boomer", "explosive", 0f, 6f).Send(id);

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
