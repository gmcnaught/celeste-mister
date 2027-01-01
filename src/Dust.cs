// Dust.cs: parts 67108864, 134217728 and 268435456 of CEL_FAST, the dust creatures of the Celestial Resort (DustGraphic:
// the static spinners, those on tracks and those that turn), up to 250 in a room of Mr. Oshiro's chase on the roof.
// Measured on a MiSTer (320 x 240), 20 s in roof02 (163 creatures): frames over 20 ms 173 before, 8 with them.
//
// 67108864: a creature puts out its spikes when it first comes into view (AddDustNodesIfInCamera, at most 25 a frame). With
// autoExpandDust (the static spinners) each of its four spikes asks twice whether another static spinner is beside it,
// Scene.CollideCheck<DustStaticSpinner>, which tries the colliders of every static spinner in the room: in roof02 some 1,300
// colliders a creature, 2 to 3 ms, so a room's first frames and those that scroll new dust into view took 12 to 26 ms of
// update. Here only the spinners near the box are tried, the same answer: a static spinner's collider (a circle of 6 and a
// box of 16 x 4 around its position) reaches 8 pixels from its position, and those whose position is more than 16 from the
// box are passed over. The rest, random choices included, is the game's own, in its order.
//
// 134217728 (with 2, the sprites): a creature's sprites written as Fast's Put writes them, a sine and cosine for the two
// sprites of a spike (they turn by r and -r) instead of one for each.
//
// 268435456 (with 2): each creature was drawn twice a frame with the same sprites, once into TempA, which the outlines are made
// from (DustEdges.BeforeRender), and once into the level's picture, up to nine turned sprites each (roof02: about 1,000 a
// time, 3 ms of the game's thread the second time, most of it in the driver). Here they are drawn once, into a target of
// their own (dustBody), in the order the level draws its entities; TempA gets that target and the rest of the dust (the
// outlines' shader reads only TempA's alpha, the largest of four neighbours', and alpha does not depend on the order things
// are drawn in), and the level's picture gets it in place of the first creature, the others drawing nothing. That is the
// same picture where nothing else is drawn among them that reaches a creature drawn after it: the creatures' depth (-50) is
// that of the spikes that wake as dust (TriggerSpikes), and where one reaches a creature on either side of it in the order,
// or anything else is drawn among them, or fewer than 16 are in sight (a target of their own costs about as much as drawing
// 16 again), they are drawn one by one, as before.
//
// CEL_DUSTCHECK=1 asks the game's question beside each spinner too, draws each sprite of 134217728 as Put does, and every 30th
// frame drawn once reads back TempA against TempA drawn as the game draws it (alpha), and the entities from the first creature
// to the last drawn as the level draws them against the same with the creatures from dustBody, onto two colours; every 600
// frames the counts of answers, sprites, alphas and pixels that differ, and why frames were drawn one by one.
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Celeste;
using Monocle;

public static unsafe partial class Fast
{
    static readonly bool dustCheck = Environment.GetEnvironmentVariable("CEL_DUSTCHECK") == "1";
    static int dustAsked, dustDiffer;

    static void InstallDust()
    {
        if ((parts & 67108864) != 0) Swap(typeof(DustGraphic), "AddDustNodesIfInCamera", nameof(Dust_Establish));
        if ((parts & 134217730) == 134217730) Swap(typeof(DustGraphic), "Render", nameof(Dust_Render));
    }

    // ---- the spikes, as the game puts them out
    static void Dust_Establish(DustGraphic g)
    {
        if (g.nodes.Count > 0 || !g.InView || DustEdges.DustGraphicEstabledCounter > 25 || g.Estableshed) return;
        Calc.PushRandom(g.randomSeed);
        Entity e = g.Entity; Scene s = e.Scene; int x = (int)e.X, y = (int)e.Y;
        Vector2 v = new Vector2(1f, 1f).SafeNormalize();
        Dust_Node(g, new Vector2(0f - v.X, 0f - v.Y), g.ignoreSolids || !s.CollideCheck<Solid>(new Rectangle(x - 8, y - 8, 8, 8)));
        Dust_Node(g, new Vector2(v.X, 0f - v.Y), g.ignoreSolids || !s.CollideCheck<Solid>(new Rectangle(x, y - 8, 8, 8)));
        Dust_Node(g, new Vector2(0f - v.X, v.Y), g.ignoreSolids || !s.CollideCheck<Solid>(new Rectangle(x - 8, y, 8, 8)));
        Dust_Node(g, new Vector2(v.X, v.Y), g.ignoreSolids || !s.CollideCheck<Solid>(new Rectangle(x, y, 8, 8)));
        List<DustGraphic.Node> n = g.nodes;
        if (n[0].Enabled || n[2].Enabled) g.Position.X -= 1f;
        if (n[1].Enabled || n[3].Enabled) g.Position.X += 1f;
        if (n[0].Enabled || n[1].Enabled) g.Position.Y -= 1f;
        if (n[2].Enabled || n[3].Enabled) g.Position.Y += 1f;
        int on = 0; for (int i = 0; i < n.Count; i++) if (n[i].Enabled) on++;
        g.eyesMoveByRotation = on < 4;
        if (g.autoControlEyes && g.eyesExist && g.eyesMoveByRotation)
        {
            g.eyeLookRange = Vector2.Zero;
            if (n[0].Enabled) g.eyeLookRange += new Vector2(-1f, -1f).SafeNormalize();
            if (n[1].Enabled) g.eyeLookRange += new Vector2(1f, -1f).SafeNormalize();
            if (n[2].Enabled) g.eyeLookRange += new Vector2(-1f, 1f).SafeNormalize();
            if (n[3].Enabled) g.eyeLookRange += new Vector2(1f, 1f).SafeNormalize();
            if (on > 0 && g.eyeLookRange.Length() > 0f) { g.eyeLookRange /= (float)on; g.eyeLookRange = g.eyeLookRange.SafeNormalize(); }
            g.EyeTargetDirection = (g.EyeDirection = g.eyeLookRange);
        }
        if (g.eyesExist)
        {
            g.blink = new Coroutine(g.BlinkRoutine());
            List<MTexture> eyes = GFX.Game.GetAtlasSubtextures(DustStyles.Get(g.Scene).EyeTextures);
            g.eyeTexture = eyes[g.eyeTextureIndex % eyes.Count];
            g.Entity.Scene.Add(g.eyes = new DustGraphic.Eyeballs(g));
        }
        DustEdges.DustGraphicEstabledCounter++;
        g.Estableshed = true;
        if (g.OnEstablish != null) g.OnEstablish();
        Calc.PopRandom();
    }

    static void Dust_Node(DustGraphic g, Vector2 angle, bool enabled)
    {
        Vector2 k = new Vector2(1f, 1f);
        if (g.autoExpandDust)
        {
            Entity e = g.Entity; Scene s = g.Scene; int sx = Math.Sign(angle.X), sy = Math.Sign(angle.Y);
            e.Collidable = false;
            Rectangle a = new Rectangle((int)(e.X - 4f + (float)(sx * 16)), (int)(e.Y - 4f + (float)(sy * 4)), 8, 8);
            if (s.CollideCheck<Solid>(a) || Dust_Beside(s, a)) k.X = 5f;
            Rectangle b = new Rectangle((int)(e.X - 4f + (float)(sx * 4)), (int)(e.Y - 4f + (float)(sy * 16)), 8, 8);
            if (s.CollideCheck<Solid>(b) || Dust_Beside(s, b)) k.Y = 5f;
            e.Collidable = true;
        }
        DustGraphic.Node node = new DustGraphic.Node();
        node.Base = Calc.Random.Choose(GFX.Game.GetAtlasSubtextures("danger/dustcreature/base"));
        node.Overlay = Calc.Random.Choose(GFX.Game.GetAtlasSubtextures("danger/dustcreature/overlay"));
        node.Rotation = Calc.Random.NextFloat(MathF.PI * 2f);
        node.Angle = angle * k;
        node.Enabled = enabled;
        g.nodes.Add(node);
        if (angle.X < 0f) g.LeftNodes.Add(node); else g.RightNodes.Add(node);
        if (angle.Y < 0f) g.TopNodes.Add(node); else g.BottomNodes.Add(node);
    }

    // Scene.CollideCheck<DustStaticSpinner>(r), trying only the spinners whose position is within 16 pixels of r
    static bool Dust_Beside(Scene s, Rectangle r)
    {
        List<Entity> l = s.Tracker.Entities[typeof(DustStaticSpinner)]; bool hit = false;
        float x0 = r.Left - 16, x1 = r.Right + 16, y0 = r.Top - 16, y1 = r.Bottom + 16;
        for (int i = 0; i < l.Count; i++)
        {
            Entity e = l[i]; float px = e.Position.X, py = e.Position.Y;
            if (px < x0 || px > x1 || py < y0 || py > y1 || !e.Collidable) continue;
            if (e.Collider != null && e.Collider.Collide(r)) { hit = true; break; }
        }
        if (dustCheck) { dustAsked++; if (hit != s.CollideCheck<DustStaticSpinner>(r)) dustDiffer++; }
        return hit;
    }


    // ---- 268435456: the creatures drawn once
    static VirtualRenderTarget dustBody; static readonly List<DustGraphic> dustRun = new List<DustGraphic>(); static int dustNext;
    static DustGraphic dustFirst; static bool dustOnce, dustDrawn, dustRef; public static bool dustInGameplay; static Vector2 dustCamera; static List<Rectangle> dustParts; static float dustReach = -1f;
    static int dustFrames, dustOnceFrames, dustLost, dustLastFrames;

    // DustEdges.BeforeRender's drawing into TempA (CelestePatches), its parts found: the creatures into dustBody when they can be
    // drawn from it into the level's picture, and from it into TempA with the rest of the dust (the outlines' shader reads only
    // the alpha of TempA, which does not depend on the order things are drawn in)
    public static void DustEdgesDraw(DustEdges d, List<Component> edges, Vector2 camera, List<Rectangle> parts)
    {
        GraphicsDevice gd = Engine.Instance.GraphicsDevice; Level level = (Level)d.Scene; Matrix m = level.Camera.Matrix; SpriteBatch b = Draw.SpriteBatch;
        dustFrames++; dustDrawn = false; dustNext = 0; long at = Cost.Now(); dustOnce = (Fast.parts & 268435458) == 268435458 && Dust_Plan(level); at = Cost.Part("dust plan", at, dustRun.Count); dustCamera = camera; dustParts = parts;
        if (dustOnce)
        {
            dustOnceFrames++;
            if (dustBody == null || dustBody.IsDisposed || dustBody.Width != GameplayBuffers.TempA.Width || dustBody.Height != GameplayBuffers.TempA.Height) { dustBody?.Dispose(); dustBody = VirtualContent.CreateRenderTarget("pnd-dust", GameplayBuffers.TempA.Width, GameplayBuffers.TempA.Height); }
            gd.SetRenderTarget(dustBody); gd.Clear(Color.Transparent);
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, m);
            at = Cost.Part("dust target", at); foreach (DustGraphic g in dustRun) Dust_Draw(g, b);
            at = Cost.Part("dust sprites", at, dustRun.Count); b.End(); at = Cost.Part("dust sprites to the driver", at);
        }
        gd.SetRenderTarget(GameplayBuffers.TempA); gd.Clear(Color.Transparent);
        b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, m);
        if (dustOnce) foreach (Rectangle r in parts) b.Draw((RenderTarget2D)dustBody, camera + new Vector2(r.X, r.Y), r, Color.White);
        foreach (Component e in edges)
        {
            var edge = (DustEdge)e; if (!edge.Visible || !edge.Entity.Visible) continue;
            if ((parts2 & 8) != 0 && edge.RenderDust.Target is DustGraphic far && !Dust_In(far)) continue;      // it would draw nothing
            if (dustOnce && edge.RenderDust.Target is DustGraphic g && Dust_InRun(edge.Entity, g)) continue;
            edge.RenderDust();
        }
        at = Cost.Part("dust edges", at, edges.Count); b.End(); Cost.Part("dust edges to the driver", at);
        if (dustCheck && dustOnce && dustFrames % 30 == 0) Dust_CheckOnce(level, edges, m);
    }

    // the creatures in the order the level draws its entities. What else is drawn among them (spikes that wake as dust) keeps its
    // place against them where it may overlap one: the picture of them all goes in place of the first if nothing among them
    // reaches a creature after it, in place of the last if nothing reaches one before it
    static readonly List<int> dustRunAt = new List<int>(); static bool dustAtLast;
    // DustGraphic.InView, which takes four points through the camera's matrix each time it is asked (d-11 of the Summit: 340 creatures, four
    // times a frame): the camera's edges once until the camera moves. Part 8 of CEL_FAST2
    static Camera seenBy; static Vector2 seenAt, seenZoom, seenFrom; static float seenAngle, seenL, seenT, seenR, seenB; static long dustSeen, dustSeenWrong;
    static void Dust_Edges(Camera c)
    {
        if ((object)c == (object)seenBy && c.position == seenAt && c.zoom == seenZoom && c.origin == seenFrom && c.angle == seenAngle) return;
        seenBy = c; seenAt = c.position; seenZoom = c.zoom; seenFrom = c.origin; seenAngle = c.angle; seenL = c.Left; seenT = c.Top; seenR = c.Right; seenB = c.Bottom;
    }
    static bool Dust_At(Vector2 p) { return !(p.X + 16f < seenL) && !(p.Y + 16f < seenT) && !(p.X - 16f > seenR) && !(p.Y - 16f > seenB); }
    public static bool Dust_In(DustGraphic g)
    {
        if ((parts2 & 8) == 0) return g.InView;
        Entity e = g.Entity; Dust_Edges(((Level)e.Scene).Camera); bool now = Dust_At(e.Position);
        if (dustCheck) { dustSeen++; if (now != g.InView) dustSeenWrong++; if (dustSeen % 200000 == 0) Console.Error.WriteLine("dust in view: " + dustSeen + " asked, wrong " + dustSeenWrong); }
        return now;
    }
    static bool Dust_Plan(Level level)
    {
        dustRun.Clear(); dustRunAt.Clear(); dustFirst = null;
        List<Entity> l = level.Entities.entities; int first = -1, last = -1; bool quick = (parts2 & 8) != 0; if (quick) Dust_Edges(level.Camera);
        for (int i = 0; i < l.Count; i++)
        {
            Entity e = l[i]; if (!e.Visible || quick && !Dust_At(e.Position)) continue;      // (a creature is in sight by its entity's position; what is none is passed over here)
            DustEdge edge; DustGraphic g = Dust_Only(e, out edge); if (g == null || !g.Visible || !Dust_In(g)) continue;      // out of sight one draws nothing
            if (edge == null || !edge.Visible || edge.RenderDust.Target != g) return Dust_Why("its outline is not drawn");
            dustRun.Add(g); dustRunAt.Add(i); if (first < 0) first = i; last = i;
        }
        if (dustRun.Count < 16) return Dust_Why("fewer than 16 creatures in sight");      // a target of their own costs about as much as drawing 16 again
        bool before = false, after = false;      // something among them reaches a creature before it, after it
        for (int i = first + 1, next = 1; i < last; i++)
        {
            if (next < dustRunAt.Count && dustRunAt[next] == i) { next++; continue; }      // in the run
            Entity e = l[i]; if (!e.Visible) continue;
            DustEdge edge; if (Dust_Only(e, out edge) != null) continue;      // in the run, or draws nothing
            var s = e as TriggerSpikes; if (s == null || s.GetType() != typeof(TriggerSpikes)) return Dust_Why("among them " + e.GetType().Name);
            float x0, y0, x1, y1; Dust_Spikes(s, out x0, out y0, out x1, out y1);
            for (int k = 0; k < dustRun.Count && !(before && after); k++) if (Dust_Reaches(dustRun[k], x0, y0, x1, y1)) { if (dustRunAt[k] < i) before = true; else after = true; }
            if (before && after) return Dust_Why("spikes near creatures on both sides");
        }
        if (after) dustLastFrames++; dustAtLast = after; dustFirst = after ? dustRun[dustRun.Count - 1] : dustRun[0]; return true;
    }
    // what TriggerSpikes.Render draws: a tentacle at each spike not yet woken, along its row (DrawJustified from the row's side)
    static void Dust_Spikes(TriggerSpikes s, out float x0, out float y0, out float x1, out float y1)
    {
        float t = 0f; foreach (MTexture m in s.tentacleTextures) t = Math.Max(t, Math.Max(m.Width, m.Height) + new Vector2(m.DrawOffset.X, m.DrawOffset.Y).Length());
        Vector2 p = s.Position, q = p + new Vector2(Math.Abs(s.outwards.Y), Math.Abs(s.outwards.X)) * s.size;
        x0 = Math.Min(p.X, q.X) - t - 4f; y0 = Math.Min(p.Y, q.Y) - t - 4f; x1 = Math.Max(p.X, q.X) + t + 4f; y1 = Math.Max(p.Y, q.Y) + t + 4f;
    }
    // whether a creature's sprites may reach into the box
    static bool Dust_Reaches(DustGraphic g, float x0, float y0, float x1, float y1)
    {
        if (dustReach < 0f) foreach (string n in new[] { "center", "base", "overlay" }) foreach (MTexture t in GFX.Game.GetAtlasSubtextures("danger/dustcreature/" + n)) dustReach = Math.Max(dustReach, new Vector2(t.Width, t.Height).Length() / 2f);
        float r = (dustReach + 4f) * Math.Max(g.Scale, 1f) + 2f; Vector2 p = g.RenderPosition;
        return p.X + r >= x0 && p.X - r <= x1 && p.Y + r >= y0 && p.Y - r <= y1;
    }

    static readonly Dictionary<string, int> dustWhy = new Dictionary<string, int>();
    static bool Dust_Why(string why) { if (dustCheck) { dustWhy.TryGetValue(why, out int k); dustWhy[why] = k + 1; } return false; }
    // the creature of an entity that draws nothing but it (the static spinners, those on tracks and those that turn)
    // (and its outline's component; Entity.Get<T> takes some 7 us on the MiSTer)
    static DustGraphic Dust_Only(Entity e, out DustEdge edge)
    {
        edge = null; Type t = e.GetType(); if (t != typeof(DustStaticSpinner) && t != typeof(DustTrackSpinner) && t != typeof(DustRotateSpinner)) return null;
        DustGraphic found = null; List<Component> c = e.Components.components;
        for (int i = 0; i < c.Count; i++)
        {
            Component k = c[i]; var d = k as DustEdge; if (d != null) { if (edge == null) edge = d; continue; }
            if (!k.Visible) continue;
            var g = k as DustGraphic; if (g == null || found != null) return null; found = g;
        }
        return found;
    }
    // whether the plan took this creature: what Dust_Plan asks of the creatures it takes, without its look along the list
    static bool Dust_InRun(Entity e, DustGraphic g) { DustEdge edge; return e.Visible && Dust_Only(e, out edge) == g && g.Visible && Dust_In(g); }
    // from GameplayRenderer.Render's end (CelestePatches)
    public static void DustDone()
    {
        if (dustOnce && (!dustDrawn || dustNext != dustRun.Count)) dustLost++;
        if (dustOnce || dustRun.Count > 0) { dustOnce = false; dustRun.Clear(); dustRunAt.Clear(); dustFirst = null; }
        if (dustCheck && dustFrames % 600 == 0 && dustFrames > 0) Dust_Tell2();
    }

    static void Dust_Render(DustGraphic g)
    {
        // the level draws the creatures in the order of the plan: each of them in turn is passed over, the picture of them all in place of one
        if (dustOnce && dustInGameplay && !dustRef && dustNext < dustRun.Count && (object)dustRun[dustNext] == (object)g)
        {
            dustNext++;
            if (g == dustFirst && !dustDrawn) { dustDrawn = true; SpriteBatch b = Draw.SpriteBatch; foreach (Rectangle r in dustParts) b.Draw((RenderTarget2D)dustBody, dustCamera + new Vector2(r.X, r.Y), r, Color.White); }
            return;
        }
        if (!Dust_In(g)) return;
        if ((parts & 134217730) == 134217730 && !dustRef) Dust_Draw(g, Draw.SpriteBatch); else Dust_Draw0(g);
    }

    // the creature as the game draws it
    static void Dust_Draw0(DustGraphic g)
    {
        Vector2 p = g.RenderPosition; float k = g.Scale;
        foreach (DustGraphic.Node node in g.nodes) if (node.Enabled) { node.Base.DrawCentered(p + node.Angle * k, Color.White, k, node.Rotation); node.Overlay.DrawCentered(p + node.Angle * k, Color.White, k, 0f - node.Rotation); }
        g.center.DrawCentered(p, Color.White, k, g.timer);
    }

    // 134217728: the same, a sine and cosine for the two sprites of a spike, which turn by r and -r (sin(-r) = -sin r, cos(-r) = cos r)
    static void Dust_Draw(DustGraphic g, SpriteBatch b)
    {
        Vector2 p = g.RenderPosition; float k = g.Scale; List<DustGraphic.Node> nodes = g.nodes; bool own = (parts & 134217730) == 134217730;
        for (int i = 0; i < nodes.Count; i++)
        {
            DustGraphic.Node node = nodes[i]; if (!node.Enabled) continue;
            Vector2 at = p + node.Angle * k; float r = node.Rotation;
            if (r == 0f || !own) { node.Base.DrawCentered(at, Color.White, k, r); node.Overlay.DrawCentered(at, Color.White, k, 0f - r); continue; }
            float sin = (float)Math.Sin(r), cos = (float)Math.Cos(r);
            Dust_Sprite(b, node.Base, at, k, sin, cos); Dust_Sprite(b, node.Overlay, at, k, 0f - sin, cos);
        }
        float c = g.timer;
        if (c == 0f || !own) g.center.DrawCentered(p, Color.White, k, c); else Dust_Sprite(b, g.center, p, k, (float)Math.Sin(c), (float)Math.Cos(c));
    }

    // C4 → Tex → Put (Fast.cs) for a sprite that is turned, with its sine and cosine given
    static void Dust_Sprite(SpriteBatch b, MTexture m, Vector2 p, float k, float sin, float cos)
    {
        Vector2 o = m.Center; Rectangle r = m.ClipRect; Vector2 d = m.DrawOffset; Texture2D t = m.Texture.Texture;
        float px = p.X, py = p.Y, dx = (d.X - o.X) * k, dy = (d.Y - o.Y) * k, w = r.Width * k, h = r.Height * k;
        if (!b.beginCalled) throw new InvalidOperationException("Draw was called, but Begin has not yet been called. Begin must be called successfully before you can call Draw.");
        if ((object)t != (object)last) { perX = 1f / t.Width; perY = 1f / t.Height; last = t; }
        float u = r.X * perX, v = r.Y * perY, du = r.Width * perX, dv = r.Height * perY; int n = b.numSprites;
        if (b.sortMode != SpriteSortMode.Deferred || n >= b.vertexInfo.Length)
        {
            b.PushSprite(t, u, v, du, dv, px, py, w, h, Color.White, w == 0f ? 0f : -dx / w, h == 0f ? 0f : -dy / h, sin, cos, 0f, 0);
            return;
        }
        if (cull)
        {
            float rr = Math.Max(dx * dx, (dx + w) * (dx + w)) + Math.Max(dy * dy, (dy + h) * (dy + h));
            float ax = px < left ? left - px : px > right ? px - right : 0f, ay = py < top ? top - py : py > bottom ? py - bottom : 0f;
            if (ax * ax > rr || ay * ay > rr) { skipped++; return; }
        }
        float ex = cos * w, ey = sin * w, fx = -sin * h, fy = cos * h;
        float x0 = px + cos * dx - sin * dy, y0 = py + sin * dx + cos * dy, x1 = x0 + ex, y1 = y0 + ey, x2 = x0 + fx, y2 = y0 + fy, x3 = x1 + fx, y3 = y1 + fy;
        float ur = u + du, vb = v + dv; uint color = 0xFFFFFFFF;
        fixed (void* to = &b.vertexInfo[n])
        {
            float* q = (float*)to; uint* c = (uint*)to;
            q[0] = x0; q[1] = y0; q[2] = 0f; c[3] = color; q[4] = u; q[5] = v;
            q[6] = x1; q[7] = y1; q[8] = 0f; c[9] = color; q[10] = ur; q[11] = v;
            q[12] = x2; q[13] = y2; q[14] = 0f; c[15] = color; q[16] = u; q[17] = vb;
            q[18] = x3; q[19] = y3; q[20] = 0f; c[21] = color; q[22] = ur; q[23] = vb;
        }
        Texture2D[] of = b.textureInfo; if ((object)of[n] != (object)t) of[n] = t;
        b.numSprites = n + 1; drawn++;
        if (dustCheck) Dust_Compare(b, m, p, k, sin, cos, n);
    }

    // CEL_DUSTCHECK: the sprite again as Put makes it (FNA's own turn from the angle), compared and taken away
    static int dustSprites, dustSpritesDiffer;
    static void Dust_Compare(SpriteBatch b, MTexture m, Vector2 p, float k, float sin, float cos, int n)
    {
        if (n + 2 > b.vertexInfo.Length) return;
        float turn = (float)Math.Atan2(sin, cos); if ((float)Math.Sin(turn) != sin || (float)Math.Cos(turn) != cos) return;      // only where the angle gives back the same sine and cosine
        m.DrawCentered(p, Color.White, k, turn); if (b.numSprites != n + 2) { b.numSprites = n + 1; return; }
        dustSprites++; bool same = (object)b.textureInfo[n] == (object)b.textureInfo[n + 1];
        fixed (SpriteBatch.VertexPositionColorTexture4* a = &b.vertexInfo[n]) { uint* x = (uint*)a; for (int j = 0; j < 24 && same; j++) same = x[j] == x[24 + j]; }
        if (!same) dustSpritesDiffer++; b.numSprites = n + 1;
    }

    // CEL_DUSTCHECK, every 30th frame drawn once: (1) TempA's alpha against TempA drawn as the game draws it; (2) the entities from the
    // first creature to the last as the level draws them, the creatures from dustBody, against all of them as the game draws them,
    // onto grey and onto green
    static VirtualRenderTarget dustA, dustB; static Color[] dustPa, dustPb; static long dustPixels, dustAlphaDiffer, dustPicDiffer; static int dustChecks;
    static void Dust_CheckOnce(Level level, List<Component> edges, Matrix m)
    {
        GraphicsDevice gd = Engine.Instance.GraphicsDevice; SpriteBatch b = Draw.SpriteBatch; int w = GameplayBuffers.TempA.Width, h = GameplayBuffers.TempA.Height;
        if (dustA == null || dustA.IsDisposed) { dustA = VirtualContent.CreateRenderTarget("pnd-dust-a", w, h); dustB = VirtualContent.CreateRenderTarget("pnd-dust-b", w, h); dustPa = new Color[w * h]; dustPb = new Color[w * h]; }
        dustRef = true;
        gd.SetRenderTarget(dustA); gd.Clear(Color.Transparent);
        b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, m);
        foreach (Component e in edges) { var edge = (DustEdge)e; if (edge.Visible && edge.Entity.Visible) edge.RenderDust(); }
        b.End();
        ((RenderTarget2D)dustA).GetData(dustPa); ((RenderTarget2D)GameplayBuffers.TempA).GetData(dustPb);
        for (int i = 0; i < dustPa.Length; i++) if (dustPa[i].A != dustPb[i].A) dustAlphaDiffer++;
        foreach (Color under in new[] { new Color(128, 128, 128, 255), new Color(37, 201, 90, 255) })
        {
            gd.SetRenderTarget(dustA); gd.Clear(under);
            List<Entity> l = level.Entities.entities; int from = dustRunAt[0], to = dustRunAt[dustRunAt.Count - 1];
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, m);
            for (int i = from; i <= to; i++) { Entity e = l[i]; if (!e.Visible) continue; DustEdge edge; DustGraphic g = Dust_Only(e, out edge); if (g != null) { if (g.Visible && g.InView) Dust_Draw0(g); } else e.Render(); }
            b.End();
            gd.SetRenderTarget(dustB); gd.Clear(under);
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, null, m);
            for (int i = from; i <= to; i++)
            {
                Entity e = l[i]; if (!e.Visible) continue; DustEdge edge; DustGraphic g = Dust_Only(e, out edge);
                if (g == null) e.Render(); else if (g == dustFirst) foreach (Rectangle r in dustParts) b.Draw((RenderTarget2D)dustBody, dustCamera + new Vector2(r.X, r.Y), r, Color.White);
            }
            b.End();
            ((RenderTarget2D)dustA).GetData(dustPa); ((RenderTarget2D)dustB).GetData(dustPb);
            for (int i = 0; i < dustPa.Length; i++) if (dustPa[i] != dustPb[i]) dustPicDiffer++;
            dustPixels += dustPa.Length;
        }
        dustRef = false; dustChecks++;
    }
    static void Dust_Tell2()
    {
        Console.Error.WriteLine("dust check: " + dustAsked + " spinners beside asked, " + dustDiffer + " answers differ; " + dustSprites + " sprites, " + dustSpritesDiffer + " differ; "
            + dustOnceFrames + " of " + dustFrames + " frames drew the creatures once (" + dustLastFrames + " in place of the last), " + dustLost + " lost them or their order; " + dustChecks + " pictures checked, " + dustAlphaDiffer + " outline alphas and " + dustPicDiffer + " of " + dustPixels + " pixels differ; drawn one by one: " + string.Join(", ", System.Linq.Enumerable.Select(dustWhy, x => x.Key + " " + x.Value)));
    }
}
