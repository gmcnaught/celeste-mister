// Lava.cs: part int.MinValue (bit 31) of CEL_FAST, the lava of Core (LavaRect: FireBarrier's, RisingLava's, SandwichLava's).
// The game writes, in every frame the lava moves, the vertices of its whole outline (three quads every 4 pixels of each edge,
// each with two waves of Math.Sin) and draws all of them, on screen or not; then each of its bubbles (one per 200 square
// pixels). In 9B c-04, four barriers of 146,304 square pixels in all: 9.8 ms a frame of the game's thread, 11,500 triangles a
// frame for the driver, every frame of the room 32 ms.
//
// Here the outline is written when drawn, only the steps whose box reaches the view (the box: the step's two points, widened
// by the inset, the highest wave and the fade) and of those only the quads whose corners reach it, the same sums in the
// same order; from what the lava was when the game would have last written it (its timer, waves, colours, fade: the game
// writes only when the lava moved, RisingLava changes its colours when it stops). A bubble outside the view isn't drawn.
//
// CEL_LAVACHECK=1 writes the whole outline as the game does too, whenever it would, and counts the vertices drawn that
// differ from the game's and the quads left out that reach the view; every 600 lavas drawn.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Celeste;
using Monocle;

public static unsafe partial class Fast
{
    sealed class LavaNote
    {
        public float timer, small, big, spikey, curve, fade, width, height; public int step; public LavaRect.OnlyModes only;
        public Color surface, edge, center;
        public VertexPositionColor[] game; public int gameN;   // CEL_LAVACHECK: the game's outline, as last written
    }
    static readonly ConditionalWeakTable<LavaRect, LavaNote> lavaNotes = new ConditionalWeakTable<LavaRect, LavaNote>();
    static readonly bool lavaCheck = Environment.GetEnvironmentVariable("CEL_LAVACHECK") == "1";

    static void InstallLava()
    {
        if ((parts & int.MinValue) == 0) return;
        Swap(typeof(LavaRect), "Render", nameof(Lava_Render));
    }

    // what the lava is now, as the game would write it
    static void Lava_Note(LavaRect r, LavaNote c)
    {
        c.timer = r.timer; c.small = r.SmallWaveAmplitude; c.big = r.BigWaveAmplitude; c.spikey = r.Spikey; c.curve = r.CurveAmplitude; c.fade = r.Fade;
        c.width = r.Width; c.height = r.Height; c.step = r.SurfaceStep; c.only = r.OnlyMode; c.surface = r.SurfaceColor; c.edge = r.EdgeColor; c.center = r.CenterColor;
    }

    // LavaRect.Sin and Wave with what was noted
    static float Lava_Sin(float value) { return (1f + (float)Math.Sin(value)) / 2f; }
    static float Lava_Wave(LavaNote c, int step, float length)
    {
        int num = step * c.step;
        float num2 = ((c.only != LavaRect.OnlyModes.None) ? 1f : (Calc.ClampedMap(num, 0f, length * 0.1f) * Calc.ClampedMap(num, length * 0.9f, length, 1f, 0f)));
        float num3 = Lava_Sin((float)num * 0.25f + c.timer * 4f) * c.small;
        num3 += Lava_Sin((float)num * 0.05f + c.timer * 0.5f) * c.big;
        if (step % 2 == 0) num3 += c.spikey;
        if (c.only != LavaRect.OnlyModes.None) num3 += (1f - Calc.YoYo((float)num / length)) * c.curve;
        return num3 * num2;
    }

    // the view, in the lava's own coordinates; quads index: the game's quad of each one written (CEL_LAVACHECK)
    static float lx0, ly0, lx1, ly1; static int lavaQuad; static int[] lavaKept = new int[0]; static int lavaKeptN;

    static void Lava_Quad(VertexPositionColor[] v, ref int vert, Vector2 va, Color ca, Vector2 vb, Color cb, Vector2 vc, Color cc, Vector2 vd, Color cd)
    {
        int q = lavaQuad++;
        if (Math.Max(Math.Max(va.X, vb.X), Math.Max(vc.X, vd.X)) < lx0 || Math.Min(Math.Min(va.X, vb.X), Math.Min(vc.X, vd.X)) > lx1 ||
            Math.Max(Math.Max(va.Y, vb.Y), Math.Max(vc.Y, vd.Y)) < ly0 || Math.Min(Math.Min(va.Y, vb.Y), Math.Min(vc.Y, vd.Y)) > ly1) return;
        if (lavaCheck) { if (lavaKeptN == lavaKept.Length) Array.Resize(ref lavaKept, lavaKeptN * 2 + 64); lavaKept[lavaKeptN++] = q; }
        v[vert].Position.X = va.X; v[vert].Position.Y = va.Y; v[vert++].Color = ca;
        v[vert].Position.X = vb.X; v[vert].Position.Y = vb.Y; v[vert++].Color = cb;
        v[vert].Position.X = vc.X; v[vert].Position.Y = vc.Y; v[vert++].Color = cc;
        v[vert].Position.X = va.X; v[vert].Position.Y = va.Y; v[vert++].Color = ca;
        v[vert].Position.X = vc.X; v[vert].Position.Y = vc.Y; v[vert++].Color = cc;
        v[vert].Position.X = vd.X; v[vert].Position.Y = vd.Y; v[vert++].Color = cd;
    }

    // LavaRect.Edge, the steps whose box reaches the view
    static void Lava_Edge(LavaNote c, VertexPositionColor[] v, ref int vert, Vector2 a, Vector2 b, float fade, float insetFade)
    {
        float num = (a - b).Length();
        float num2 = ((c.only == LavaRect.OnlyModes.None) ? (insetFade / num) : 0f);
        float num3 = num / (float)c.step;
        Vector2 vector = (b - a).SafeNormalize().Perpendicular();
        float reach = Math.Abs(insetFade) + Math.Abs(c.small) + Math.Abs(c.big) + Math.Abs(c.spikey) + (c.only != LavaRect.OnlyModes.None ? Math.Abs(c.curve) : 0f) + Math.Max(Math.Abs(fade), 1f) + 2f;
        for (int i = 1; (float)i <= num3; i++)
        {
            Vector2 vector2 = Vector2.Lerp(a, b, (float)(i - 1) / num3);
            Vector2 vector4 = Vector2.Lerp(a, b, (float)i / num3);
            if (Math.Max(vector2.X, vector4.X) + reach < lx0 || Math.Min(vector2.X, vector4.X) - reach > lx1 || Math.Max(vector2.Y, vector4.Y) + reach < ly0 || Math.Min(vector2.Y, vector4.Y) - reach > ly1) { lavaQuad += 3; continue; }
            float num4 = Lava_Wave(c, i - 1, num);
            Vector2 vector3 = vector2 - vector * num4;
            float num5 = Lava_Wave(c, i, num);
            Vector2 vector5 = vector4 - vector * num5;
            Vector2 vector6 = Vector2.Lerp(a, b, Calc.ClampedMap((float)(i - 1) / num3, 0f, 1f, num2, 1f - num2));
            Vector2 vector7 = Vector2.Lerp(a, b, Calc.ClampedMap((float)i / num3, 0f, 1f, num2, 1f - num2));
            Lava_Quad(v, ref vert, vector3 + vector, c.edge, vector5 + vector, c.edge, vector7 + vector * (fade - num5), c.center, vector6 + vector * (fade - num4), c.center);
            Lava_Quad(v, ref vert, vector6 + vector * (fade - num4), c.center, vector7 + vector * (fade - num5), c.center, vector7 + vector * fade, c.center, vector6 + vector * fade, c.center);
            Lava_Quad(v, ref vert, vector3, c.surface, vector5, c.surface, vector5 + vector * 1f, c.surface, vector3 + vector * 1f, c.surface);
        }
    }

    // LavaRect.Render's outline
    static int Lava_Write(LavaNote c, VertexPositionColor[] v)
    {
        int vertCount = 0; lavaQuad = 0; lavaKeptN = 0;
        Vector2 zero = Vector2.Zero;
        Vector2 vector = zero;
        Vector2 vector2 = new Vector2(zero.X + c.width, zero.Y);
        Vector2 vector3 = new Vector2(zero.X, zero.Y + c.height);
        Vector2 vector4 = zero + new Vector2(c.width, c.height);
        Vector2 vector5 = new Vector2(Math.Min(c.fade, c.width / 2f), Math.Min(c.fade, c.height / 2f));
        if (c.only == LavaRect.OnlyModes.None)
        {
            Lava_Edge(c, v, ref vertCount, vector, vector2, vector5.Y, vector5.X);
            Lava_Edge(c, v, ref vertCount, vector2, vector4, vector5.X, vector5.Y);
            Lava_Edge(c, v, ref vertCount, vector4, vector3, vector5.Y, vector5.X);
            Lava_Edge(c, v, ref vertCount, vector3, vector, vector5.X, vector5.Y);
            Vector2 qa = vector + vector5, qb = vector2 + new Vector2(0f - vector5.X, vector5.Y), qc = vector4 - vector5, qd = vector3 + new Vector2(vector5.X, 0f - vector5.Y);
            Lava_Quad(v, ref vertCount, qa, c.center, qb, c.center, qc, c.center, qd, c.center);
        }
        else if (c.only == LavaRect.OnlyModes.OnlyTop)
        {
            Lava_Edge(c, v, ref vertCount, vector, vector2, vector5.Y, 0f);
            Vector2 qa = vector + new Vector2(0f, vector5.Y), qb = vector2 + new Vector2(0f, vector5.Y);
            Lava_Quad(v, ref vertCount, qa, c.center, qb, c.center, vector4, c.center, vector3, c.center);
        }
        else if (c.only == LavaRect.OnlyModes.OnlyBottom)
        {
            Lava_Edge(c, v, ref vertCount, vector4, vector3, vector5.Y, 0f);
            Vector2 qc = vector4 + new Vector2(0f, 0f - vector5.Y), qd = vector3 + new Vector2(0f, 0f - vector5.Y);
            Lava_Quad(v, ref vertCount, vector, c.center, vector2, c.center, qc, c.center, qd, c.center);
        }
        return vertCount;
    }

    static void Lava_Render(LavaRect r)
    {
        LavaNote c = lavaNotes.GetOrCreateValue(r);
        bool wrote = r.dirty || c.step == 0;
        if (wrote) { Lava_Note(r, c); r.dirty = false; }
        Camera camera = (r.Scene as Level).Camera;
        Vector2 at = r.Entity.Position + r.Position;
        Viewport vp = Engine.Graphics.GraphicsDevice.Viewport;
        Matrix inv = Matrix.Invert(camera.Matrix);
        Vector2 p0 = Vector2.Transform(Vector2.Zero, inv), p1 = Vector2.Transform(new Vector2(vp.Width, 0f), inv), p2 = Vector2.Transform(new Vector2(0f, vp.Height), inv), p3 = Vector2.Transform(new Vector2(vp.Width, vp.Height), inv);
        float vx0 = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)) - 2f, vx1 = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)) + 2f;
        float vy0 = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y)) - 2f, vy1 = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y)) + 2f;
        lx0 = vx0 - at.X; lx1 = vx1 - at.X; ly0 = vy0 - at.Y; ly1 = vy1 - at.Y;
        int n = Lava_Write(c, r.verts);
        if (lavaCheck) Lava_Check(r, c, n, wrote);
        if (n > 0)
        {
            GameplayRenderer.End();
            GFX.DrawVertices(Matrix.CreateTranslation(new Vector3(at, 0f)) * camera.Matrix, r.verts, n);
            GameplayRenderer.Begin();
        }
        MTexture mTexture = GFX.Game["particles/bubble"];
        float bw = Math.Max(mTexture.Width, mTexture.Height) + 2f;
        float bx0 = vx0 - bw, bx1 = vx1 + bw, by0 = vy0 - bw, by1 = vy1 + bw;
        for (int i = 0; i < r.bubbles.Length; i++)
        {
            Vector2 p = at + r.bubbles[i].Position;
            if (p.X < bx0 || p.X > bx1 || p.Y < by0 || p.Y > by1) continue;
            mTexture.DrawCentered(p, r.SurfaceColor * r.bubbles[i].Alpha);
        }
        for (int j = 0; j < r.surfaceBubbles.Length; j++)
        {
            if (r.surfaceBubbles[j].X >= 0f)
            {
                MTexture mTexture2 = r.surfaceBubbleAnimations[r.surfaceBubbles[j].Animation][(int)r.surfaceBubbles[j].Frame];
                int num = (int)(r.surfaceBubbles[j].X / (float)r.SurfaceStep);
                mTexture2.DrawJustified(at + new Vector2(y: 1f - r.Wave(num, r.Width), x: num * r.SurfaceStep), new Vector2(0.5f, 1f), r.SurfaceColor);
            }
        }
    }

    // CEL_LAVACHECK: the game's own outline, when the game would write it (the lava as it is now: what was just noted)
    static long lavaVerts, lavaDiffer, lavaMissed, lavaWritten, lavaAll; static int lavaChecks;

    static void Lava_GameQuad(VertexPositionColor[] verts, ref int vert, Vector2 va, Color ca, Vector2 vb, Color cb, Vector2 vc, Color cc, Vector2 vd, Color cd)
    {
        verts[vert].Position.X = va.X; verts[vert].Position.Y = va.Y; verts[vert++].Color = ca;
        verts[vert].Position.X = vb.X; verts[vert].Position.Y = vb.Y; verts[vert++].Color = cb;
        verts[vert].Position.X = vc.X; verts[vert].Position.Y = vc.Y; verts[vert++].Color = cc;
        verts[vert].Position.X = va.X; verts[vert].Position.Y = va.Y; verts[vert++].Color = ca;
        verts[vert].Position.X = vc.X; verts[vert].Position.Y = vc.Y; verts[vert++].Color = cc;
        verts[vert].Position.X = vd.X; verts[vert].Position.Y = vd.Y; verts[vert++].Color = cd;
    }

    static void Lava_GameEdge(LavaRect r, VertexPositionColor[] verts, ref int vert, Vector2 a, Vector2 b, float fade, float insetFade)
    {
        float num = (a - b).Length();
        float num2 = ((r.OnlyMode == LavaRect.OnlyModes.None) ? (insetFade / num) : 0f);
        float num3 = num / (float)r.SurfaceStep;
        Vector2 vector = (b - a).SafeNormalize().Perpendicular();
        for (int i = 1; (float)i <= num3; i++)
        {
            Vector2 vector2 = Vector2.Lerp(a, b, (float)(i - 1) / num3);
            float num4 = r.Wave(i - 1, num);
            Vector2 vector3 = vector2 - vector * num4;
            Vector2 vector4 = Vector2.Lerp(a, b, (float)i / num3);
            float num5 = r.Wave(i, num);
            Vector2 vector5 = vector4 - vector * num5;
            Vector2 vector6 = Vector2.Lerp(a, b, Calc.ClampedMap((float)(i - 1) / num3, 0f, 1f, num2, 1f - num2));
            Vector2 vector7 = Vector2.Lerp(a, b, Calc.ClampedMap((float)i / num3, 0f, 1f, num2, 1f - num2));
            Lava_GameQuad(verts, ref vert, vector3 + vector, r.EdgeColor, vector5 + vector, r.EdgeColor, vector7 + vector * (fade - num5), r.CenterColor, vector6 + vector * (fade - num4), r.CenterColor);
            Lava_GameQuad(verts, ref vert, vector6 + vector * (fade - num4), r.CenterColor, vector7 + vector * (fade - num5), r.CenterColor, vector7 + vector * fade, r.CenterColor, vector6 + vector * fade, r.CenterColor);
            Lava_GameQuad(verts, ref vert, vector3, r.SurfaceColor, vector5, r.SurfaceColor, vector5 + vector * 1f, r.SurfaceColor, vector3 + vector * 1f, r.SurfaceColor);
        }
    }

    static int Lava_Game(LavaRect r, VertexPositionColor[] verts)
    {
        Vector2 zero = Vector2.Zero;
        Vector2 vector = zero;
        Vector2 vector2 = new Vector2(zero.X + r.Width, zero.Y);
        Vector2 vector3 = new Vector2(zero.X, zero.Y + r.Height);
        Vector2 vector4 = zero + new Vector2(r.Width, r.Height);
        Vector2 vector5 = new Vector2(Math.Min(r.Fade, r.Width / 2f), Math.Min(r.Fade, r.Height / 2f));
        int vertCount = 0;
        if (r.OnlyMode == LavaRect.OnlyModes.None)
        {
            Lava_GameEdge(r, verts, ref vertCount, vector, vector2, vector5.Y, vector5.X);
            Lava_GameEdge(r, verts, ref vertCount, vector2, vector4, vector5.X, vector5.Y);
            Lava_GameEdge(r, verts, ref vertCount, vector4, vector3, vector5.Y, vector5.X);
            Lava_GameEdge(r, verts, ref vertCount, vector3, vector, vector5.X, vector5.Y);
            Lava_GameQuad(verts, ref vertCount, vector + vector5, r.CenterColor, vector2 + new Vector2(0f - vector5.X, vector5.Y), r.CenterColor, vector4 - vector5, r.CenterColor, vector3 + new Vector2(vector5.X, 0f - vector5.Y), r.CenterColor);
        }
        else if (r.OnlyMode == LavaRect.OnlyModes.OnlyTop)
        {
            Lava_GameEdge(r, verts, ref vertCount, vector, vector2, vector5.Y, 0f);
            Lava_GameQuad(verts, ref vertCount, vector + new Vector2(0f, vector5.Y), r.CenterColor, vector2 + new Vector2(0f, vector5.Y), r.CenterColor, vector4, r.CenterColor, vector3, r.CenterColor);
        }
        else if (r.OnlyMode == LavaRect.OnlyModes.OnlyBottom)
        {
            Lava_GameEdge(r, verts, ref vertCount, vector4, vector3, vector5.Y, 0f);
            Lava_GameQuad(verts, ref vertCount, vector, r.CenterColor, vector2, r.CenterColor, vector4 + new Vector2(0f, 0f - vector5.Y), r.CenterColor, vector3 + new Vector2(0f, 0f - vector5.Y), r.CenterColor);
        }
        return vertCount;
    }

    static long lavaStale;
    static void Lava_Check(LavaRect r, LavaNote c, int n, bool wrote)
    {
        lavaChecks++; if (!wrote) lavaStale++;
        if (wrote)
        {
            if (c.game == null || c.game.Length < r.verts.Length) c.game = new VertexPositionColor[r.verts.Length];
            c.gameN = Lava_Game(r, c.game);
        }
        {
            VertexPositionColor[] lavaGame = c.game; int g = c.gameN;
            lavaAll += g / 6; lavaWritten += n / 6;
            var kept = new HashSet<int>();
            for (int k = 0; k < lavaKeptN; k++)
            {
                int q = lavaKept[k]; kept.Add(q);
                for (int j = 0; j < 6; j++)
                {
                    VertexPositionColor a = r.verts[k * 6 + j], b = lavaGame[q * 6 + j]; lavaVerts++;
                    if (a.Position.X != b.Position.X || a.Position.Y != b.Position.Y || a.Color != b.Color) lavaDiffer++;
                }
            }
            for (int q = 0; q < g / 6; q++)
            {
                if (kept.Contains(q)) continue;
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                for (int j = 0; j < 6; j++) { Vector3 p = lavaGame[q * 6 + j].Position; x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); }
                if (!(x1 < lx0 || x0 > lx1 || y1 < ly0 || y0 > ly1)) lavaMissed++;
            }
        }
        if (lavaChecks % 600 == 0)
            Console.Out.WriteLine("lava check: " + lavaChecks + " lavas drawn, written " + lavaWritten + " of " + lavaAll + " quads (" + lavaStale + " lavas drawn as last written), " + lavaVerts + " vertices compared, " + lavaDiffer + " differ, " + lavaMissed + " quads left out reach the view");
    }
}
