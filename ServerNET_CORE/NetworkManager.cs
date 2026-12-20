using Riptide.Utils;
using Riptide;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using ServerKMP.GamemodeApi;
using System.Net;
using System.Security.Cryptography;

namespace ServerKMP
{
    public static class NetworkManager
    {
        public const ulong ProtocolVersion = 5;

        public static Server? server;
        public static int CurrentTick { get; private set; } = 0;
        public static HashSet<ushort> clientsAwaitingHandshake = new HashSet<ushort>(); // players that need to send handshake
        public static HashSet<ushort> registeredOnGamemode = new HashSet<ushort>(); // players that were sent to gamemode to be processed via C2S handshake
        public static Dictionary<ushort, string> usernameDatabase = new Dictionary<ushort, string>();
        public static Dictionary<ushort, RSACryptoServiceProvider> passwordEncryption = new Dictionary<ushort, RSACryptoServiceProvider>();
        public static Dictionary<ushort, bool> broadcastPosition = new Dictionary<ushort, bool>();
        public static string MOTD = "<MOTD>";
        // the gun each player is holding (model + first person scale/rotation), so others can draw it in their hand
        public static Dictionary<ushort, (string model, Vector3 scale, Vector3 rotation, Vector3 handOffset, float handScale)> heldWeapons = new Dictionary<ushort, (string, Vector3, Vector3, Vector3, float)>();

        // players currently hanging off a grapple, and where it's attached
        public static Dictionary<ushort, Vector3> grapples = new Dictionary<ushort, Vector3>();

        public static Message GrappleMessage(ushort id, bool active, Vector3 point)
        {
            Message m = Message.Create(MessageSendMode.Reliable, Packet_S2C.grapple);
            m.Add(id).Add(active).Add(point);
            return m;
        }

        public static Message HeldWeaponMessage(ushort id, (string model, Vector3 scale, Vector3 rotation, Vector3 handOffset, float handScale) held)
        {
            Message m = Message.Create(MessageSendMode.Reliable, Packet_S2C.heldWeapon);
            m.Add(id).Add(held.model).Add(held.scale).Add(held.rotation).Add(held.handOffset).Add(held.handScale);
            return m;
        }

        public static void Start()
        {
            Console.WriteLine($"Starting server (port {Config.PORT}, {Config.MAX_PLAYERS} max clients)");
            RiptideLogger.Initialize(Console.WriteLine, false);
            server = new Server(new Riptide.Transports.Udp.UdpServer(Riptide.Transports.Udp.SocketMode.IPv4Only), "Riptide");
            //server = new Server("Riptide");
            server.Start(Config.PORT, Config.MAX_PLAYERS);
            server.ClientConnected += Server_ClientConnected;
            server.ClientDisconnected += Server_ClientDisconnected;
        }

        private static void Server_ClientConnected(object? sender, ServerConnectedEventArgs e)
        {
            // ip ban check
            var ipBan = Moderation.GetIpBan(Moderation.GetIp(e.Client));
            if (ipBan != null)
            {
                Console.WriteLine($"Rejected connection from banned ip {Moderation.GetIp(e.Client)}");
                server!.DisconnectClient(e.Client, Message.Create().Add("You are banned from this server: " + ipBan.reason));
                return;
            }
            Message handshake = Message.Create(MessageSendMode.Reliable, Packet_S2C.handshake);
            handshake.Add(MOTD).Add((ushort)registeredOnGamemode.Count).Add(server!.MaxClientCount).Add(ProtocolVersion);
            server!.Send(handshake, e.Client);
            clientsAwaitingHandshake.Add(e.Client.Id);
            KMP_TaskScheduler.Schedule(() =>
            {
                if (!e.Client.IsConnected) return; // client alr disconnected
                if (clientsAwaitingHandshake.Contains(e.Client.Id))
                    server.DisconnectClient(e.Client, Message.Create().Add("Didn't respond to handshake."));
            }, DateTime.Now.AddSeconds(30));
        }

        private static void Server_ClientDisconnected(object? sender, ServerDisconnectedEventArgs e)
        {
            if (clientsAwaitingHandshake.Contains(e.Client.Id))
                clientsAwaitingHandshake.Remove(e.Client.Id);
            if (TickManager.netObjects.ContainsKey(e.Client.Id))
                TickManager.netObjects.Remove(e.Client.Id);
            heldWeapons.Remove(e.Client.Id);
            Admins.Forget(e.Client.Id);
            if (grapples.Remove(e.Client.Id))
                foreach (ushort id in registeredOnGamemode)
                    if (id != e.Client.Id)
                        server!.Send(GrappleMessage(e.Client.Id, false, new Vector3(0f, 0f, 0f)), id);
            if (registeredOnGamemode.Contains(e.Client.Id))
            {
                registeredOnGamemode.Remove(e.Client.Id);
                GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.OnPlayerDisconnect(e.Client.Id));
            }
            Votes.OnLeave(e.Client.Id);
            Loadouts.Forget(e.Client.Id);
            PlayerColors.Forget(e.Client.Id);
            AdminPanel.Forget(e.Client.Id);
        }

        public static void Update()
        {
            server!.Update();
        }

        public static void Exit()
        {
            server!.Stop();
        }
    }


    public static class Packet_S2C
    {
        public const ushort handshake = 1; // handshake, send MOTD
        public const ushort initialPlayerList = 2; // initial player list
        public const ushort addPlayer = 3; // player join/left
        public const ushort playerData = 4; // server snapshot of the world
        public const ushort bullet = 5; // bullet ray
        public const ushort killFeed = 6;
        public const ushort teleport = 7;
        public const ushort map = 8;
        public const ushort hp = 9;
        public const ushort kill = 10; // we killed someone
        public const ushort death = 11; // we died
        public const ushort respawn = 12; // server respawned us (teleport should come before/after)
        public const ushort chat = 13;
        public const ushort scoreboard = 14;
        public const ushort colorPlayer = 15; // color: 'yellow', 'red', 'blue'
        public const ushort spectate = 16; // spectate player / exit spectate
        public const ushort hudMessage = 17;
        public const ushort selfBulletColor = 18; // change own bullet color
        public const ushort showNametags = 19;
        public const ushort weapons = 20; // give/remove weapon
        public const ushort collisions = 21;
        public const ushort levelprop = 22; // create/destroy prop
        public const ushort linkprop = 23; // link prop to player
        public const ushort password = 24; // for requesting a password from player
        public const ushort file_dl = 25; // send file for download to the client (includes length and checksum)
        public const ushort file_data = 26; // sending file part in response to client request
        public const ushort sync = 27; // sync current tick to client
        public const ushort animationData = 28; // send animation data to clients (doesn't need to be interpolated)
        public const ushort gamerules = 29; // set of constants that may be expanded later
        public const ushort explosion = 30; // relay of a client's boomer explosion (visual only)
        public const ushort heldWeapon = 31; // which gun another player is holding
        public const ushort grapple = 32; // another player's grapple rope attached / let go
        public const ushort rocket = 33; // another player fired a boomer rocket (clients fly it themselves)
        public const ushort freeze = 34; // freeze / unfreeze the client's movement (seconds, 0 = unfreeze)
        public const ushort nametagColor = 35; // color of a player's nametag ("" = default)
        public const ushort push = 36; // knock the client around (impulse on its rigidbody, like the shotgun's recoil), Tag slaps
    }
    public static class Packet_C2S
    {
        public const ushort handshake = 1; // handshake, send discord bearer
        public const ushort position = 2; // position
        public const ushort requestScene = 3; // request sync and initialPlayerList
        public const ushort shoot = 4; // client shoot
        public const ushort damage = 5; // damage report after shoot
        public const ushort chat = 6;
        public const ushort pickup = 7; // announce prop pickup
        public const ushort password = 8; // for sending a password to the server
        public const ushort file_data = 9; // request file part for download
        public const ushort explosion = 10; // client's boomer exploded (visual, damage comes as a normal damage report)
        public const ushort heldWeapon = 11; // client switched guns
        public const ushort grapple = 12; // client's grapple rope attached / let go
        public const ushort rocket = 13; // client fired a boomer rocket: start position, rotation, velocity, gravity, drag
        public const ushort tag = 14; // client clicked on another player (Tag gamemode): victim id
    }

    public static class ServerHandle
    {
        [MessageHandler(Packet_C2S.handshake)]
        public static void Handshake(ushort from, Message message)
        {
            string username = message.GetString();
            try
            {
                ulong protocolVersion = message.GetULong();
                if (protocolVersion != NetworkManager.ProtocolVersion)
                {
                    if (protocolVersion < NetworkManager.ProtocolVersion)
                        NetManager.KickClient(from, "Your client is too old. Update KMP!");
                    else
                        NetManager.KickClient(from, "Server is too old! You need to wait for it to be updated.");
                    Console.WriteLine($"Rejected ({from}) {username} because protocol doesn't match.");
                    return;
                }
                // username ban check
                var nameBan = Moderation.GetNameBan(username);
                if (nameBan != null)
                {
                    Console.WriteLine($"Rejected ({from}) {username} because they are banned.");
                    NetManager.KickClient(from, "You are banned from this server: " + nameBan.reason);
                    return;
                }
                var voteBlock = Votes.RejoinBlock(username, Moderation.GetIp(from));
                if (voteBlock != null)
                {
                    Console.WriteLine($"Rejected ({from}) {username}: vote kicked recently.");
                    NetManager.KickClient(from, voteBlock);
                    return;
                }
                Console.WriteLine($"Client {from} logged in as {username}");
                NetworkManager.clientsAwaitingHandshake.Remove(from);
                NetworkManager.registeredOnGamemode.Add(from);
                NetworkManager.usernameDatabase[from] = username;
                NetworkManager.broadcastPosition[from] = false;
                new MessageServerToClient.MessageSync(TickManager.CurrentTick).Send(from);
                Moderation.MovementRules().Send(from); // slide / jump / inventory rules
                Votes.InfoRules().Send(from); // vote menu: maps, gamemodes, which votes are on
                TickManager.netObjects.Add(from, new KPlayer());
                GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessageHandshake(from, username)));
                PlayerColors.OnJoin(from);
            }
            catch
            {
                NetManager.KickClient(from, "Your client is too old. Update KMP!");
            }
        }
        [MessageHandler(Packet_C2S.position)]
        public static void PositionData(ushort from, Message message)
        {
            if (!TickManager.netObjects.TryGetValue(from, out KPlayer? value))
            {
                NetManager.KickClient(from, "Bad packet");
                return;
            }
            var msg = new MessageClientToServer.MessagePositionData(from, message);
            value.pos = msg.position;
            value.rot = msg.rotation;
            value.crouching = msg.crouching;
            value.grounded = msg.grounded;
            value.moving = msg.moving;
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(msg));
        }
        [MessageHandler(Packet_C2S.requestScene)]
        public static void RequestScene(ushort from, Message message)
        {
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessageRequestScene(from, message)));
            // tell the (re)loaded client what everyone is holding
            foreach (var held in NetworkManager.heldWeapons)
                if (held.Key != from && NetworkManager.registeredOnGamemode.Contains(held.Key))
                    NetworkManager.server!.Send(NetworkManager.HeldWeaponMessage(held.Key, held.Value), from);
            foreach (var g in NetworkManager.grapples)
                if (g.Key != from && NetworkManager.registeredOnGamemode.Contains(g.Key))
                    NetworkManager.server!.Send(NetworkManager.GrappleMessage(g.Key, true, g.Value), from);
        }
        [MessageHandler(Packet_C2S.rocket)]
        public static void Rocket(ushort from, Message message)
        {
            // visual only: sanity check, then pass it on, every client simulates the flight itself
            if (!NetworkManager.registeredOnGamemode.Contains(from)) return;
            Vector3 pos = message.GetVector3(), euler = message.GetVector3(), velocity = message.GetVector3();
            bool useGravity = message.GetBool();
            float drag = message.GetFloat();
            static bool Bad(float f) => float.IsNaN(f) || float.IsInfinity(f);
            if (Bad(pos.x) || Bad(pos.y) || Bad(pos.z) || Bad(euler.x) || Bad(euler.y) || Bad(euler.z) || Bad(velocity.x) || Bad(velocity.y) || Bad(velocity.z) || Bad(drag)) return;
            if (velocity.x * velocity.x + velocity.y * velocity.y + velocity.z * velocity.z > 1000f * 1000f) return; // nothing in Karlson goes that fast
            if (drag < 0f || drag > 100f) return;
            Message relay = Message.Create(MessageSendMode.Reliable, Packet_S2C.rocket);
            relay.Add(from).Add(pos).Add(euler).Add(velocity).Add(useGravity).Add(drag);
            foreach (ushort id in NetworkManager.registeredOnGamemode)
                if (id != from)
                    NetworkManager.server!.Send(relay, id, false);
            relay.Release();
        }
        [MessageHandler(Packet_C2S.grapple)]
        public static void Grapple(ushort from, Message message)
        {
            if (!NetworkManager.registeredOnGamemode.Contains(from)) return;
            bool active = message.GetBool();
            Vector3 point = message.GetVector3();
            if (float.IsNaN(point.x) || float.IsNaN(point.y) || float.IsNaN(point.z) || float.IsInfinity(point.x) || float.IsInfinity(point.y) || float.IsInfinity(point.z)) return;
            if (active) NetworkManager.grapples[from] = point;
            else if (!NetworkManager.grapples.Remove(from)) return; // wasn't grappling, nothing to tell anyone
            Message relay = NetworkManager.GrappleMessage(from, active, point);
            foreach (ushort id in NetworkManager.registeredOnGamemode)
                if (id != from)
                    NetworkManager.server!.Send(relay, id, false);
            relay.Release();
        }
        [MessageHandler(Packet_C2S.heldWeapon)]
        public static void HeldWeapon(ushort from, Message message)
        {
            if (!NetworkManager.registeredOnGamemode.Contains(from)) return;
            string model = message.GetString();
            Vector3 scale = message.GetVector3(), rotation = message.GetVector3();
            // only short plain names, it's just a model lookup on the other clients
            if (model.Length > 16 || !model.All(c => char.IsLetterOrDigit(c) || c == '_')) return;
            if (float.IsNaN(scale.x) || float.IsNaN(scale.y) || float.IsNaN(scale.z) || Math.Abs(scale.x) > 1000f || Math.Abs(scale.y) > 1000f || Math.Abs(scale.z) > 1000f) return;
            if (float.IsNaN(rotation.x) || float.IsNaN(rotation.y) || float.IsNaN(rotation.z)) return;
            // optional (newer clients): where the gun sits in the hand
            Vector3 handOffset = new Vector3(0f, 0f, 0f);
            float handScale = 1f;
            if (message.UnreadBits >= 128)
            {
                handOffset = message.GetVector3();
                handScale = message.GetFloat();
                if (float.IsNaN(handOffset.x) || float.IsNaN(handOffset.y) || float.IsNaN(handOffset.z) || Math.Abs(handOffset.x) > 3f || Math.Abs(handOffset.y) > 3f || Math.Abs(handOffset.z) > 3f) handOffset = new Vector3(0f, 0f, 0f);
                if (float.IsNaN(handScale) || handScale < 0.05f || handScale > 10f) handScale = 1f;
            }
            var held = (model, scale, rotation, handOffset, handScale);
            NetworkManager.heldWeapons[from] = held;
            Message relay = NetworkManager.HeldWeaponMessage(from, held);
            foreach (ushort id in NetworkManager.registeredOnGamemode)
                if (id != from)
                    NetworkManager.server!.Send(relay, id, false);
            relay.Release();
        }
        [MessageHandler(Packet_C2S.shoot)]
        public static void Shoot(ushort from, Message message)
            => GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessageShoot(from, message)));
        [MessageHandler(Packet_C2S.damage)]
        public static void Damage(ushort from, Message message)
            => GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessageDamage(from, message)));
        [MessageHandler(Packet_C2S.chat)]
        public static void Chat(ushort from, Message message)
        {
            var chat = new MessageClientToServer.MessageChat(from, message);
            // a line typed in the modded client's console (` key): run it like a !command, replies go back to the console
            if (chat.message.Length > 0 && chat.message[0] == RemoteConsole.Marker)
            {
                RemoteConsole.Run(chat, c =>
                {
                    if (Votes.HandleChat(from, c.message) || PlayerColors.HandleChat(from, c.message)) return;
                    GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(c));
                });
                return;
            }
            // chat timeout: block normal messages, but still let commands (like !admin) through
            int timeoutLeft = Moderation.TimeoutLeft(from);
            if (timeoutLeft > 0 && !chat.message.StartsWith("!"))
            {
                new MessageServerToClient.MessageChatMessage($"<color=red>You are timed out from chat for {Moderation.FormatTime(timeoutLeft)}.</color>").Send(from);
                return;
            }
            if (Votes.HandleChat(from, chat.message)) return; // !votekick / !votemap / !votemode / !yes / !no work in every gamemode
            if (PlayerColors.HandleChat(from, chat.message)) return; // !color
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(chat));
        }
        [MessageHandler(Packet_C2S.tag)]
        public static void Tag(ushort from, Message message)
        {
            if (message.UnreadBits < 16) return;
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessageTag(from, message)));
        }
        [MessageHandler(Packet_C2S.pickup)]
        public static void Pickup(ushort from, Message message)
            => GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessagePickup(from, message)));
        [MessageHandler(Packet_C2S.password)]
        public static void Password(ushort from, Message message)
        {
            if (!NetworkManager.passwordEncryption.TryGetValue(from, out RSACryptoServiceProvider? value))
            {
                NetManager.KickClient(from, "Bad packet");
                return;
            }
            byte[] pw_enc = message.GetBytes();
            if (pw_enc.Length == 0)
            {
                value.Dispose();
                NetworkManager.passwordEncryption.Remove(from);
                GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessagePassword(from, "")));
                return;
            }
            // decrypt password
            var rsa = NetworkManager.passwordEncryption[from];
            var password = Encoding.UTF8.GetString(rsa.Decrypt(pw_enc, false));
            rsa.Dispose();
            NetworkManager.passwordEncryption.Remove(from);
            GamemodeManager.SafeCall(() => GamemodeManager.currentGamemode!.ProcessMessage(new MessageClientToServer.MessagePassword(from, password)));
        }
        [MessageHandler(Packet_C2S.explosion)]
        public static void Explosion(ushort from, Message message)
        {
            // visual only, so the server just sanity checks it and passes it on to everyone else
            if (!NetworkManager.registeredOnGamemode.Contains(from)) return;
            Vector3 pos = message.GetVector3();
            float radius = message.GetFloat();
            if (float.IsNaN(radius) || radius <= 0f || radius > 20f) return;
            if (float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z)) return;
            Message relay = Message.Create(MessageSendMode.Reliable, Packet_S2C.explosion);
            relay.Add(from).Add(pos).Add(radius);
            foreach (ushort id in NetworkManager.registeredOnGamemode)
                if (id != from)
                    NetworkManager.server!.Send(relay, id, false);
            relay.Release();
        }
        [MessageHandler(Packet_C2S.file_data)]
        public static void FileData(ushort from, Message message)
        {
            string fileName = message.GetString();
            // rn we only allow downloading of the map
            if (fileName != MapManager.currentMap!.name)
            {
                new MessageServerToClient.MessageFilePart([]).Send(from);
                return;
            }
            new MessageServerToClient.MessageFilePart(FileUploader.GetMapPart(message.GetUShort())).Send(from);
        }
    }
}
