// Tent.cs: part 536870912 of CEL_FAST, the tentacles of Reflection (ReflectionTentacles: four layers an entity, some 37
// tentacles a layer, eleven quads a tentacle). The game writes every vertex of every tentacle in its update (UpdateVertices:
// 3.3 ms a frame in 6A boss-04) and draws all of them (3.4 ms), on screen or not; with them every room of the boss fight
// took 24 ms a frame.
//
// Here the update only notes what the vertices are made from (the tentacles' positions and their lerp, the direction, the
// scene's time, the colour), and the drawing writes, from that, the vertices of the tentacles whose box reaches the view, as
// the game writes them (the same sums in the same order; the texture coordinates, which the game works out again for every
// quad, once a tentacle). A tentacle's box: its filler quad's four corners, and its arm from its position along the
// direction for ten steps of its length, widened by its half width and the sway (at most 2 + 4 j / 10 at step j, 42 in all).
//
// CEL_TENTCHECK=1 writes every tentacle as the game does too and counts the vertices drawn that differ from the game's and the
// triangles left out that reach the view; every 600 frames.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Celeste;
using Monocle;

public static unsafe partial class Fast
{
    sealed class TentNote
    {
        public Vector2[] pos = new Vector2[0]; public float[] lerp = new float[0]; public Vector2[] uv = new Vector2[0]; public int count;
        public Vector2 outwards; public float time; public Color color; public bool noted;
    }
    static readonly ConditionalWeakTable<ReflectionTentacles, TentNote> tentNotes = new ConditionalWeakTable<ReflectionTentacles, TentNote>();
    static readonly float[] tentPow = Tent_Pow(), tentJ05 = Tent_Table(j => (float)j * 0.05f), tentNum5 = Tent_Table(j => 2f + 4f * ((float)j / 10f)), tentOne = Tent_Table(j => 1f - (float)j / 10f);
    static float[] Tent_Table(Func<int, float> f) { var p = new float[11]; for (int j = 1; j <= 10; j++) p[j] = f(j); return p; }
    static float[] Tent_Pow() { var p = new float[11]; for (int j = 1; j <= 10; j++) p[j] = (float)Math.Pow(1.100000023841858, j); return p; }

    static void InstallTentacles()
    {
        if ((parts & 536870912) == 0) return;
        Swap(typeof(ReflectionTentacles), "UpdateVertices", nameof(Tent_Note));
        Swap(typeof(ReflectionTentacles), "Render", nameof(Tent_Render));
        if ((parts2 & 16) != 0) Swap(typeof(ReflectionTentacles), "Update", nameof(Tent_Update));
    }

    // Part 16 of CEL_FAST2: ReflectionTentacles.Update with the same sums, but what is the same for a layer's 37 tentacles worked out once, and
    // the share of its way that a tentacle goes in a frame (a power of the frame's time, 150 of them a frame in 6B) only when that time changes
    static void Tent_Update(ReflectionTentacles t)
    {
        t.soundDelay -= Engine.DeltaTime;
        if (t.slideUntilIndex > t.Index)
        {
            t.player = t.Scene.Tracker.GetEntity<Player>();
            if (t.player != null)
            {
                Vector2 v = (t.p = Calc.ClosestPointOnLine(t.Nodes[t.Index] - t.outwards * 10000f, t.Nodes[t.Index] + t.outwards * 10000f, t.player.Center));
                if ((v - t.Nodes[t.Index]).Length() < 32f) { t.Retreat(); t.outwards = (t.Nodes[t.Index - 1] - t.Nodes[t.Index]).SafeNormalize(); }
                else Tent_Move(t, v - t.outwards * 190f, false);
            }
        }
        else
        {
            FinalBoss boss = t.Scene.Tracker.GetEntity<FinalBoss>(); t.player = t.Scene.Tracker.GetEntity<Player>();
            if (boss == null && t.player != null && t.Index < t.Nodes.Count - 1)
            {
                Vector2 v = (t.p = Calc.ClosestPointOnLine(t.Nodes[t.Index], t.Nodes[t.Index] + t.outwards * 10000f, t.player.Center));
                if ((t.Nodes[t.Index] - v).Length() < t.fearDistance) t.Retreat();
            }
            if (t.Index > 0)
            {
                t.ease = Calc.Approach(t.ease, 1f, (float)((t.Index != t.Nodes.Count - 1) ? 1 : 2) * Engine.DeltaTime);
                t.outwards = Calc.AngleToVector(Calc.AngleLerp(t.lastOutwards.Angle(), (t.Nodes[t.Index - 1] - t.Nodes[t.Index]).Angle(), Ease.QuadOut(t.ease)), 1f);
                Tent_Move(t, t.Nodes[t.Index], true);
            }
            else Tent_Move(t, t.Nodes[t.Index], false);
        }
        if (t.Index == t.Nodes.Count - 1)
        {
            Color color = t.color * (1f - t.ease); VertexPositionColorTexture[] v = t.vertices;
            if (v[0].Color != color) for (int j = 0; j < v.Length; j++) v[j].Color = color;      // all of them have one colour
        }
        t.UpdateVertices();
    }
    sealed class TentPace { public float dt = -1f; public float[] of = new float[0]; }
    static readonly ConditionalWeakTable<ReflectionTentacles, TentPace> tentPaces = new ConditionalWeakTable<ReflectionTentacles, TentPace>();
    static long tentMoved, tentMovedWrong; static float tentMovedOff;
    // MoveTentacles, or with lerp the loop of Update once the tentacles have drawn back
    static void Tent_Move(ReflectionTentacles t, Vector2 to, bool lerp)
    {
        int n = t.tentacleCount; float dt = Engine.DeltaTime; TentPace c = tentPaces.GetValue(t, k => new TentPace());
        if (c.dt != dt || c.of.Length != n) { if (c.of.Length != n) c.of = new float[n]; for (int i = 0; i < n; i++) c.of[i] = 1f - (float)Math.Pow(0.1f * t.tentacles[i].Approach, dt); c.dt = dt; }
        ReflectionTentacles.Tentacle[] was = tentCheck ? (ReflectionTentacles.Tentacle[])t.tentacles.Clone() : null;
        Vector2 o = t.outwards, side = o.Perpendicular(), from = to - o * t.offset, near = from; if (t.player != null) near = Calc.ClosestPointOnLine(from - side * 200f, from + side * 200f, t.player.Position);
        float along = 0f; float[] pace = c.of;
        fixed (ReflectionTentacles.Tentacle* all = &t.tentacles[0])
        for (int i = 0; i < n; i++)
        {
            ReflectionTentacles.Tentacle* q = all + i; float k = -220f + along + q->Width * 0.5f, x = from.X + side.X * k, y = from.Y + side.Y * k, dx = near.X - x, dy = near.Y - y, far = (float)Math.Sqrt(dx * dx + dy * dy);
            x += o.X * far * 0.6f; y += o.Y * far * 0.6f;
            if (lerp && q->LerpPercent < 1f) { q->LerpPercent += dt / q->LerpDuration; q->Position = Vector2.Lerp(q->LerpPositionFrom, new Vector2(x, y), Ease.CubeInOut(q->LerpPercent)); }
            else { float s = pace[i]; q->Position.X += (x - q->Position.X) * s; q->Position.Y += (y - q->Position.Y) * s; }
            along += q->Width;
        }
        if (was != null) Tent_MoveCheck(t, to, lerp, was, dt);
    }
    // CEL_TENTCHECK: the game's own MoveTentacles and TargetTentaclePosition from where the tentacles were; theirs stays
    static void Tent_MoveCheck(ReflectionTentacles t, Vector2 to, bool lerp, ReflectionTentacles.Tentacle[] was, float dt)
    {
        ReflectionTentacles.Tentacle[] ours = t.tentacles; t.tentacles = was;
        if (!lerp) t.MoveTentacles(to);
        else
        {
            float num = 0f;
            for (int i = 0; i < t.tentacleCount; i++)
            {
                Vector2 v = t.TargetTentaclePosition(was[i], to, num);
                if (was[i].LerpPercent < 1f) { was[i].LerpPercent += dt / was[i].LerpDuration; was[i].Position = Vector2.Lerp(was[i].LerpPositionFrom, v, Ease.CubeInOut(was[i].LerpPercent)); }
                else was[i].Position += (v - was[i].Position) * (1f - (float)Math.Pow(0.1f * was[i].Approach, dt));
                num += was[i].Width;
            }
        }
        for (int i = 0; i < t.tentacleCount; i++)
        {
            float off = Math.Max(Math.Abs(was[i].Position.X - ours[i].Position.X), Math.Max(Math.Abs(was[i].Position.Y - ours[i].Position.Y), Math.Abs(was[i].LerpPercent - ours[i].LerpPercent)));
            tentMoved++; if (off > 0f) tentMovedWrong++; if (off > tentMovedOff) tentMovedOff = off;
        }
        if (tentMoved % 88800 < t.tentacleCount) Console.Error.WriteLine("tentacle places: " + tentMoved + " compared, " + tentMovedWrong + " differ, by at most " + tentMovedOff);
    }

    // in place of UpdateVertices
    static void Tent_Note(ReflectionTentacles t)
    {
        TentNote c = tentNotes.GetValue(t, k => new TentNote());
        int n = t.tentacleCount;
        if (c.pos.Length < n) { c.pos = new Vector2[n]; c.lerp = new float[n]; }
        if (c.count != n || c.uv.Length != n * 44) Tent_Uv(t, c, n);
        for (int i = 0; i < n; i++) { c.pos[i] = t.tentacles[i].Position; c.lerp[i] = t.tentacles[i].LerpPercent; }
        c.outwards = t.outwards; c.time = t.Scene.TimeActive; c.color = t.vertices[0].Color; c.noted = true;
        t.vertexCount = n * 66;
    }

    // the texture coordinates of a tentacle's eleven quads, as Quad works them out
    static void Tent_Uv(ReflectionTentacles t, TentNote c, int n)
    {
        c.uv = new Vector2[n * 44]; c.count = n;
        for (int i = 0; i < n; i++)
        {
            MTexture[] arm = t.arms[t.tentacles[i].TexIndex];
            Tent_UvOf(t.fillers[t.tentacles[i].FillerTexIndex], c.uv, i * 44);
            for (int j = 1; j <= 10; j++) Tent_UvOf(arm[j - 1], c.uv, i * 44 + j * 4);
        }
    }
    static void Tent_UvOf(MTexture s, Vector2[] uv, int at)
    {
        float num = 1f / (float)s.Texture.Texture.Width;
        float num2 = 1f / (float)s.Texture.Texture.Height;
        uv[at] = new Vector2((float)s.ClipRect.Left * num, (float)s.ClipRect.Top * num2);
        uv[at + 1] = new Vector2((float)s.ClipRect.Right * num, (float)s.ClipRect.Top * num2);
        uv[at + 2] = new Vector2((float)s.ClipRect.Left * num, (float)s.ClipRect.Bottom * num2);
        uv[at + 3] = new Vector2((float)s.ClipRect.Right * num, (float)s.ClipRect.Bottom * num2);
    }

    static void Tent_Render(ReflectionTentacles t)
    {
        if (t.vertexCount <= 0) return;
        if (tentDrawn == t && tentDrawnAt == Engine.FrameCounter) { tentDrawn = null; return; }      // drawn with the layer before it
        TentNote c; if (!tentNotes.TryGetValue(t, out c) || !c.noted) return;
        Matrix m = (t.Scene as Level).Camera.Matrix;
        Viewport vp = Engine.Graphics.GraphicsDevice.Viewport;
        Matrix inv = Matrix.Invert(m);
        Vector2 a = Vector2.Transform(Vector2.Zero, inv), b = Vector2.Transform(new Vector2(vp.Width, 0f), inv), d = Vector2.Transform(new Vector2(0f, vp.Height), inv), e = Vector2.Transform(new Vector2(vp.Width, vp.Height), inv);
        float x0 = Math.Min(Math.Min(a.X, b.X), Math.Min(d.X, e.X)) - 2f, x1 = Math.Max(Math.Max(a.X, b.X), Math.Max(d.X, e.X)) + 2f;
        float y0 = Math.Min(Math.Min(a.Y, b.Y), Math.Min(d.Y, e.Y)) - 2f, y1 = Math.Max(Math.Max(a.Y, b.Y), Math.Max(d.Y, e.Y)) + 2f;
        long at = Cost.Now(); Texture2D sheet = t.arms[0][0].Texture.Texture;
        if ((parts2 & 64) != 0 && Batch_Open(Draw.SpriteBatch, m))
        {
            if (tentCheck && ++batchAsked % 31 == 0) Tent_BatchCheck(t, c, sheet, m, x0, y0, x1, y1);
            Tent_Batch(t, c, sheet, x0, y0, x1, y1); Cost.Part("tentacles into the batch", at, c.count); return;
        }
        int n; fixed (VertexPositionColorTexture* pv = t.vertices) n = Tent_Write(t, c, pv, x0, y0, x1, y1, tentCheck ? tentKept : null);
        if (tentCheck) Tent_Check(t, c, n, x0, y0, x1, y1);
        VertexPositionColorTexture[] v = t.vertices; Texture2D tex = t.arms[0][0].Texture.Texture;
        // the next layer, when the level draws nothing between the two: one draw for both
        ReflectionTentacles next = Tent_Next(t); TentNote cn;
        if (next != null && next.vertexCount > 0 && next.arms[0][0].Texture.Texture == tex && tentNotes.TryGetValue(next, out cn) && cn.noted)
        {
            int n2; fixed (VertexPositionColorTexture* pv = next.vertices) n2 = Tent_Write(next, cn, pv, x0, y0, x1, y1, tentCheck ? tentKept : null);
            if (tentCheck) Tent_Check(next, cn, n2, x0, y0, x1, y1);
            if (tentBoth.Length < n + n2) tentBoth = new VertexPositionColorTexture[t.vertices.Length + next.vertices.Length];
            Array.Copy(t.vertices, 0, tentBoth, 0, n); Array.Copy(next.vertices, 0, tentBoth, n, n2);
            v = tentBoth; n += n2; tentDrawn = next; tentDrawnAt = Engine.FrameCounter;
        }
        at = Cost.Part("tentacle vertices", at, n);
        if (n > 0)
        {
            GameplayRenderer.End(); at = Cost.Part("tentacles: sprites before them", at);
            Engine.Graphics.GraphicsDevice.Textures[0] = tex;
            GFX.DrawVertices(m, v, n, GFX.FxTexture); Cost.Part("tentacles draw", at, n);
            GameplayRenderer.Begin();
        }
    }
    // Part 64 of CEL_FAST2: the tentacles' quads into the level's batch of sprites, in their place in its order, instead of the batch's end, a draw of
    // their own and a new batch for each layer or two. A sprite's four corners are two triangles along the same diagonal as Quad's (its corners
    // a, b, d, c), with the same texture, colour, blending and matrix. Part 128 the same for the water (Fast.cs), 256 for the
    // lightnings' lines (Idle.cs)
    static void Tent_Batch(ReflectionTentacles t, TentNote c, Texture2D sheet, float x0, float y0, float x1, float y1)
    {
        SpriteBatch b = Draw.SpriteBatch; int from = b.numSprites; Batch_Room(b, c.count * 11); int n;
        fixed (void* to = &b.vertexInfo[from]) n = Tent_Write(t, c, (VertexPositionColorTexture*)to, x0, y0, x1, y1, null, true) / 4;
        Texture2D[] of = b.textureInfo; for (int i = from; i < from + n; i++) of[i] = sheet; b.numSprites = from + n;
    }
    static void Tent_BatchCheck(ReflectionTentacles t, TentNote c, Texture2D sheet, Matrix m, float x0, float y0, float x1, float y1)
    {
        Batch_Check("tentacles", () => { int k; fixed (VertexPositionColorTexture* pv = t.vertices) k = Tent_Write(t, c, pv, x0, y0, x1, y1, null); Engine.Graphics.GraphicsDevice.Textures[0] = sheet; if (k > 0) GFX.DrawVertices(m, t.vertices, k, GFX.FxTexture); }, () => Tent_Batch(t, c, sheet, x0, y0, x1, y1));
    }
    static bool Batch_Open(SpriteBatch b, Matrix m) { return b.beginCalled && b.sortMode == SpriteSortMode.Deferred && b.customEffect == null && b.blendState == BlendState.AlphaBlend && b.transformMatrix == m; }
    // as PushSprite makes room
    static void Batch_Room(SpriteBatch b, int more)
    {
        int n = b.numSprites + more + 1; if (n <= b.vertexInfo.Length) return; n += 2048;
        Array.Resize(ref b.vertexInfo, n); Array.Resize(ref b.textureInfo, n); Array.Resize(ref b.spriteInfos, n); Array.Resize(ref b.sortedSpriteInfos, n);
    }
    // CEL_TENTCHECK: both ways onto the same colour, every 31st time, and the pixels that differ
    static readonly Dictionary<string, int> batchOf = new Dictionary<string, int>();
    static VirtualRenderTarget batchA, batchB; static Color[] batchPa, batchPb; static int batchAsked, batchChecks; static long batchDiffer, batchPixels, batchTouched; static int batchWorst;
    static void Batch_Check(string what, Action alone, Action batch)
    {
        GraphicsDevice gd = Engine.Instance.GraphicsDevice; int w = GameplayBuffers.Gameplay.Width, h = GameplayBuffers.Gameplay.Height; GameplayRenderer.End(); RenderTargetBinding[] was = gd.GetRenderTargets();
        if (batchA == null || batchA.IsDisposed) { batchA = VirtualContent.CreateRenderTarget("pnd-batch-a", w, h); batchB = VirtualContent.CreateRenderTarget("pnd-batch-b", w, h); batchPa = new Color[w * h]; batchPb = new Color[w * h]; }
        var under = new Color(37, 201, 90, 255);
        gd.SetRenderTarget(batchA); gd.Clear(under); GameplayRenderer.Begin(); GameplayRenderer.End(); alone();
        gd.SetRenderTarget(batchB); gd.Clear(under); GameplayRenderer.Begin(); batch(); GameplayRenderer.End();
        ((RenderTarget2D)batchA).GetData(batchPa); ((RenderTarget2D)batchB).GetData(batchPb); gd.SetRenderTargets(was); GameplayRenderer.Begin();
        for (int i = 0; i < batchPa.Length; i++)
        {
            Color p = batchPa[i], q = batchPb[i]; if (p != under) batchTouched++; if (p == q) continue;
            batchDiffer++; batchWorst = Math.Max(batchWorst, Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))));
        }
        int had; batchOf.TryGetValue(what, out had); batchOf[what] = had + 1;
        batchPixels += batchPa.Length; if (++batchChecks % 20 == 0) Console.Error.WriteLine("batch check: " + batchChecks + " pictures (" + string.Join(", ", System.Linq.Enumerable.Select(batchOf, p => p.Key + " " + p.Value)) + "), " + batchPixels + " pixels, " + batchTouched + " drawn on, " + batchDiffer + " differ, by at most " + batchWorst + " of 255");
    }

    static ReflectionTentacles tentDrawn; static ulong tentDrawnAt;
    static VertexPositionColorTexture[] tentBoth = new VertexPositionColorTexture[0];

    // the entity the level draws after t, if it is tentacles: the level's list is in the order it draws, and those not visible draw nothing
    static ReflectionTentacles Tent_Next(ReflectionTentacles t)
    {
        List<Entity> l = t.Scene.Entities.entities;
        int i = l.IndexOf(t); if (i < 0) return null;
        for (int j = i + 1; j < l.Count; j++) if (l[j].Visible) return l[j] as ReflectionTentacles;
        return null;
    }

    // the sine between two entries of a table of 4096 a turn, off by at most 3e-7 (2e-6 of a pixel of an arm's sway) and its argument's rounding, which the game's has too
    static readonly float[] tentSines = Tent_Sines();
    static float[] Tent_Sines() { var t = new float[4098]; for (int i = 0; i < t.Length; i++) t[i] = (float)Math.Sin(i * (Math.PI * 2 / 4096)); return t; }
    static float Tent_Sin(float a)
    {
        double x = a * (4096 / (Math.PI * 2)); int i = (int)x; if (x < 0.0) i--; float f = (float)(x - i); i &= 4095;
        float p = tentSines[i]; return p + (tentSines[i + 1] - p) * f;
    }

    // the vertices of the tentacles whose box reaches x0..x1, y0..y1 (all of them with an empty box), from the start of v
    static int Tent_Write(ReflectionTentacles t, TentNote c, VertexPositionColorTexture* pv, float x0, float y0, float x1, float y1, bool[] kept, bool four = false)
    {
        Vector2 outwards = c.outwards;
        Vector2 vector = -outwards.Perpendicular();
        Color color = c.color; float time = c.time; bool all = x0 > x1, table = (parts2 & 32) != 0;
        int n = 0;
        for (int i = 0; i < c.count; i++)
        {
            Vector2 position = c.pos[i];
            float width = t.tentacles[i].Width, wave = t.tentacles[i].WaveOffset;
            Vector2 vector2 = vector * (width * 0.5f + 2f);
            float num = t.tentacles[i].Length / 10f;
            num += Calc.YoYo(c.lerp[i]) * 6f;
            if (!all)
            {
                Vector2 f1 = position + vector2, f2 = position + vector2 * 1.5f - outwards * 240f, f3 = position - vector2 * 1.5f - outwards * 240f, f4 = position - vector2;
                float fx0 = Math.Min(Math.Min(f1.X, f2.X), Math.Min(f3.X, f4.X)), fx1 = Math.Max(Math.Max(f1.X, f2.X), Math.Max(f3.X, f4.X));
                float fy0 = Math.Min(Math.Min(f1.Y, f2.Y), Math.Min(f3.Y, f4.Y)), fy1 = Math.Max(Math.Max(f1.Y, f2.Y), Math.Max(f3.Y, f4.Y));
                bool show = fx1 >= x0 && fx0 <= x1 && fy1 >= y0 && fy0 <= y1;
                if (!show)
                {
                    Vector2 end = position + outwards * (num * 10f); float r = width * 0.5f + 2f + 43f;
                    show = Math.Max(position.X, end.X) + r >= x0 && Math.Min(position.X, end.X) - r <= x1 && Math.Max(position.Y, end.Y) + r >= y0 && Math.Min(position.Y, end.Y) - r <= y1;
                }
                if (!show) { if (kept != null) for (int q = 0; q < 11; q++) kept[i * 11 + q] = false; continue; }
            }
            int u = i * 44;
            Vector2 qa = position + vector2, qb = position + vector2 * 1.5f - outwards * 240f, qc = position - vector2 * 1.5f - outwards * 240f, qd = position - vector2;
            fixed (Vector2* uv = c.uv) Tent_Q(pv, ref n, qa.X, qa.Y, qb.X, qb.Y, qc.X, qc.Y, qd.X, qd.Y, uv + u, color, x0, y0, x1, y1, kept, i * 11, four);
            // the arm, in the game's sums one coordinate at a time
            float vx = vector.X, vy = vector.Y, ox = outwards.X * num, oy = outwards.Y * num, tw = time * wave, w3 = wave * 3f;
            float v3x = position.X, v3y = position.Y, v4x = vector2.X, v4y = vector2.Y;
            fixed (Vector2* uv = c.uv)
                for (int j = 1; j <= 10; j++)
                {
                    float a = tw * tentPow[j] * 2f + (w3 + tentJ05[j]), sin = table ? Tent_Sin(a) : (float)Math.Sin(a);
                    float v6x = v3x + ox + vx * sin * tentNum5[j], v6y = v3y + oy + vy * sin * tentNum5[j];
                    float v7x = vector2.X * tentOne[j], v7y = vector2.Y * tentOne[j];
                    Tent_Q(pv, ref n, v6x - v7x, v6y - v7y, v3x - v4x, v3y - v4y, v3x + v4x, v3y + v4y, v6x + v7x, v6y + v7y, uv + u + j * 4, color, x0, y0, x1, y1, kept, i * 11 + j, four);
                    v3x = v6x; v3y = v6y; v4x = v7x; v4y = v7y;
                }
        }
        return n;
    }

    static void Tent_Q(VertexPositionColorTexture* v, ref int n, float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy, Vector2* uv, Color color, float x0, float y0, float x1, float y1, bool[] kept, int q, bool four)
    {
        bool show = x0 > x1 || !(ax < x0 && bx < x0 && cx < x0 && dx < x0 || ax > x1 && bx > x1 && cx > x1 && dx > x1 || ay < y0 && by < y0 && cy < y0 && dy < y0 || ay > y1 && by > y1 && cy > y1 && dy > y1);
        if (kept != null) kept[q] = show;
        if (!show) return;
        VertexPositionColorTexture* w = v + n; n += four ? 4 : 6;
        w[0].Position.X = ax; w[0].Position.Y = ay; w[0].Position.Z = 0f; w[0].Color = color; w[0].TextureCoordinate = uv[0];
        w[1].Position.X = bx; w[1].Position.Y = by; w[1].Position.Z = 0f; w[1].Color = color; w[1].TextureCoordinate = uv[1];
        w[2].Position.X = dx; w[2].Position.Y = dy; w[2].Position.Z = 0f; w[2].Color = color; w[2].TextureCoordinate = uv[2];
        if (four) { w[3].Position.X = cx; w[3].Position.Y = cy; w[3].Position.Z = 0f; w[3].Color = color; w[3].TextureCoordinate = uv[3]; return; }
        w[3] = w[2];
        w[4] = w[1];
        w[5].Position.X = cx; w[5].Position.Y = cy; w[5].Position.Z = 0f; w[5].Color = color; w[5].TextureCoordinate = uv[3];
    }
    // a quad as Quad writes it, unless its corners are all on one side of the view

    // CEL_TENTCHECK=1: the game's own vertices (its UpdateVertices and Quad, as they are) against those drawn
    static readonly bool tentCheck = Environment.GetEnvironmentVariable("CEL_TENTCHECK") == "1";
    static bool[] tentKept = new bool[1100];
    static VertexPositionColorTexture[] tentRef = new VertexPositionColorTexture[0];
    static long tcDrawn, tcDiffer, tcLeft, tcLeftIn, tcTentacles, tcKept; static int tcFrames;
    static float tcOff;
    static void Tent_Check(ReflectionTentacles t, TentNote c, int n, float x0, float y0, float x1, float y1)
    {
        if (tentRef.Length < t.vertices.Length) tentRef = new VertexPositionColorTexture[t.vertices.Length];
        int m = Tent_Game(t, c, tentRef);
        int k = 0;
        for (int i = 0; i < c.count; i++)
        {
            tcTentacles++; bool any = false;
            for (int qd = 0; qd < 11; qd++)
            {
                int r0 = (i * 11 + qd) * 6;
                if (tentKept[i * 11 + qd])
                {
                    any = true;
                    for (int q = 0; q < 6; q++, k++) { tcDrawn++; var x = t.vertices[k]; var y = tentRef[r0 + q]; tcOff = Math.Max(tcOff, Math.Max(Math.Abs(x.Position.X - y.Position.X), Math.Abs(x.Position.Y - y.Position.Y))); if (x.Position != y.Position || x.TextureCoordinate != y.TextureCoordinate || x.Color != y.Color) tcDiffer++; }
                }
                else
                    for (int q = 0; q < 6; q += 3)
                    {
                        tcLeft++; Vector3 p = tentRef[r0 + q].Position, r = tentRef[r0 + q + 1].Position, s = tentRef[r0 + q + 2].Position;
                        if (Math.Max(p.X, Math.Max(r.X, s.X)) >= x0 + 2f && Math.Min(p.X, Math.Min(r.X, s.X)) <= x1 - 2f && Math.Max(p.Y, Math.Max(r.Y, s.Y)) >= y0 + 2f && Math.Min(p.Y, Math.Min(r.Y, s.Y)) <= y1 - 2f) tcLeftIn++;
                    }
            }
            if (any) tcKept++;
        }
        if (k != n || m != c.count * 66) tcDiffer += 1000000;
        if (++tcFrames % 2400 == 0) Console.Error.WriteLine("tentacle check: " + tcTentacles + " tentacles, " + tcKept + " drawn; " + tcDrawn + " vertices drawn, " + tcDiffer + " differ from the game's, by at most " + tcOff + " pixels; " + tcLeft + " triangles left out, " + tcLeftIn + " of them reach the view");
    }

    // ReflectionTentacles.UpdateVertices and Quad of the game, into v
    static int Tent_Game(ReflectionTentacles t, TentNote c, VertexPositionColorTexture[] v)
    {
        Vector2 outwards = c.outwards;
        Vector2 vector = -outwards.Perpendicular();
        int n = 0;
        for (int i = 0; i < t.tentacleCount; i++)
        {
            Vector2 position = c.pos[i];
            Vector2 vector2 = vector * (t.tentacles[i].Width * 0.5f + 2f);
            MTexture[] array = t.arms[t.tentacles[i].TexIndex];
            Tent_GameQuad(v, ref n, position + vector2, position + vector2 * 1.5f - outwards * 240f, position - vector2 * 1.5f - outwards * 240f, position - vector2, t.fillers[t.tentacles[i].FillerTexIndex], c.color);
            Vector2 vector3 = position;
            Vector2 vector4 = vector2;
            float num = t.tentacles[i].Length / 10f;
            num += Calc.YoYo(c.lerp[i]) * 6f;
            for (int j = 1; j <= 10; j++)
            {
                float num2 = (float)j / 10f;
                float num3 = c.time * t.tentacles[i].WaveOffset * (float)Math.Pow(1.100000023841858, j) * 2f;
                float num4 = t.tentacles[i].WaveOffset * 3f + (float)j * 0.05f;
                float num5 = 2f + 4f * num2;
                Vector2 vector5 = vector * (float)Math.Sin(num3 + num4) * num5;
                Vector2 vector6 = vector3 + outwards * num + vector5;
                Vector2 vector7 = vector2 * (1f - num2);
                Tent_GameQuad(v, ref n, vector6 - vector7, vector3 - vector4, vector3 + vector4, vector6 + vector7, array[j - 1], c.color);
                vector3 = vector6;
                vector4 = vector7;
            }
        }
        return n;
    }
    static void Tent_GameQuad(VertexPositionColorTexture[] v, ref int n, Vector2 a, Vector2 b, Vector2 c, Vector2 d, MTexture subtexture, Color color)
    {
        float num = 1f / (float)subtexture.Texture.Texture.Width;
        float num2 = 1f / (float)subtexture.Texture.Texture.Height;
        Vector2 textureCoordinate = new Vector2((float)subtexture.ClipRect.Left * num, (float)subtexture.ClipRect.Top * num2);
        Vector2 textureCoordinate2 = new Vector2((float)subtexture.ClipRect.Right * num, (float)subtexture.ClipRect.Top * num2);
        Vector2 textureCoordinate3 = new Vector2((float)subtexture.ClipRect.Left * num, (float)subtexture.ClipRect.Bottom * num2);
        Vector2 textureCoordinate4 = new Vector2((float)subtexture.ClipRect.Right * num, (float)subtexture.ClipRect.Bottom * num2);
        v[n].Color = color; v[n].Position = new Vector3(a, 0f); v[n++].TextureCoordinate = textureCoordinate;
        v[n].Color = color; v[n].Position = new Vector3(b, 0f); v[n++].TextureCoordinate = textureCoordinate2;
        v[n].Color = color; v[n].Position = new Vector3(d, 0f); v[n++].TextureCoordinate = textureCoordinate3;
        v[n].Color = color; v[n].Position = new Vector3(d, 0f); v[n++].TextureCoordinate = textureCoordinate3;
        v[n].Color = color; v[n].Position = new Vector3(b, 0f); v[n++].TextureCoordinate = textureCoordinate2;
        v[n].Color = color; v[n].Position = new Vector3(c, 0f); v[n++].TextureCoordinate = textureCoordinate4;
    }
}
