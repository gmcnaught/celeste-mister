// Idle.cs: part 2 of CEL_FAST2, rooms with hundreds of things far from the view (Farewell j-16: 299 lightnings, 150 pieces of
// debris, 99 floating blocks, five of them near the player). The game asks each of them in every frame; here
// - a lightning is asked first whether it is in view, which is four comparisons: when that is what it has already, the game's timers
//   (two divisions and two roundings each) could change nothing. The same for the renderer's edges;
// - a piece of debris out of view keeps its place, turn and phase, but the sines of the phase are taken only when it is drawn;
// - floating blocks look for riders only in a frame in which one of the group moves by a pixel: they decide nothing but who moves first.
// CEL_FASTCHECK=1 does the game's own beside it and counts differences.
using System; using System.Collections.Generic; using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework; using Celeste; using Monocle;

public static unsafe partial class Fast
{
    static readonly bool idle = (parts2 & 2) != 0;

    static void InstallIdle() { if (idle) Swap(typeof(LightningRenderer), "ToggleEdges", nameof(Lightning_Edges), typeof(bool)); }

    // what Look finds: a lightning that stands still (one that moves has a coroutine), debris as the game makes it
    static bool Idle_Look(Entity e, Type t, List<Component> c, ref Row r)
    {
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
    static void Idle_Tell() { if (Engine.FrameCounter < idleSaid + 600) return; idleSaid = Engine.FrameCounter; Console.Error.WriteLine("idle check: " + idleAsked + " asked, wrong " + idleWrong + ", debris off by at most " + idleWorst); }
    sealed class Shadow { public float counter, turn; public Vector2 at; }
    static readonly ConditionalWeakTable<FloatingDebris, Shadow> shadows = new ConditionalWeakTable<FloatingDebris, Shadow>();
    static Shadow Shadow_Before(FloatingDebris d, float dt)       // as the game's own update has it
    {
        Shadow s; if (!shadows.TryGetValue(d, out s)) { s = new Shadow { counter = d.sine.counter }; shadows.Add(d, s); }
        s.counter = (s.counter + (float)Math.PI * 2f * d.sine.Frequency * d.sine.Rate * dt + Around) % Around; s.turn = d.image.Rotation + d.rotateSpeed * dt;
        s.at = d.pushOut != Vector2.Zero ? d.Position + d.pushOut * dt : Calc.Approach(d.Position, d.start, 6f * dt); return s;
    }
    static void Shadow_After(FloatingDebris d, Shadow s)
    {
        idleAsked++; float off = Math.Max(Math.Abs(s.counter - d.sine.counter), Math.Max(Math.Abs(s.turn - d.image.Rotation), Math.Max(Math.Abs(s.at.X - d.Position.X), Math.Abs(s.at.Y - d.Position.Y))));
        if (off > idleWorst) idleWorst = off; if (off > 0f) idleWrong++;
    }
}
