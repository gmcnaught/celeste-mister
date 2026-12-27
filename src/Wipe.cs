// Wipe.cs: part 1073741824 of CEL_FAST, Farewell's screen wipe (StarfieldWipe: each death there, and its start). The game
// draws the wipe's 64 stars into a 1922 x 1082 target (Celeste.WipeTarget) every frame, clearing it first, and then shrinks
// that onto the view (320 x 180 on the MiSTer: a sixth); at the wipe's end the stars fill most of it, and each frame took 80
// to 120 ms, some 0.7 s of them a death.
//
// Here the stars are drawn into a target CEL_WIPEK times the view's size (by default 2: 640 x 360), with the same vertices
// and the same band, scaled, and shown a pixel up and left as the game's; CEL_WIPEK=0 draws the game's 1922 x 1082 as it
// does. Not the same pixels: the game's picture samples each view pixel between four of its texels a sixth of a pixel
// apart, near its middle; at 2 the four are half a pixel apart, the stars' edges a little softer. Farewell a-02, a death
// every 4 s (65 frames of wipe a death, 1083 ms at 60 a second): the game's 2743 ms a death, 431 of 455 frames over 20 ms;
// at 1 1094 ms, at 2 1097 ms (11 of 650 over 20 ms), at 3 1123 ms, at 6 (1920 x 1080) 2048 ms. CEL_WIPECHECK over 91
// frames: 0.94 % of the pixels differ at 2 (mean 0.63 of 255), 1.2 % at 1, 0.55 % at 3, 0.41 % at 4, rounding only at 6.
//
// CEL_WIPECHECK=1 draws, in every frame of a wipe, the game's target and one of each size of CEL_WIPEKS (1,2,3,4 by default),
// shrinks each onto a target of the view's size as the wipe does (what it takes from the picture), and counts the pixels that
// differ from the game's; the first three wipes' pictures at 30, 50, 70, 85 and 95 % in /tmp/wipe (PGM).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Celeste;
using Monocle;

public static unsafe partial class Fast
{
    static readonly float wipeK = float.Parse(Environment.GetEnvironmentVariable("CEL_WIPEK") ?? "2", CultureInfo.InvariantCulture);
    static readonly bool wipeCheck = Environment.GetEnvironmentVariable("CEL_WIPECHECK") == "1";
    static readonly float[] wipeKs = (Environment.GetEnvironmentVariable("CEL_WIPEKS") ?? "1,2,3,4").Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
    static readonly Dictionary<int, VirtualRenderTarget> wipeTargets = new Dictionary<int, VirtualRenderTarget>();

    static void InstallWipe()
    {
        if ((parts & 1073741824) == 0) return;
        Swap(typeof(StarfieldWipe), "BeforeRender", nameof(Wipe_BeforeRender), typeof(Scene));
        Swap(typeof(StarfieldWipe), "Render", nameof(Wipe_Render), typeof(Scene));
        if (!preparing) Console.Out.WriteLine("Fast: the starfield wipe at " + (wipeK > 0 ? wipeK + " times the view" : "1922 x 1082") + (wipeCheck ? ", checked against the game's" : ""));
    }

    static VirtualRenderTarget Wipe_Target(float k)
    {
        int w = Math.Max(1, (int)Math.Round(Engine.ViewWidth * k)), h = Math.Max(1, (int)Math.Round(Engine.ViewHeight * k)), key = w * 65536 + h;
        VirtualRenderTarget t;
        if (!wipeTargets.TryGetValue(key, out t) || t.IsDisposed) wipeTargets[key] = t = VirtualContent.CreateRenderTarget("pnd-wipe-" + w + "x" + h, w, h);
        return t;
    }

    // the 1920 x 1080 screen onto a target, a pixel up and left as the game's (its target's pixel x is shown at x - 1)
    static Matrix Wipe_Scale(VirtualRenderTarget t) { return Matrix.CreateTranslation(-1f, -1f, 0f) * Matrix.CreateScale(t.Width / 1920f, t.Height / 1080f, 1f); }

    // the game's BeforeRender after its SetRenderTarget, with m before its own matrices (Identity: the game's own calls)
    static void Wipe_Stars(StarfieldWipe w, Matrix m, bool game)
    {
        Engine.Graphics.GraphicsDevice.Clear(w.WipeIn ? Color.White : Color.Black);
        if (w.Percent > 0.8f)
        {
            float num = Calc.Map(w.Percent, 0.8f, 1f) * 1082f;
            if (game) Draw.SpriteBatch.Begin();
            else Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, m);
            Draw.Rect(-1f, (1080f - num) * 0.5f, 1922f, num, (!w.WipeIn) ? Color.White : Color.Black);
            Draw.SpriteBatch.End();
        }
        int index = 0;
        for (int i = 0; i < w.stars.Length; i++)
        {
            float xPosition = -500f + w.stars[i].X % 2920f;
            float yPosition = (float)((double)w.stars[i].Y + Math.Sin(w.stars[i].Sine) * (double)w.stars[i].SineDistance);
            float scale = (0.1f + w.stars[i].Scale * 0.9f) * 1080f * 0.8f * Ease.CubeIn(w.Percent);
            w.DrawStar(ref index, Matrix.CreateRotationZ(w.stars[i].Rotation) * Matrix.CreateScale(scale) * Matrix.CreateTranslation(xPosition, yPosition, 0f));
        }
        GFX.DrawVertices(game ? Matrix.Identity : m, w.verts, w.verts.Length);
    }

    static void Wipe_BeforeRender(StarfieldWipe w, Scene scene)
    {
        if (wipeCheck) Wipe_Check(w);
        w.hasDrawn = true;
        if (wipeK <= 0) { Engine.Graphics.GraphicsDevice.SetRenderTarget(global::Celeste.Celeste.WipeTarget); Wipe_Stars(w, Matrix.Identity, true); return; }
        VirtualRenderTarget t = Wipe_Target(wipeK);
        Engine.Graphics.GraphicsDevice.SetRenderTarget(t); Wipe_Stars(w, Wipe_Scale(t), false);
    }

    // the target onto the view, inside the wipe's SpriteBatch (ScreenMatrix): the game's at (-1, -1), one of ours over the screen
    static void Wipe_Put(VirtualRenderTarget t, bool game)
    {
        if (game) Draw.SpriteBatch.Draw((RenderTarget2D)global::Celeste.Celeste.WipeTarget, new Vector2(-1f, -1f), Color.White);
        else Draw.SpriteBatch.Draw((RenderTarget2D)t, Vector2.Zero, null, Color.White, 0f, Vector2.Zero, new Vector2(1920f / t.Width, 1080f / t.Height), SpriteEffects.None, 0f);
    }

    static void Wipe_Render(StarfieldWipe w, Scene scene)
    {
        Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, StarfieldWipe.SubtractBlendmode, SamplerState.LinearClamp, null, null, null, Engine.ScreenMatrix);
        if ((w.WipeIn && w.Percent <= 0.01f) || (!w.WipeIn && w.Percent >= 0.99f)) Draw.Rect(-1f, -1f, 1922f, 1082f, Color.White);
        else if (w.hasDrawn) Wipe_Put(wipeK <= 0 ? null : Wipe_Target(wipeK), wipeK <= 0);
        Draw.SpriteBatch.End();
    }

    // CEL_WIPECHECK
    static VirtualRenderTarget wipeMask; static Color[] wipeRef, wipeGot; static long[] wipeDiffer, wipeOver64, wipeOver128, wipeSum; static int[] wipeMax; static long wipePixels; static int wipeFrames;
    static StarfieldWipe wipeLast; static int wipeNumber, wipeNextShot; static readonly float[] wipeShots = { 0.3f, 0.5f, 0.7f, 0.85f, 0.95f };

    // what the wipe takes from the picture: the target shrunk onto the view as the wipe does, added to black
    static void Wipe_Mask(VirtualRenderTarget t, bool game, Color[] into)
    {
        GraphicsDevice gd = Engine.Graphics.GraphicsDevice;
        gd.SetRenderTarget(wipeMask); gd.Clear(Color.Transparent);
        Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, Engine.ScreenMatrix);
        Wipe_Put(t, game);
        Draw.SpriteBatch.End();
        ((RenderTarget2D)wipeMask).GetData(into);
    }

    static void Wipe_Shot(string name, Color[] p)
    {
        Directory.CreateDirectory("/tmp/wipe");
        int w = wipeMask.Width, h = wipeMask.Height; byte[] head = System.Text.Encoding.ASCII.GetBytes("P5\n" + w + " " + h + "\n255\n"), all = new byte[head.Length + w * h];
        Array.Copy(head, all, head.Length); for (int i = 0; i < w * h; i++) all[head.Length + i] = p[i].R;
        File.WriteAllBytes("/tmp/wipe/" + name + ".pgm", all);
    }

    static void Wipe_Check(StarfieldWipe w)
    {
        if ((w.WipeIn && w.Percent <= 0.01f) || (!w.WipeIn && w.Percent >= 0.99f)) return;
        GraphicsDevice gd = Engine.Graphics.GraphicsDevice; int vw = Engine.ViewWidth, vh = Engine.ViewHeight;
        if (wipeMask == null || wipeMask.IsDisposed || wipeMask.Width != vw || wipeMask.Height != vh)
        {
            wipeMask?.Dispose(); wipeMask = VirtualContent.CreateRenderTarget("pnd-wipe-mask", vw, vh); wipeRef = new Color[vw * vh]; wipeGot = new Color[vw * vh];
            int n = wipeKs.Length; wipeDiffer = new long[n]; wipeOver64 = new long[n]; wipeOver128 = new long[n]; wipeSum = new long[n]; wipeMax = new int[n];
        }
        if (w != wipeLast) { wipeLast = w; wipeNumber++; wipeNextShot = 0; }
        string shot = null;
        if (wipeNumber <= 3 && wipeNextShot < wipeShots.Length && w.Percent >= wipeShots[wipeNextShot])
        {
            shot = "w" + wipeNumber + (w.WipeIn ? "-in-" : "-out-") + (int)Math.Round(wipeShots[wipeNextShot] * 100);
            while (wipeNextShot < wipeShots.Length && w.Percent >= wipeShots[wipeNextShot]) wipeNextShot++;
        }
        gd.SetRenderTarget(global::Celeste.Celeste.WipeTarget); Wipe_Stars(w, Matrix.Identity, true);
        Wipe_Mask(null, true, wipeRef);
        if (shot != null) Wipe_Shot(shot + "-game", wipeRef);
        for (int j = 0; j < wipeKs.Length; j++)
        {
            VirtualRenderTarget t = Wipe_Target(wipeKs[j]);
            gd.SetRenderTarget(t); Wipe_Stars(w, Wipe_Scale(t), false);
            Wipe_Mask(t, false, wipeGot);
            if (shot != null) Wipe_Shot(shot + "-k" + wipeKs[j].ToString(CultureInfo.InvariantCulture), wipeGot);
            for (int i = 0; i < wipeRef.Length; i++)
            {
                Color a = wipeRef[i], b = wipeGot[i];
                int d = Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)), Math.Max(Math.Abs(a.B - b.B), Math.Abs(a.A - b.A)));
                if (d == 0) continue;
                wipeDiffer[j]++; wipeSum[j] += d; if (d > 64) wipeOver64[j]++; if (d >= 128) wipeOver128[j]++; if (d > wipeMax[j]) wipeMax[j] = d;
            }
        }
        wipePixels += wipeRef.Length; wipeFrames++;
        if (wipeFrames % 60 == 0 || shot != null)
        {
            var sb = new System.Text.StringBuilder("wipe check: " + wipeFrames + " frames of " + wipeNumber + " wipes, " + wipePixels + " pixels" + (shot != null ? " (" + shot + ")" : ""));
            for (int j = 0; j < wipeKs.Length; j++)
            {
                VirtualRenderTarget t = Wipe_Target(wipeKs[j]);
                sb.Append("; k " + wipeKs[j].ToString(CultureInfo.InvariantCulture) + " (" + t.Width + "x" + t.Height + "): differ " + wipeDiffer[j] + " (" + (100.0 * wipeDiffer[j] / wipePixels).ToString("0.000") + " %), by more than 64 " + wipeOver64[j] + ", by 128 or more " + wipeOver128[j] + ", mean difference " + ((double)wipeSum[j] / wipePixels).ToString("0.000") + ", most " + wipeMax[j]);
            }
            Console.Out.WriteLine(sb.ToString());
        }
    }
}
