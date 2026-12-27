// Loading.cs: the start's models and maps read by pointer instead of a BinaryReader call a number (GAME_LOADER's
// ObjModel.Create and BinaryPacker.FromBinary: 14 of the start's seconds on a MiSTer at 800 MHz with their garbage).
// The same objects as the game makes: compared on all maps and models (tests in the README). Part of the agent, as
// Textures.cs, which puts them in place; CEL_LOADING=0: the game's own.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Celeste;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

static unsafe class Loading
{
#if !COMPARE
    [System.Runtime.InteropServices.DllImport("libc.so.6")] static extern int sched_setaffinity(int thread, IntPtr size, ref uint mask);

    public static void Install()
    {
        if (Environment.GetEnvironmentVariable("CEL_LOADING") == "0") return;
        Jump.Put(typeof(ObjModel), "Create", typeof(Loading), nameof(Create));
        Jump.Put(typeof(BinaryPacker), "FromBinary", typeof(Loading), nameof(FromBinary));
    }

    // the calling thread on these CPUs (1 the first, 2 the second, 3 both)
    public static void On(uint cpus) { sched_setaffinity(0, (IntPtr)4, ref cpus); }

    // the maps are the loading's last part and wait for that preparation: the menus never start without the patches
    public static readonly System.Threading.ManualResetEvent Ready = new System.Threading.ManualResetEvent(false);
#endif

    // BinaryReader.ReadString: the length in 7-bit groups, then UTF-8
    static string Text(ref byte* p)
    {
        int n = 0, s = 0; byte b; do { b = *p++; n |= (b & 127) << s; s += 7; } while (b > 127);
        string t = n == 0 ? "" : Encoding.UTF8.GetString(p, n); p += n; return t;
    }
    static int Int(ref byte* p) { int v = p[0] | p[1] << 8 | p[2] << 16 | p[3] << 24; p += 4; return v; }
    static float Single(ref byte* p) { int v = Int(ref p); return *(float*)&v; }
    static short Short(ref byte* p) { short v = (short)(p[0] | p[1] << 8); p += 2; return v; }

    static readonly bool log = Environment.GetEnvironmentVariable("CEL_TEXLOG") == "1"; static double models, maps;
    static void Took(string what, string file, System.Diagnostics.Stopwatch w, ref double all) { double t = w.Elapsed.TotalMilliseconds; all += t; Console.Error.WriteLine("read " + what + " " + Path.GetFileName(file) + " " + t.ToString("0") + " ms, so far " + all.ToString("0")); }

    public static ObjModel Create(string filename)
    {
        var watch = log ? System.Diagnostics.Stopwatch.StartNew() : null;
        if (!File.Exists(filename + ".export")) throw new FileNotFoundException(filename + ".export");
        var m = new ObjModel(); byte[] file = File.ReadAllBytes(filename + ".export");
        fixed (byte* start = file)
        {
            byte* p = start, end = start + file.Length; int meshes = Int(ref p), total = 0;
            for (int pass = 0; pass < 2; pass++)            // the vertices counted first
            {
                p = start + 4; int at = 0, np = 0, nt = 0;
                VertexPositionTexture[] v = pass == 0 ? null : new VertexPositionTexture[total];
                var places = new List<IntPtr>(); var coords = new List<IntPtr>(); var firstP = new List<int>(); var firstT = new List<int>();
                for (int i = 0; i < meshes; i++)
                {
                    string name = Text(ref p); ObjModel.Mesh mesh = null;
                    if (pass == 1) { mesh = new ObjModel.Mesh(); mesh.Name = name; mesh.VertexStart = at; m.Meshes.Add(mesh); }
                    // an index counts through the lists of all meshes so far: each mesh's part of them stays in the file
                    int a = Int(ref p); places.Add((IntPtr)p); firstP.Add(np); np += a; p += 12L * a;
                    int b = Int(ref p); coords.Add((IntPtr)p); firstT.Add(nt); nt += b; p += 8L * b;
                    int c = Int(ref p); if (c < 0 || p + 8L * c > end) throw new InvalidDataException(filename);
                    if (pass == 0) { p += 8L * c; total += c; continue; }
                    for (int k = 0; k < c; k++)
                    {
                        int x = Int(ref p) - 1, y = Int(ref p) - 1; if ((uint)x >= (uint)np || (uint)y >= (uint)nt) throw new InvalidDataException(filename);
                        int f = i, g = i; while (firstP[f] > x) f--; while (firstT[g] > y) g--;
                        byte* q = (byte*)places[f] + 12 * (x - firstP[f]), r = (byte*)coords[g] + 8 * (y - firstT[g]);
                        v[at].Position.X = Single(ref q); v[at].Position.Y = Single(ref q); v[at].Position.Z = Single(ref q);
                        v[at].TextureCoordinate.X = Single(ref r); v[at].TextureCoordinate.Y = Single(ref r); at++;
                    }
                    mesh.VertexCount = c;
                }
                if (pass == 1) m.verts = v;
            }
        }
        if (log) Took("model", filename, watch, ref models);
        m.ResetVertexBuffer(); return m;
    }

    static readonly object yes = true, no = false; static readonly object[] ints = new object[1280];      // (-256 to 1023: the same box for each)
    static object Box(int v) { if (v < -256 || v > 1023) return v; return ints[v + 256] ?? (ints[v + 256] = v); }

    public static BinaryPacker.Element FromBinary(string filename)
    {
        var watch = log ? System.Diagnostics.Stopwatch.StartNew() : null;
#if !COMPARE
        Ready.WaitOne(30000);
#endif
        byte[] file = File.ReadAllBytes(filename); BinaryPacker.Element root;
        fixed (byte* start = file)
        {
            byte* p = start; Text(ref p); string package = Text(ref p); var names = new string[Short(ref p)];
            for (int i = 0; i < names.Length; i++) names[i] = Text(ref p);
            root = Element(ref p, names); root.Package = package;
            if (p > start + file.Length) throw new EndOfStreamException(filename);
        }
        if (log) Took("map", filename, watch, ref maps);
        return root;
    }

    static BinaryPacker.Element Element(ref byte* p, string[] names)
    {
        var e = new BinaryPacker.Element(); e.Name = names[Short(ref p)]; int n = *p++;
        if (n > 0) e.Attributes = new Dictionary<string, object>(n);
        for (int i = 0; i < n; i++)
        {
            string key = names[Short(ref p)]; object v = null;
            switch (*p++)
            {
                case 0: v = *p++ != 0 ? yes : no; break;
                case 1: v = Box(*p++); break;
                case 2: v = Box(Short(ref p)); break;
                case 3: v = Box(Int(ref p)); break;
                case 4: v = Single(ref p); break;
                case 5: v = names[Short(ref p)]; break;
                case 6: v = Text(ref p); break;
                case 7:                                         // runs: length, character
                    int c = Short(ref p), all = 0; byte* q = p; p += c; for (int k = 0; k < c; k += 2) all += q[k];
                    var t = new string('\0', all); fixed (char* o = t) { char* w = o; for (int k = 0; k < c; k += 2) { char x = (char)q[k + 1]; for (int r = q[k]; r > 0; r--) *w++ = x; } }
                    v = t; break;
            }
            e.Attributes.Add(key, v);
        }
        n = Short(ref p);
        if (n > 0) { e.Children = new List<BinaryPacker.Element>(n); for (int i = 0; i < n; i++) e.Children.Add(Element(ref p, names)); }
        return e;
    }
}
