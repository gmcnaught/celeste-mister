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
//   it had half of CPU0 for the room's first 0.6 s. On CPU1, below the driver's thread. PND_OFF_CPU0=0: left alone.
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
    static readonly bool off0 = Environment.GetEnvironmentVariable("PND_OFF_CPU0") != "0";

    // in the save's own thread, which ends with the save: nothing to put back
    static void Saving() { ulong own = 2; sched_setaffinity(0, (IntPtr)8, ref own); setpriority(0, 0, 0); }

    public static void Install()
    {
        if (off0)
            try { new Harmony("pinedra.save").Patch(AccessTools.Method(typeof(UserIO), "SaveThread"), prefix: new HarmonyMethod(typeof(Irq), nameof(Saving))); }
            catch (Exception e) { Console.WriteLine("Irq: the save's thread: " + e.Message); }
        if (Environment.GetEnvironmentVariable("PND_USB_IRQ") != "0")
            try
            {
                foreach (var line in File.ReadAllLines("/proc/interrupts"))
                    if (line.Contains("dwc2")) { var n = line.Split(':')[0].Trim(); path = "/proc/irq/" + n + "/smp_affinity"; break; }
                if (path == null || !File.Exists(path)) { Console.WriteLine("Irq: no USB interrupt found"); path = null; }
            }
            catch (Exception e) { Console.WriteLine("Irq: " + e.Message); path = null; }
        if (path == null && !isolate) return;
        var t = new Thread(Watch) { IsBackground = true, Name = "pnd_irq" }; t.Start();
    }

    static void Watch()
    {
        bool? was = null;
        if (off0) { ulong own = 2; sched_setaffinity(0, (IntPtr)8, ref own); }       // this thread's own work too
        while (true)
        {
            Thread.Sleep(250);
            var s = Engine.Scene;
            bool? level = s is Level ? true : s is Overworld ? false : (bool?)null;
            if (level == null || level == was) continue;
            was = level;
            if (path != null)
                try { File.WriteAllText(path, level.Value ? "2" : "1"); Console.WriteLine("Irq: USB interrupt on CPU" + (level.Value ? 1 : 0) + " (" + s.GetType().Name + ")"); }
                catch (Exception e) { Console.WriteLine("Irq: " + e.Message); path = null; }
            if (isolate) Others(level.Value ? 2UL : 3UL, s.GetType().Name);
        }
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
