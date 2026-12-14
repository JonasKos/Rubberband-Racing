using UnityEngine;
using Buf = RubberbandRacing.Track.StadiumBuilder.Buf;

namespace RubberbandRacing.Track
{
    /// <summary>Folded catch panels and their steelwork, fitted after the start has been picked.</summary>
    public static class CatchFence
    {
        const float Elbow = 2.57f, Top = 3.21f, Overhang = .52f;
        static readonly Vector3 Up = Vector3.up;
        static readonly Color Enamel = new Color(.115f, .16f, .22f, .47f);
        static readonly Color Metal = new Color(.39f, .48f, .57f, .64f);
        static readonly Color Silver = new Color(.7f, .79f, .85f, .68f);
        static readonly Color Amber = new Color(1f, .68f, .085f, .39f);

        // Check the entire bay in each gate's own frame. A distance to the nearest
        // track sample would miss gates on a bend, or across the loop seam.
        public static bool Clear(Vector3 a, Vector3 b, StadiumPlan.ArchPose[] gates)
        {
            for (int k = 0; k < gates.Length; k++)
            {
                var gate = gates[k];
                Vector3 u = a - gate.centre, v = b - gate.centre;
                float x = Vector3.Dot(u, gate.right), y = Vector3.Dot(v, gate.right);
                if (Mathf.Min(x,y) > gate.rightLeg + 3f || Mathf.Max(x,y) < -gate.left - 3f) continue;
                if (Mathf.Max(u.y,v.y) < -5f || Mathf.Min(u.y,v.y) > 12f) continue;
                float da = Vector3.Dot(u, gate.forward), db = Vector3.Dot(v, gate.forward);
                // Allow for the swept bow, the turned-in arm and the view from the grid.
                float gap = k == 0 ? 2.95f : 2.15f;
                if (Mathf.Min(da,db) < gap && Mathf.Max(da,db) > -gap) return false;
            }
            return true;
        }

        public static (Buf frame, Buf net) Build(StadiumPlan plan, StadiumPlan.ArchPose[] gates, Color accent)
        {
            var frame = new Buf();
            var net = new Buf();
            var t = plan.Samples;
            int n = t.Count;
            accent.a = .36f;
            var on = new bool[n];
            for (int side = 0; side < 2; side++)
            {
                var fence = plan.Fence[side];
                if (fence == null) continue;
                Vector3 Outside(int i) => new Vector3(t.rights[i].x, 0, t.rights[i].z).normalized * (side == 0 ? -1 : 1);
                Vector3 Base(int i)
                {
                    Vector3 p = t.positions[i] + Outside(i) * (plan.BarrierOffset[side][i] + .26f);
                    p.y = plan.BarrierGround[side][i] + (plan.Barrier[side][i] == StadiumPlan.BarrierKind.Foam
                        ? StadiumPlan.FoamHeight : StadiumPlan.WallHeight);
                    return p;
                }
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    on[i] = fence[i] && fence[j] && plan.SegmentKind(side, i) != StadiumPlan.BarrierKind.None
                        && Clear(Base(i), Base(j), gates);
                }

                float along = 0, last = 0;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (!on[i]) { along = last = 0; continue; }
                    Vector3 a = Base(i), b = Base(j), ra = Outside(i), rb = Outside(j);
                    float length = Vector3.Distance(a,b);
                    bool first = !on[(i+n-1)%n], end = !on[j];
                    if (first || along - last >= 3.75f || i == 0)
                    {
                        Post(frame, a, ra, first, accent);
                        last = along;
                    }
                    if (end) Post(frame, b, rb, true, accent);
                    Vector3 ea = a + Up * Elbow, eb = b + Up * Elbow;
                    Vector3 ta = a + Up * Top - ra * Overhang, tb = b + Up * Top - rb * Overhang;
                    net.Quad(a, b, ea, eb, -ra, Color.white, new Rect(along, 0, length, Elbow));
                    net.Quad(ea, eb, ta, tb, (-ra-Up).normalized, Color.white,
                        new Rect(along, Elbow, length, Vector3.Distance(ea, ta)));
                    Beam(frame, a + Up * .12f, b + Up * .12f, .045f, Enamel);
                    Beam(frame, ea, eb, .051f, Enamel);
                    Beam(frame, ta, tb, .053f, Metal);
                    Beam(frame, ta + Up * .044f, tb + Up * .044f, .018f, Silver);
                    // Narrow tension cables stand proud of the weave.
                    for (int k = 1; k <= 2; k++)
                        Beam(frame, a + Up * (.84f*k) - ra * .035f, b + Up * (.84f*k) - rb * .035f, .014f, Metal);
                    along += length;
                }
            }
            return (frame, net);
        }

        static void Beam(Buf frame, Vector3 a, Vector3 b, float radius, Color color)
        {
            Vector3 d = b-a;
            Vector3 x = Vector3.Cross(Up, d).normalized * radius;
            frame.Block((a+b)*.5f, d*.5f, x, Vector3.Cross(d,x).normalized * radius, color);
        }

        static void Post(Buf frame, Vector3 p, Vector3 outwards, bool terminal, Color accent)
        {
            Vector3 f = Vector3.Cross(Up,outwards);
            float w = terminal ? .112f : .077f;
            void Part(float h, float depth, float thickness, float width, float height, Color col) =>
                frame.Block(p + Up*h + outwards*depth, outwards*thickness, f*width, Up*height, col);
            Part(.036f,0,.164f,.235f,.052f,Enamel);
            Part(Elbow*.5f,0,w,w,Elbow*.5f,Enamel);
            Part(Elbow*.5f,-w,.012f,w*.56f,Elbow*.5f,Metal);
            Part(.22f,0,w+.025f,w+.024f,.135f,Metal);
            Part(.39f,0,w+.022f,w+.021f,.039f,terminal ? Amber : accent);
            Part(2.42f,0,w+.018f,w+.02f,.049f,Amber);
            Part(Elbow,0,w+.035f,w+.025f,.08f,Metal);
            var tip = p + Up*Top - outwards*Overhang;
            Beam(frame, p + Up*Elbow, tip, w, Enamel);
            Beam(frame, p + Up*2.07f, Vector3.Lerp(p + Up*Elbow,tip,.69f), .035f, Metal);
            frame.Block(tip, outwards*(w+.014f), f*(w+.014f), Up*.083f, terminal ? Amber : Silver);
            // Captive bolts on the shoe and the pivot. Gold reflectors mark the last post.
            foreach (float y in new[] { .23f, Elbow })
                Part(y,-w-.035f,.017f,.034f,.034f,Silver);
            if (!terminal) return;
            for (int i=0; i<3; i++) Part(.65f+i*.23f,0,w+.015f,w+.015f,.055f,Amber);
        }
    }
}
