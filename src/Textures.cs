// Textures.cs: the game's textures at their first use. The game reads and decodes every atlas before its first picture
// (Celeste.LoadContent: 1,000 files, 330 MB, 27 of the 40 s until that picture on a MiSTer at 800 MHz, half of it
// waiting for the SD card), and most menus and levels show a few of them. Here VirtualTexture.Reload only names the
// file to our FNA3D (PND_TextureFile), which gets the pixels when the texture is first drawn, from the cache prepare.sh
// wrote (celtex, pndtex.h; run.sh's CEL_TEXTURES) or, without it, from the file. The same pixels as before.
//
// It has to be in place before Celeste.LoadContent, long before CelestePatches (and Harmony) can be loaded: part of the
// agent, a jump written over the compiled Reload. CEL_LAZY=0: the game's own.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

static class Textures
{
    [DllImport("libFNA3D.so.0")] static extern int PND_TextureFile(string path, out int w, out int h);
    [DllImport("libFNA3D.so.0")] static extern void PND_TextureWarm(int on);

    public static void Install()
    {
        if (Environment.GetEnvironmentVariable("CEL_LAZY") == "0") return;
        Jump.Put(typeof(VirtualTexture), "Reload", typeof(Textures), nameof(Reload));
    }

    // from now on the pictures' spare time gets the menus' waiting textures (FNA3D, PT_Warm)
    public static void Warm(bool on) { if (Environment.GetEnvironmentVariable("CEL_LAZY") != "0" && Environment.GetEnvironmentVariable("CEL_WARM") != "0") PND_TextureWarm(on ? 1 : 0); }

    static unsafe void Reload(VirtualTexture v)
    {
        v.Unload(); GraphicsDevice g = Engine.Graphics.GraphicsDevice; int w, h;
        if (string.IsNullOrEmpty(v.Path))
        {
            v.Texture = new Texture2D(g, v.Width, v.Height); var all = new Color[v.Width * v.Height]; Color c = v.color;
            for (int i = 0; i < all.Length; i++) all[i] = c;
            v.Texture.SetData(all); return;
        }
        string file = Path.Combine(Engine.ContentDirectory, v.Path), kind = Path.GetExtension(v.Path);
        if (kind == ".data")
        {
            if (PND_TextureFile(file, out w, out h) == 0) throw new FileNotFoundException("no texture " + file);
            v.Texture = new Texture2D(g, w, h);
        }
        else if (kind == ".xnb") v.Texture = Engine.Instance.Content.Load<Texture2D>(v.Path.Replace(".xnb", ""));
        else
        {
            using (FileStream s = File.OpenRead(file)) v.Texture = Texture2D.FromStream(g, s);
            if (kind == ".png")                                             // premultiplied, as the game does it
            {
                var all = new Color[v.Texture.Width * v.Texture.Height]; v.Texture.GetData(all, 0, all.Length);
                fixed (Color* q = all)
                    for (int i = 0; i < all.Length; i++) { float a = q[i].A / 255f; q[i].R = (byte)(q[i].R * a); q[i].G = (byte)(q[i].G * a); q[i].B = (byte)(q[i].B * a); }
                v.Texture.SetData(all, 0, all.Length);
            }
        }
        v.Width = v.Texture.Width; v.Height = v.Texture.Height;
    }
}

// a method of ours in place of one of the game's, before Harmony can be loaded: a jump over its compiled code
static unsafe class Jump
{
    [DllImport("libc.so.6", EntryPoint = "syscall")] static extern int CacheFlush(int nr, IntPtr start, IntPtr end, int flags);
    [DllImport("libc.so.6")] static extern int mprotect(IntPtr at, IntPtr size, int prot);

    public static void Put(Type game, string name, Type ours, string with)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        if (IntPtr.Size != 4) throw new PlatformNotSupportedException();
        RuntimeMethodHandle from = game.GetMethod(name, any).MethodHandle, to = ours.GetMethod(with, any).MethodHandle;
        RuntimeHelpers.PrepareMethod(from); RuntimeHelpers.PrepareMethod(to);
        uint* p = (uint*)from.GetFunctionPointer(); uint t = (uint)to.GetFunctionPointer();
        // (code compiled ahead lies in a file's read-only pages; the jump may reach into a second one)
        IntPtr page = (IntPtr)((uint)p & ~4095u);
        if (mprotect(page, (IntPtr)8192, 7) != 0 && mprotect(page, (IntPtr)4096, 7) != 0) throw new Exception(name + "'s code cannot be written");
        p[1] = t; p[0] = 0xe51ff004;                                    // ldr pc, [pc, #-4]
        CacheFlush(0xf0002, (IntPtr)p, (IntPtr)(p + 2), 0);
    }
}
