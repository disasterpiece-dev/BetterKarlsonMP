using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;

namespace ServerKMP
{
    /// <summary>
    /// Admin commands from the in-game console (` key) instead of chat, so the chat doesn't fill up with "!kick ..." and their replies.
    /// The modded client sends console lines it doesn't know itself as a chat message starting with \u0001.
    /// We run it exactly like the same command typed in chat with a ! in front (so every core and gamemode command works),
    /// but chat replies meant for that player are collected and sent back with \u0001 in front, and the client puts them in its console.
    /// Typing !commands in chat still works too.
    /// </summary>
    public static class RemoteConsole
    {
        public const char Marker = '\u0001';

        static ushort capturing;
        static readonly List<string> captured = new List<string>();

        /// <summary>Called from MessageBase_S2C.Send: true if this chat line was swallowed for the remote console.</summary>
        public static bool TryCapture(ushort to, string text)
        {
            if (capturing == 0 || to != capturing) return false;
            captured.Add(text);
            return true;
        }

        public static void Run(MessageClientToServer.MessageChat chat, Action<MessageClientToServer.MessageChat> process)
        {
            ushort from = chat.fromId;
            string line = chat.message.TrimStart(Marker).Trim();
            if (line.StartsWith("!") || line.StartsWith("/")) line = line.Substring(1);
            if (line.Length == 0) return;
            chat.message = "!" + line;

            captured.Clear();
            capturing = from;
            try { process(chat); }
            finally { capturing = 0; }

            string reply = string.Join("\n", captured);
            captured.Clear();
            if (reply.Trim().Length == 0)
                reply = Admins.IsAdmin(from) ? "<color=#aaaaaa>(no reply)</color>"
                    : "<color=#aaaaaa>No reply. If that's an admin command: you're not an admin here.</color>";
            new MessageServerToClient.MessageChatMessage(Marker + reply).Send(from);
        }
    }
}
