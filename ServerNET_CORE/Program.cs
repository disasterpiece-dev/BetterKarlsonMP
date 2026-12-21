using ServerKMP.GamemodeApi;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ServerKMP
{
    internal class Program
    {
        static Thread? mainThread;
        static bool serverRunning = true;
        public static bool IsServerRunning => serverRunning;
        public static void ExitServer() => serverRunning = false;

        // console commands are read on the main (input) thread, but networking/gamemode state
        // lives on MainThread, so commands get queued and executed there between ticks
        private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> mainThreadQueue = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        public static void RunOnMainThread(Action action) => mainThreadQueue.Enqueue(action);

        static void Main(string[] _)
        {
            Config.LoadConfig();
            AutoUpdate.Startup(); // may install a newer version and restart before anything else happens
            mainThread = new Thread(MainThread);
            mainThread.Start();

            CommandManager.Init();
            MapManager.Init();
            Moderation.Init();
            Loadouts.Load();
            while (serverRunning)
            {
                string? command = Console.ReadLine();
                if (command == null) { Thread.Sleep(100); continue; } // stdin closed (e.g. running as a service)
                string[] args = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (args.Length == 0) continue;
                string label = args[0];
                RunOnMainThread(() => CommandManager.Execute(label, args));
            }
        }

        static void MainThread()
        {
            Console.WriteLine($"Main Thread started, running at {Config.TPS} TPS (1 tick every {Config.MSPT} ms)");

            // start networking
            NetworkManager.Start();

            // add asm resolve
            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;

            // load gamemode
            GamemodeManager.Init();

            DateTime _nextLoop = DateTime.Now;
            while (serverRunning)
            {
                while (_nextLoop < DateTime.Now)
                {
                    while (mainThreadQueue.TryDequeue(out var queued))
                    {
                        try { queued(); }
                        catch (Exception e) { Console.WriteLine("[ERROR] " + e); }
                    }
                    Update();
                    GamemodeManager.SafeCall(GamemodeManager.currentGamemode!.ServerTick);
                    try { Votes.Tick(); } catch (Exception e) { Console.WriteLine("[ERROR] votes: " + e); }
                    try { AdminPanel.Tick(); } catch (Exception e) { Console.WriteLine("[ERROR] admin panel: " + e); }
                    try { AutoUpdate.Tick(); } catch (Exception e) { Console.WriteLine("[ERROR] auto-update: " + e); }

                    // run scheduled tasks
                    foreach (var x in KMP_TaskScheduler.scheduledTasks)
                    {
                        if (x.Time < DateTime.Now)
                        {
                            x.Task();
                            x.ran = true;
                        }
                    }
                    KMP_TaskScheduler.ClearAndAddTasks();

                    _nextLoop = _nextLoop.AddMilliseconds(Config.MSPT);
                    if (_nextLoop > DateTime.Now)
                        Thread.Sleep(_nextLoop - DateTime.Now); // don't overload server
                }
            }

            Console.WriteLine("Shutting down Main Thread");
            GamemodeManager.SafeCall(GamemodeManager.currentGamemode!.OnStop);

            // shutdown server
            NetworkManager.Exit();
        }

        private static System.Reflection.Assembly? CurrentDomain_AssemblyResolve(object? sender, ResolveEventArgs args)
        {
            var dll = new AssemblyName(args.Name).Name + ".dll";
            if (File.Exists(dll))
                return Assembly.LoadFile(Path.Combine(Directory.GetCurrentDirectory(), dll));
            return null;
        }

        static void Update()
        {
            NetworkManager.Update();
            TickManager.NextTick();
        }
    }
}
