// Bord.cs: part 1 of CEL_FAST2, the black outlines of crystal spinners (CrystalStaticSpinner.Border). Each spinner has an
// entity of its own for its outline, which draws each of the spinner's sprites and its filler's four times in black, a
// pixel up, down, left and right, while the spinner is visible; in 6B b-01 (397 spinners) 1,525 sprites a frame, 2.1 ms of
// the game's thread to draw and most of the 4 ms the level then takes to hand its sprites to the driver (the water's
// GameplayRenderer.End, which the profile counted as the water's).
//
// Here the outlines are drawn into a target the size of the room (and 48 pixels around it), each when its spinner first
// becomes visible, and the level gets the part of that target in view, once, in place of the first outline; the others
// draw nothing. The target keeps an outline whose spinner is no longer visible until it would reach the view, and is then
// drawn again with the visible ones only. Spinners attached to something that moves (attachToSolid) are drawn as before.
// The same picture: the outlines are black, their sprites' alpha is 0 or 1 (CEL_BORDCHECK), so drawing them over one
// another in any order, and onto a target first, gives the same pixels; and nothing else is drawn among them (they are all
// at depth -8498; when anything visible is, or the level is in a transition, they are drawn one by one, as before).
//
// CEL_BORDCHECK=1: every 30th frame drawn so, the outlines as the game draws them and as drawn here, onto two colours, read
// back and compared; every 600 frames the counts, and why frames were drawn one by one.
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Celeste;
using Monocle;

public static unsafe partial class Fast
{
    // CEL_FAST2: a sum of 1 the spinners' outlines, 2 things out of view, 4 the lightnings' edges out of view, 8 dust that stands still and whether dust is in view (Idle.cs, Dust.cs), 16 where the tentacles are, 32 their arms' sines from the table, 64 they, 128 the water and 256 the lightnings' lines in the level's batch of sprites (Tent.cs, Fast.cs, Idle.cs); -1 all
    static readonly int parts2 = int.Parse(Environment.GetEnvironmentVariable("CEL_FAST2") ?? "-1");
    static readonly bool bordCheck = Environment.GetEnvironmentVariable("CEL_BORDCHECK") == "1";
    static bool bordOn;

    static void InstallBorders()
    {
        if ((parts2 & 1) == 0) return;
        Swap(typeof(CrystalStaticSpinner.Border), "Render", nameof(Bord_Render));
        bordOn = true;
    }

    struct BordItem { public Entity e; public double depth; public float x0, y0, x1, y1; }
    static VirtualRenderTarget bordRT; static Level bordLevel; static Rectangle bordArea;
    static List<BordItem> bordIn = new List<BordItem>(), bordNext = new List<BordItem>(), bordGone = new List<BordItem>();
    static readonly List<CrystalStaticSpinner.Border> bordAgain = new List<CrystalStaticSpinner.Border>(); static long bordCleared, bordRedrawn;
    static readonly List<CrystalStaticSpinner.Border> bordWant = new List<CrystalStaticSpinner.Border>(), bordRun = new List<CrystalStaticSpinner.Border>(), bordNew = new List<CrystalStaticSpinner.Border>();
    static bool bordActive; static ulong bordStamp = ulong.MaxValue, bordDrawnAt = ulong.MaxValue - 1; static int bordViewX, bordViewY, bordViewW, bordViewH;
    static long bordFrames, bordDrawn, bordAdds, bordRebuilds, bordGap, bordTransition, bordFew, bordSize, bordOutside, bordChecks, bordPixels, bordDiffer;

    // the game's Border.Render
    static void Bord_Game(CrystalStaticSpinner.Border b)
    {
        if (b.drawing[0].Visible) { Bord_Draw(b.drawing[0]); Bord_Draw(b.drawing[1]); }
    }
    static void Bord_Draw(Entity entity)
    {
        if (entity == null) return;
        foreach (Component component in entity.Components)
        {
            if (component is Image { Color: var color, Position: var position } image)
            {
                image.Color = Color.Black;
                image.Position = position + new Vector2(0f, -1f); image.Render();
                image.Position = position + new Vector2(0f, 1f); image.Render();
                image.Position = position + new Vector2(-1f, 0f); image.Render();
                image.Position = position + new Vector2(1f, 0f); image.Render();
                image.Color = color; image.Position = position;
            }
        }
    }

    // where an outline can draw: each sprite's corners as Fast's Tex places them (the part ClipRect, from DrawOffset - Origin,
    // scaled, turned around the position), a pixel more each way for the offsets and one for the rounding
    static void Bord_Box(Entity entity, ref BordItem it)
    {
        if (entity == null) return;
        foreach (Component component in entity.Components)
        {
            Image image = component as Image; if (image == null || image.Texture == null) continue;
            MTexture t = image.Texture; Rectangle r = t.ClipRect;
            float dx = (t.DrawOffset.X - image.Origin.X) * image.Scale.X, dy = (t.DrawOffset.Y - image.Origin.Y) * image.Scale.Y, w = r.Width * image.Scale.X, h = r.Height * image.Scale.Y;
            float c = (float)Math.Cos(image.Rotation), sn = (float)Math.Sin(image.Rotation);
            Vector2 p = entity.Position + image.Position;
            for (int k = 0; k < 4; k++)
            {
                float x = dx + ((k & 1) != 0 ? w : 0f), y = dy + ((k & 2) != 0 ? h : 0f);
                float px = p.X + x * c - y * sn, py = p.Y + x * sn + y * c;
                it.x0 = Math.Min(it.x0, px - 2f); it.x1 = Math.Max(it.x1, px + 2f); it.y0 = Math.Min(it.y0, py - 2f); it.y1 = Math.Max(it.y1, py + 2f);
            }
        }
    }
    static bool Bord_Meet(ref BordItem a, ref BordItem b) { return !(a.x1 < b.x0 || a.x0 > b.x1 || a.y1 < b.y0 || a.y0 > b.y1); }
    static BordItem Bord_Item(CrystalStaticSpinner.Border b)
    {
        var it = new BordItem { e = b, depth = b.actualDepth, x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue };
        Bord_Box(b.drawing[0], ref it); Bord_Box(b.drawing[1], ref it); return it;
    }
    static bool Bord_InView(ref BordItem it) { return !(it.x1 < bordViewX - 2 || it.x0 > bordViewX + bordViewW + 2 || it.y1 < bordViewY - 2 || it.y0 > bordViewY + bordViewH + 2); }

    static void Bord_Into(List<CrystalStaticSpinner.Border> list, bool clear)
    {
        GraphicsDevice gd = Engine.Instance.GraphicsDevice;
        gd.SetRenderTarget(bordRT); if (clear) gd.Clear(Color.Transparent);
        Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointWrap, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.CreateTranslation(-bordArea.X, -bordArea.Y, 0f));
        for (int i = 0; i < list.Count; i++) Bord_Game(list[i]);
        Draw.SpriteBatch.End();
    }

    // Level.BeforeRender (CelestePatches): the outlines the level will draw, the target brought up to date
    internal static void Bord_Prepare(Level level)
    {
        bordActive = false; if (!bordOn) return;
        bordStamp = Engine.FrameCounter; bordFrames++;
        Camera cam = level.Camera;
        if (level.Transitioning || cam.Zoom != 1f || cam.Angle != 0f) { bordTransition++; return; }
        List<Entity> l = level.Entities.entities; int first = -1, gapAt = -1; bool gap = false;
        bordWant.Clear(); bordRun.Clear();
        for (int i = 0; i < l.Count; i++)
        {
            Entity e = l[i];
            var b = e as CrystalStaticSpinner.Border;
            if (b == null) { if (first >= 0 && e.Visible) gapAt = i; continue; }
            if (!b.Visible) continue;
            if (first < 0) first = i; else if (gapAt > first) gap = true;
            bordRun.Add(b);
            var sp = b.drawing[0] as CrystalStaticSpinner;
            if (sp != null && !sp.AttachToSolid && sp.Visible) bordWant.Add(b);
        }
        if (gap) { bordGap++; return; }
        if (bordWant.Count < 8) { bordFew++; return; }
        Rectangle area = level.Bounds; area.Inflate(48, 48);
        if (area.Width > 4096 || area.Height > 4096) { bordSize++; return; }
        bordViewX = (int)Math.Floor(cam.Position.X); bordViewY = (int)Math.Floor(cam.Position.Y); bordViewW = GameplayBuffers.Gameplay.Width; bordViewH = GameplayBuffers.Gameplay.Height;
        if (bordViewX < area.X || bordViewY < area.Y || bordViewX + bordViewW > area.Right || bordViewY + bordViewH > area.Bottom) { bordOutside++; return; }
        bool rebuild = false;
        if (bordRT == null || bordRT.IsDisposed || bordRT.Width != area.Width || bordRT.Height != area.Height)
        {
            bordRT?.Dispose(); bordRT = VirtualContent.CreateRenderTarget("pnd-borders", area.Width, area.Height); rebuild = true;
        }
        if (bordLevel != level || bordArea != area) { bordLevel = level; bordArea = area; rebuild = true; }
        // what the target has against what is wanted, both in the entities' order (actualDepth from high to low)
        bordNext.Clear(); bordNew.Clear();
        int a = 0, w = 0;
        while (!rebuild && (a < bordIn.Count || w < bordWant.Count))
        {
            if (w < bordWant.Count && (a >= bordIn.Count || bordWant[w].actualDepth > bordIn[a].depth)) { bordNew.Add(bordWant[w]); bordNext.Add(Bord_Item(bordWant[w])); w++; }
            else if (a < bordIn.Count && (w >= bordWant.Count || bordIn[a].depth > bordWant[w].actualDepth)) { BordItem it = bordIn[a++]; if (Bord_InView(ref it)) bordGone.Add(it); else bordNext.Add(it); }
            else if (bordIn[a].e == bordWant[w]) { bordNext.Add(bordIn[a]); a++; w++; }
            else { BordItem it = bordIn[a++]; if (Bord_InView(ref it)) bordGone.Add(it); else bordNext.Add(it); }
        }
        // outlines no longer wanted that would show: their boxes cleared, and the wanted outlines that reach those drawn again
        if (!rebuild && bordGone.Count > 0)
        {
            if (bordGone.Count * 4 > bordWant.Count) rebuild = true;
            else
            {
                bordAgain.Clear(); int kept = 0;
                for (int i = 0; i < bordNext.Count; i++)
                {
                    BordItem it = bordNext[i]; bool meets = false;
                    for (int g = 0; g < bordGone.Count && !meets; g++) { BordItem q = bordGone[g]; meets = Bord_Meet(ref it, ref q); }
                    if (meets)
                    {
                        var b = (CrystalStaticSpinner.Border)it.e; var sp = b.drawing[0] as CrystalStaticSpinner;
                        if (sp == null || !sp.Visible || !b.Visible || b.Scene != level || sp.AttachToSolid) continue;     // not wanted: partly cleared, out of the list
                        bordAgain.Add(b);
                    }
                    bordNext[kept++] = it;
                }
                bordNext.RemoveRange(kept, bordNext.Count - kept);
                GraphicsDevice gd = Engine.Instance.GraphicsDevice; gd.SetRenderTarget(bordRT);
                Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, Matrix.CreateTranslation(-bordArea.X, -bordArea.Y, 0f));
                for (int g = 0; g < bordGone.Count; g++)
                {
                    BordItem q = bordGone[g]; float x0 = (float)Math.Floor(q.x0), y0 = (float)Math.Floor(q.y0);
                    Draw.Rect(x0, y0, (float)Math.Ceiling(q.x1) - x0, (float)Math.Ceiling(q.y1) - y0, Color.Transparent);
                }
                Draw.SpriteBatch.End();
                bordCleared += bordGone.Count; bordRedrawn += bordAgain.Count;
                Bord_Into(bordAgain, false);
            }
            bordGone.Clear();
        }
        if (rebuild)
        {
            bordGone.Clear();
            bordRebuilds++; bordNext.Clear(); for (int i = 0; i < bordWant.Count; i++) bordNext.Add(Bord_Item(bordWant[i]));
            Bord_Into(bordWant, true);
        }
        else if (bordNew.Count > 0) { bordAdds += bordNew.Count; Bord_Into(bordNew, false); }
        var swap = bordIn; bordIn = bordNext; bordNext = swap;
        bordActive = true; bordDrawn++; bordDrawnAt = ulong.MaxValue - 1;
        if (bordCheck && bordDrawn % 30 == 0) Bord_Check(level);
        if (bordFrames % 600 == 0)
            Console.Out.WriteLine("borders: " + bordFrames + " frames, drawn from the target " + bordDrawn + " (rebuilt " + bordRebuilds + ", outlines added " + bordAdds + ", cleared " + bordCleared + " and drawn again " + bordRedrawn + ", " + bordIn.Count + " in it now; this frame " + bordRun.Count + " outlines, " + bordWant.Count + " wanted, " + Bord_Attached() + " attached and visible, camera " + level.Camera.Position + "); one by one: transition " + bordTransition + ", something among them " + bordGap + ", fewer than 8 " + bordFew + ", room too large " + bordSize + ", view outside " + bordOutside + (bordCheck ? "; checked " + bordChecks + " frames, " + bordPixels + " pixels, " + bordDiffer + " differ" : ""));
    }

    static int Bord_Attached() { int n = 0; foreach (var b in bordRun) { var sp = b.drawing[0] as CrystalStaticSpinner; if (sp != null && sp.AttachToSolid && sp.Visible) n++; } return n; }
    static void Bord_Render(CrystalStaticSpinner.Border b)
    {
        if (!bordActive || bordStamp != Engine.FrameCounter) { Bord_Game(b); return; }
        var sp = b.drawing[0] as CrystalStaticSpinner;
        if (sp == null || sp.AttachToSolid) { Bord_Game(b); return; }
        if (bordDrawnAt == bordStamp) return;
        bordDrawnAt = bordStamp;
        Draw.SpriteBatch.Draw((RenderTarget2D)bordRT, new Vector2(bordViewX, bordViewY), new Rectangle(bordViewX - bordArea.X, bordViewY - bordArea.Y, bordViewW, bordViewH), Color.White);
    }

    // CEL_BORDCHECK
    static VirtualRenderTarget bordA, bordB; static Color[] bordPa, bordPb;
    static void Bord_Check(Level level)
    {
        GraphicsDevice gd = Engine.Instance.GraphicsDevice; int w = GameplayBuffers.Gameplay.Width, h = GameplayBuffers.Gameplay.Height;
        if (bordA == null || bordA.IsDisposed || bordA.Width != w || bordA.Height != h) { bordA = VirtualContent.CreateRenderTarget("pnd-bord-a", w, h); bordB = VirtualContent.CreateRenderTarget("pnd-bord-b", w, h); bordPa = new Color[w * h]; bordPb = new Color[w * h]; }
        Matrix m = level.Camera.Matrix;
        foreach (Color under in new[] { new Color(128, 128, 128, 255), new Color(37, 201, 90, 255) })
        {
            gd.SetRenderTarget(bordA); gd.Clear(under);
            Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointWrap, DepthStencilState.None, RasterizerState.CullNone, null, m);
            for (int i = 0; i < bordRun.Count; i++) Bord_Game(bordRun[i]);
            Draw.SpriteBatch.End();
            gd.SetRenderTarget(bordB); gd.Clear(under);
            Draw.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointWrap, DepthStencilState.None, RasterizerState.CullNone, null, m);
            bordDrawnAt = ulong.MaxValue - 1; for (int i = 0; i < bordRun.Count; i++) Bord_Render(bordRun[i]); bordDrawnAt = ulong.MaxValue - 1;
            Draw.SpriteBatch.End();
            ((RenderTarget2D)bordA).GetData(bordPa); ((RenderTarget2D)bordB).GetData(bordPb);
            for (int i = 0; i < bordPa.Length; i++) if (bordPa[i] != bordPb[i]) bordDiffer++;
            bordPixels += bordPa.Length;
        }
        bordChecks++;
    }
}
