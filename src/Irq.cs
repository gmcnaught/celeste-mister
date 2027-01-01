// Irq.cs: the CPUs by what limits the frame. In a level the game's own thread (CPU0) limits it, on the overworld
// (title, chapter select) the driver's thread (CPU1). Measured on a MiSTer at 320x240:
// - The USB controller (dwc2) interrupts about 9,000 times a second, all on CPU0 unless told otherwise. On CPU1 in
//   the levels: 10/j-19 18.5 ms instead of 21.0, 6/00 16.0 instead of 18.2; on the overworld CPU0 is better (69 ms
//   instead of 80). PND_USB_IRQ=0: left alone.
// - The other programs (daemons, shells: all but MiSTer's main program, which the start script keeps on CPU1, and the
//   game) on CPU1 in the levels, as Maldita Castilla's launcher does: 10/j-19 16.2 ms instead of 17.2, 6/00 13.7
//   instead of 14.2, the game's thread preempted a fifth less; on the overworld they cost the driver's thread (chapter
//   select 56.6 ms instead of 49.8), so there they get both CPUs. PND_CPU_ISOLATE=1 (the start script's default).
// - The game's thread that writes the save file (at a checkpoint) starts on CPU0 with the game's own priority: at 10/j-16's
//   it had half of CPU0 for the room's first 0.6 s. On CPU1, below the driver's thread. PND_OFF_CPU0: a sum of 1 this, 2 the next; 3 both, 0 none.
//   Only in play: a save the game waits for (a chapter's end, the options closed, the menus) is left as the game starts it.
// - The first save of a start: its code runs for the first time, in the game's thread (writing the XML) and in the save's
//   own (reading it back), which took 2.0 to 2.5 s on CPU1, without the pause menu until it ends. So once before, into memory
//   only, while the first level loads. CEL_SAVE_FIRST=0: without.
// - FMOD Studio's threads: FMOD makes them real-time, and one works 14 to 20 ms at a time, up to several times a second, on
//   CPU0: the game's frame waits for it. In the levels they are on CPU1, not real-time and below the driver's thread: frames
//   over 20 ms in play 10/j-16 3 % instead of 12, 7/d-11 14 instead of 26, 3B/08 2.7 instead of 6. Not in chapter 6, whose
//   rooms wait for the driver's thread more than for the game's: 6/b-02b 37 % instead of 22 with it.
// The start script puts back what was there when the game ends (run.sh).
using System; using System.Collections.Generic; using System.IO; using System.Runtime.InteropServices;
using System.Threading; using HarmonyLib; using Monocle; using Celeste;

public static class Irq
{
    static string path;
    static bool isolate = Environment.GetEnvironmentVariable("PND_CPU_ISOLATE") == "1";
    [DllImport("libc", SetLastError = true)] static extern int sched_setaffinity(int pid, IntPtr size, ref ulong mask);
    [DllImport("libc")] static extern int getpid();
    [DllImport("libc")] static extern int setpriority(int which, int who, int nice);
    [DllImport("libc")] static extern int sched_getscheduler(int tid);
    [DllImport("libc")] static extern int sched_getparam(int tid, ref int priority);
    [DllImport("libc")] static extern int sched_setscheduler(int tid, int policy, ref int priority);
    static readonly int off0 = int.Parse(Environment.GetEnvironmentVariable("PND_OFF_CPU0") ?? "3");

    // in the save's own thread, which ends with the save: nothing to put back
    static void Saving() { var l = Engine.Scene as Level; if (l == null || l.Paused) return; ulong own = 2; sched_setaffinity(0, (IntPtr)8, ref own); setpriority(0, 0, 0); }

    // the first save's code, run while the first level loads (LevelLoader's thread has the first CPU with the game's own)
    static int first;
    static void Loading() { if (Interlocked.Exchange(ref first, 1) == 0) new Thread(First) { IsBackground = true, Name = "pnd_save" }.Start(); }
    static void First()
    {
        ulong own = 2; sched_setaffinity(0, (IntPtr)8, ref own); var w = System.Diagnostics.Stopwatch.StartNew();
        // with the session, which the loader puts into the save at about its middle
        while ((SaveData.Instance == null || SaveData.Instance.CurrentSession == null) && w.ElapsedMilliseconds < 10000) Thread.Sleep(10);
        long from = w.ElapsedMilliseconds;
        try { Twice(SaveData.Instance); Twice(Settings.Instance); Console.WriteLine("Irq: the first save's code run in " + (w.ElapsedMilliseconds - from) + " ms"); }
        catch (Exception e) { Console.WriteLine("Irq: the first save's code: " + e.Message); }       // the level changed it meanwhile: the save itself is not touched
    }
    static void Twice<T>(T what) where T : class { if (what != null) using (var m = new MemoryStream(UserIO.Serialize(what))) new System.Xml.Serialization.XmlSerializer(typeof(T)).Deserialize(m); }

    public static void Install()
    {
        if ((off0 & 1) != 0)
            try { new Harmony("pinedra.save").Patch(AccessTools.Method(typeof(UserIO), "SaveThread"), prefix: new HarmonyMethod(typeof(Irq), nameof(Saving))); }
            catch (Exception e) { Console.WriteLine("Irq: the save's thread: " + e.Message); }
        if (Environment.GetEnvironmentVariable("CEL_SAVE_FIRST") != "0")
            try { new Harmony("pinedra.savefirst").Patch(AccessTools.Method(typeof(LevelLoader), "LoadingThread"), prefix: new HarmonyMethod(typeof(Irq), nameof(Loading))); }
            catch (Exception e) { Console.WriteLine("Irq: the first save: " + e.Message); }
        if (Environment.GetEnvironmentVariable("PND_USB_IRQ") != "0")
            try
            {
                foreach (var line in File.ReadAllLines("/proc/interrupts"))
                    if (line.Contains("dwc2")) { var n = line.Split(':')[0].Trim(); path = "/proc/irq/" + n + "/smp_affinity"; break; }
                if (path == null || !File.Exists(path)) { Console.WriteLine("Irq: no USB interrupt found"); path = null; }
            }
            catch (Exception e) { Console.WriteLine("Irq: " + e.Message); path = null; }
        if (path == null && !isolate && (off0 & 2) == 0) return;
        var t = new Thread(Watch) { IsBackground = true, Name = "pnd_irq" }; t.Start();
    }

    static void Watch()
    {
        bool? was = null; bool away = false;
        if ((off0 & 1) != 0) { ulong own = 2; sched_setaffinity(0, (IntPtr)8, ref own); }       // this thread's own work too
        while (true)
        {
            Thread.Sleep(250);
            var s = Engine.Scene;
            bool? level = s is Level ? true : s is Overworld ? false : (bool?)null;
            if ((off0 & 2) != 0 && level != null)
            {
                var l = s as Level; bool now = l != null && l.Session != null && l.Session.Area.ID != 6;
                if (now != away) { away = now; Sound(now); }
            }
            if (level == null || level == was) continue;
            was = level;
            if (path != null)
                try { File.WriteAllText(path, level.Value ? "2" : "1"); Console.WriteLine("Irq: USB interrupt on CPU" + (level.Value ? 1 : 0) + " (" + s.GetType().Name + ")"); }
                catch (Exception e) { Console.WriteLine("Irq: " + e.Message); path = null; }
            if (isolate) Others(level.Value ? 2UL : 3UL, s.GetType().Name);
        }
    }

    // FMOD's threads: those started by the game's loader, whose name they have; the loader itself has ended by the first level.
    // (Real-time as FMOD makes them, SCHED_FIFO 85 to 95, they heed no nice value and stop whatever else runs on their CPU)
    static readonly Dictionary<int, int[]> had = new Dictionary<int, int[]>();
    static void Sound(bool away)
    {
        int n = 0;
        foreach (var t in Directory.GetDirectories("/proc/self/task"))
            try
            {
                int tid, prio = 0, none = 0; if (File.ReadAllText(t + "/comm").Trim() != "GAME_LOADER" || !int.TryParse(Path.GetFileName(t), out tid)) continue;
                int[] h; if (!had.TryGetValue(tid, out h)) { int policy = sched_getscheduler(tid); sched_getparam(tid, ref prio); had[tid] = h = new[] { policy, prio }; }
                ulong m = away ? 2UL : 1UL; bool ok = sched_setaffinity(tid, (IntPtr)8, ref m) == 0; prio = h[1];
                ok &= (away ? sched_setscheduler(tid, 0, ref none) : sched_setscheduler(tid, h[0], ref prio)) == 0;
                ok &= setpriority(0, tid, away ? 0 : -10) == 0; if (ok) n++;
            }
            catch (Exception) { }       // a thread that ended meanwhile
        Console.WriteLine("Irq: " + n + " of FMOD's threads " + (away ? "on CPU1" : "as FMOD has them"));
    }

    // every thread of every program but the game and MiSTer's main program (the kernel's threads have no command line)
    static void Others(ulong mask, string scene)
    {
        int me = getpid(), n = 0;
        foreach (var d in Directory.GetDirectories("/proc"))
        {
            int pid;
            if (!int.TryParse(Path.GetFileName(d), out pid) || pid == me) continue;
            try
            {
                if (File.ReadAllBytes(d + "/cmdline").Length == 0 || File.ReadAllText(d + "/comm").Trim() == "MiSTer") continue;
                foreach (var t in Directory.GetDirectories(d + "/task"))
                {
                    int tid; ulong m = mask;
                    if (int.TryParse(Path.GetFileName(t), out tid) && sched_setaffinity(tid, (IntPtr)8, ref m) == 0) n++;
                }
            }
            catch (Exception) { }       // a program that ended meanwhile
        }
        Console.WriteLine("Irq: " + n + " threads of other programs on " + (mask == 2 ? "CPU1" : "both CPUs") + " (" + scene + ")");
    }
}
