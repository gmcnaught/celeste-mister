// Idle.cs: parts 2, 4 (the lightnings' edges as drawn) and 8 of CEL_FAST2, rooms with hundreds of things far from the view (Farewell j-16: 299 lightnings, 150 pieces of
// debris, 99 floating blocks, five of them near the player). The game asks each of them in every frame; here
// - a lightning is asked first whether it is in view, which is four comparisons: when that is what it has already, the game's timers
//   (two divisions and two roundings each) could change nothing. The same for the renderer's edges;
// - a piece of debris out of view keeps its place, turn and phase, but the sines of the phase are taken only when it is drawn;
// - floating blocks look for riders only in a frame in which one of the group moves by a pixel: they decide nothing but who moves first.
// Part 8: dust that stands still, as the game updates it, but without the timers and questions that could change nothing (its eyes
// in view, a shake, and dust not seen yet that comes into view: the game's own); and whether dust is in view, asked with the camera's
// edges worked out once (Dust.cs).
// CEL_FASTCHECK=1 does the game's own beside it and counts differences.
using System; using System.Collections.Generic; using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework; using Microsoft.Xna.Framework.Graphics; using Celeste; using Monocle;

public static unsafe partial class Fast
{
    static readonly bool idle = (parts2 & 2) != 0;

    static void InstallIdle()
    {
        if (idle) Swap(typeof(LightningRenderer), "ToggleEdges", nameof(Lightning_Edges), typeof(bool));
        if ((parts2 & 4) != 0) Swap(typeof(LightningRenderer), "Render", nameof(Lightning_Render));
    }

    // what Look finds: a lightning that stands still (one that moves has a coroutine), debris as the game makes it
    static bool Idle_Look(Entity e, Type t, List<Component> c, ref Row r)
    {
        if ((parts2 & 8) != 0 && t == typeof(DustStaticSpinner))
        {
            var d = (DustStaticSpinner)e; bool mine = false; if (d.Sprite == null || d.Sprite.GetType() != typeof(DustGraphic)) return false;
            for (int i = 0; i < c.Count; i++) if (c[i] == d.Sprite) mine = c[i].Active; else if (c[i].Active) return false;
            if (!mine) return false; r.kind = 7; r.n = c.Count; return true;
        }
        if (!idle) return false;
        if (t == typeof(Lightning))
        {
            var h = e.collider as Hitbox; if (h == null || c.Count != 1 || c[0].Active) return false;
            r.kind = 5; r.r = h.width; r.b = h.height; return true;
        }
        if (t == typeof(FloatingDebris))
        {
            var d = (FloatingDebris)e; if (c.Count != 3 || c[0] != d.image || c[1] != d.sine || c[0].Active || c[2].Active || !d.sine.Active || d.sine.OnUpdate != null || d.sine.UseRawDeltaTime) return false;
            r.kind = 6; r.stale = true; return true;
        }
        return false;
    }

    static void Dust_Update(int i, DustStaticSpinner d)
    {
        DustGraphic g = d.Sprite; bool inView = Dust_In(g);
        if (g.shakeTimer > 0f || d.Components.components.Count != rows[i].n || !g.Active || inView && (g.eyesExist || !g.Estableshed && g.nodes.Count <= 0)) { d.Update(); return; }
        float dt = Engine.DeltaTime, timer = g.timer + dt * 0.6f; List<DustGraphic.Node> n = g.nodes;
        if (check)
        {
            float r = n.Count > 0 ? n[0].Rotation + dt * 0.5f : 0f; bool c = Dust_Near(d); d.Update(); idleAsked++;
            if (g.timer != timer || n.Count > 0 && n[0].Rotation != r || c != d.Collidable) { idleWrong++; idleWorst = Math.Max(idleWorst, Math.Abs(g.timer - timer)); } Idle_Tell(); return;
        }
        g.timer = timer; if (g.eyesExist && g.blink != null) g.blink.Update();
        if (n.Count > 0 || g.Estableshed) for (int k = 0; k < n.Count; k++) n[k].Rotation += dt * 0.5f;
        if (g.Estableshed) d.Collidable = Dust_Near(d);
    }
    static bool Dust_Near(DustStaticSpinner d)
    {
        if (!d.Sprite.Estableshed || !d.Scene.OnInterval(0.05f, d.offset)) return d.Collidable; Player p = d.Scene.Tracker.GetEntity<Player>(); if (p == null) return d.Collidable;
        return Math.Abs(p.X - d.X) < 128f && Math.Abs(p.Y - d.Y) < 128f;
    }

    static void Lightning_Update(int i, Entity e)
    {
        if (eye != null)
        {
            Vector2 c = eye.position; float x = e.Position.X, y = e.Position.Y;
            bool see = x + rows[i].r > c.X - 16f && y + rows[i].b > c.Y - 16f && x < c.X + 320f + 16f && y < c.Y + 180f + 16f;
            if (see == e.Collidable && see == e.Visible) { if (check) { e.Update(); idleAsked++; if (see != e.Collidable || see != e.Visible) idleWrong++; Idle_Tell(); } return; }
        }
        e.Update();
    }

    static void Lightning_Edges(LightningRenderer r, bool immediate)
    {
        Scene scene = r.Scene; Camera camera = ((Level)scene).Camera;
        var view = new Rectangle((int)camera.Left - 4, (int)camera.Top - 4, (int)(camera.Right - camera.Left) + 8, (int)(camera.Bottom - camera.Top) + 8);
        float x0 = view.Left, x1 = view.Right, y0 = view.Top, y1 = view.Bottom; List<LightningRenderer.Edge> all = r.edges;
        for (int i = 0; i < all.Count; i++)
        {
            LightningRenderer.Edge d = all[i]; Vector2 p = d.Parent.Position;
            bool see = x0 < p.X + d.Max.X && x1 > p.X + d.Min.X && y0 < p.Y + d.Max.Y && y1 > p.Y + d.Min.Y;
            if (check) { idleAsked++; if (see != d.InView(ref view)) idleWrong++; }
            if (see != d.Visible && (immediate || scene.OnInterval(see ? 0.05f : 0.25f, (float)i * 0.01f))) d.Visible = see;
        }
    }

    // The game makes every edge of a room visible and takes those out of view away over the next quarter of a second: until then it makes and
    // draws the lines of all of them. Here only those within 32 pixels of the view (a line strays from its edge by at most 15); the
    // others still take their number from the sequence, so that the ones drawn look the same.
    static VertexPositionColor[] strayed = new VertexPositionColor[1024];
    static void Lightning_Render(LightningRenderer r)
    {
        if (r.list.Count <= 0) return;
        Camera camera = ((Level)r.Scene).Camera; float x0 = camera.Left - 32f, x1 = camera.Right + 32f, y0 = camera.Top - 32f, y1 = camera.Bottom + 32f;
        foreach (Lightning l in r.list) if (l.Visible) Draw.SpriteBatch.Draw((RenderTarget2D)GameplayBuffers.Lightning, l.Position, new Rectangle((int)l.X, (int)l.Y, l.VisualWidth, l.VisualHeight), Color.White);
        List<LightningRenderer.Edge> all = r.edges; if (all.Count <= 0 || !r.DrawEdges) return;
        Color[] now = r.electricityColorsLerped; for (int i = 0; i < now.Length; i++) now[i] = Color.Lerp(r.electricityColors[i], Color.White, r.Fade);
        int n = 0; uint leap = r.leapSeed, seed = r.edgeSeed; float thick = 1f + r.Fade * 3f;
        for (int i = 0; i < all.Count; i++)
        {
            LightningRenderer.Edge d = all[i]; if (!d.Visible) continue;
            bool curve = LightningRenderer.PseudoRand(ref leap) % 30 == 0; Vector2 p = d.Parent.Position;
            if (p.X + d.Max.X < x0 || p.X + d.Min.X > x1 || p.Y + d.Max.Y < y0 || p.Y + d.Min.Y > y1)
            {
                if (!check) continue;
                int k = 0; Lightning_Lines(ref k, ref strayed, d, p, seed, now, thick, curve); idleAsked++;
                float a0 = float.MaxValue, a1 = float.MinValue, b0 = a0, b1 = a1; for (int j = 0; j < k; j++) { Vector3 v = strayed[j].Position; a0 = Math.Min(a0, v.X); a1 = Math.Max(a1, v.X); b0 = Math.Min(b0, v.Y); b1 = Math.Max(b1, v.Y); }
                if (!(a1 < camera.Left || a0 > camera.Right || b1 < camera.Top || b0 > camera.Bottom)) idleWrong++; continue;
            }
            Lightning_Lines(ref n, ref r.edgeVerts, d, p, seed, now, thick, curve);
        }
        if (n <= 0) return;
        if ((parts2 & 256) != 0 && Batch_Open(Draw.SpriteBatch, camera.Matrix))
        {
            if (tentCheck && ++batchAsked % 31 == 0) Mesh_Check("lightnings", r.edgeVerts, n, camera, 1, 0, 2, 5);
            Mesh_Batch(r.edgeVerts, n, camera, 1, 0, 2, 5); return;
        }
        GameplayRenderer.End(); GFX.DrawVertices(camera.Matrix, r.edgeVerts, n); GameplayRenderer.Begin();
    }
    static void Lightning_Lines(ref int n, ref VertexPositionColor[] to, LightningRenderer.Edge d, Vector2 p, uint seed, Color[] now, float thick, bool curve)
    {
        LightningRenderer.DrawSimpleLightning(ref n, ref to, seed, p, d.A, d.B, now[0], thick); LightningRenderer.DrawSimpleLightning(ref n, ref to, seed + 1, p, d.A, d.B, now[1], thick);
        if (curve) LightningRenderer.DrawBezierLightning(ref n, ref to, seed, p, d.A, d.B, 24f, 10, now[1]);
    }

    const float Around = (float)Math.PI * 8f;
    static void Debris_Update(int i, FloatingDebris d)
    {
        float dt = Engine.DeltaTime; SineWave w = d.sine; Shadow s = null; if (check) s = Shadow_Before(d, dt);
        float a = w.counter + (float)Math.PI * 2f * w.Frequency * w.Rate * dt + Around; w.counter = a >= Around && a < 2f * Around ? a - Around : a % Around;
        if (d.pushOut != Vector2.Zero) { d.Position += d.pushOut * dt; d.pushOut = Calc.Approach(d.pushOut, Vector2.Zero, 64f * d.accelMult * dt); }
        else { d.accelMult = 1f; if (d.Position != d.start) d.Position = Calc.Approach(d.Position, d.start, 6f * dt); }
        if (d.rotateSpeed != 0f) d.image.Rotation += d.rotateSpeed * dt;
        rows[i].stale = true; if (s != null) Shadow_After(d, s);
    }
    static void Debris_Render(int i, FloatingDebris d)
    {
        float x = d.Position.X, y = d.Position.Y; if (cull && (x + 12f < left || x - 12f > right || y + 12f < top || y - 12f > bottom)) { unseen++; return; }
        if (rows[i].stale) { rows[i].stale = false; float v = (float)Math.Sin(d.sine.counter); d.sine.Value = v; d.image.Y = v * 2f; }
        d.Render();
    }

    // true when no platform of the group would move by a pixel: then all have been given their fraction and speed, as Floaty_Step does
    static bool Floaty_Still(Moved m, float ease, float sine, Vector2 push)
    {
        int n = m.who.Length; float dt = Engine.DeltaTime;
        for (int i = 0; i < n; i++)
        {
            Platform p = m.who[i]; Vector2 from = m.from[i], c = p.movementCounter;
            float y = MathHelper.Lerp(from.Y, from.Y + 12f, ease) + sine + push.Y, x = from.X + push.X;
            if (Math.Abs(c.Y + (y - (p.Position.Y + c.Y))) > 0.5f || Math.Abs(c.X + (x - (p.Position.X + c.X))) > 0.5f) return false;
        }
        for (int i = 0; i < n; i++) { bool far = Floaty_Step(m.who[i], m.from[i], ease, sine, push); if (check) { idleAsked++; if (far) idleWrong++; } }
        return true;
    }

    // ---- CEL_FASTCHECK
    static long idleAsked, idleWrong; static ulong idleSaid; static float idleWorst;
    static void Idle_Tell() { if (Engine.FrameCounter < idleSaid + 600) return; idleSaid = Engine.FrameCounter; Console.Error.WriteLine("idle check: " + idleAsked + " asked, wrong " + idleWrong + ", a value off by at most " + idleWorst); }
    sealed class Shadow { public float counter, turn; public Vector2 at, push; }
    static Shadow Shadow_Before(FloatingDebris d, float dt)       // what the game's own update makes of it, and then all as it was
    {
        Vector2 at = d.Position, push = d.pushOut; float mult = d.accelMult, turn = d.image.Rotation, y = d.image.Y, counter = d.sine.counter, v = d.sine.Value, v2 = d.sine.ValueOverTwo, v3 = d.sine.TwoValue;
        d.Update(); var s = new Shadow { counter = d.sine.counter, turn = d.image.Rotation, at = d.Position, push = d.pushOut };
        d.Position = at; d.pushOut = push; d.accelMult = mult; d.image.Rotation = turn; d.image.Y = y; d.sine.counter = counter; d.sine.Value = v; d.sine.ValueOverTwo = v2; d.sine.TwoValue = v3; return s;
    }
    static void Shadow_After(FloatingDebris d, Shadow s)
    {
        idleAsked++; float off = Math.Max(Math.Abs(s.counter - d.sine.counter), Math.Max(Math.Abs(s.turn - d.image.Rotation), Math.Max(Math.Max(Math.Abs(s.at.X - d.Position.X), Math.Abs(s.at.Y - d.Position.Y)), Math.Max(Math.Abs(s.push.X - d.pushOut.X), Math.Abs(s.push.Y - d.pushOut.Y)))));
        if (off > idleWorst) idleWorst = off; if (off > 0f) idleWrong++;
    }
}
