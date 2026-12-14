using UnityEngine;
using Buf = RubberbandRacing.Track.StadiumBuilder.Buf;

namespace RubberbandRacing.Track
{
    /// <summary>Low-poly spectators built directly into a stand, with no individual transforms.</summary>
    static class StandSpectators
    {
        static readonly Color[] Hair =
        {
            new(.10f, .08f, .07f, .19f), new(.21f, .14f, .1f, .21f), new(.38f, .23f, .13f, .2f),
            new(.68f, .48f, .26f, .24f), new(.52f, .47f, .44f, .2f), new(.08f, .063f, .054f, .17f)
        };

        static readonly Vector2[] Oval =
        {
            new(1f, 0f), new(.53f, .87f), new(-.53f, .87f), new(-1f, 0f), new(-.53f, -.87f), new(.53f, -.87f)
        };

        static readonly Color Denim = new(.122f, .15f, .21f, .12f);
        static readonly Color LightCloth = new(.92f, .91f, .85f, .15f);

        // A ring shares vertices along both adjacent strips. The soft normals are important
        // when a face or a sleeve covers just a few pixels at track speed.
        static int Ring(Buf b, int previous, Vector3 centre, Vector3 right, Vector3 front,
            float width, float depth, float tilt, Color c, Vector4 motion, float faceV = -1, Color hair = default)
        {
            int first = b.VertexCount;
            for (int i = 0; i < Oval.Length; i++)
            {
                Vector2 p = Oval[i];
                var n = (right * p.x + front * p.y + Vector3.up * tilt).normalized;
                var uv = StadiumAtlas.WhiteUv;
                var tint = c;
                if (motion.w <= -3f)
                {
                    // Jersey height and direction around the chest, for the knit trim and racing stripes.
                    uv = new Vector2(p.x, faceV);
                }
                else if (faceV >= 0)
                {
                    // The face only wraps around the front of the head. The rear has a lower hairline.
                    uv = new Vector2(p.x, faceV);
                    motion.w = p.y > 0 ? (motion.x < .21f ? -2 : -1) : -.15f;
                    if (p.y < 0 && faceV > .3f) tint = hair;
                }
                b.Add(centre + right * (p.x * width) + front * (p.y * depth), n, tint, uv, motion);
                if (previous < 0 || i == 0) continue;
                int j = i - 1;
                b.Tri(previous + j, previous + i, first + j, n);
                b.Tri(first + j, previous + i, first + i, n);
            }
            if (previous >= 0)
            {
                b.Tri(previous + 5, previous, first + 5, right);
                b.Tri(first + 5, previous, first, right);
            }
            return first;
        }

        // At the knee the shin turns into a thigh. Rotate the cross-section with the bend
        // so seated legs still have volume when seen from the end of the grandstand.
        static void Leg(Buf b, Vector3 foot, Vector3 hip, Vector3 front, Vector3 side, bool seated, Vector4 motion)
        {
            var up = Vector3.up;
            var ankle = foot + front * (seated ? .275f : .022f);
            var knee = seated ? hip + front * .29f - up * .036f : (ankle + hip) * .5f + front * .04f;
            for (int i = 0; i < 3; i++)
            {
                var centre = i == 0 ? ankle : i == 1 ? knee : hip;
                var axis = !seated || i == 0 ? front : i == 1 ? (front + up).normalized : up;
                float r = i == 0 ? .067f : i == 1 ? .088f : .107f;
                int first = b.VertexCount;
                for (int j = 0; j < 4; j++)
                {
                    var n = (j < 2 ? axis : -axis) + (j == 0 || j == 3 ? side : -side);
                    b.Add(centre + n * (r * .83f), n.normalized, Denim, StadiumAtlas.WhiteUv, motion);
                }
                if (i == 0) continue;
                for (int j = 0; j < 4; j++)
                {
                    int a = first + j, d = first + (j + 1) % 4;
                    var n = j == 0 ? axis : j == 1 ? -side : j == 2 ? -axis : side;
                    b.Tri(a - 4, d - 4, a, n);
                    b.Tri(a, d - 4, d, n);
                }
            }
        }

        // Join the upper arm and forearm on a shared ellipse at the elbow. The cuff is
        // the last shirt-coloured ring and the last two rings form the hand or fist.
        static void Arm(Buf b, Vector3 shoulder, Vector3 outward, Vector3 forward, Color shirt,
            Color skin, Vector4 motion, bool raised, bool scarf, float bend)
        {
            var up = Vector3.up;
            var elbow = shoulder + outward * (raised ? .045f : .053f)
                      + forward * (raised ? .095f : .022f + bend * .058f)
                      + up * (raised ? .225f : -.265f);
            var wrist = elbow + forward * .067f + up * .225f;
            if (!raised)
            {
                // Some fans hold their hands in their laps, some fold their arms.
                var dir = forward * (.35f + bend) - up * (1.05f - bend * 1.7f) - outward * (.24f + bend);
                wrist = elbow + dir.normalized * .25f;
            }
            else if (!scarf)
                wrist += outward * (.25f * bend - .09f) + forward * .08f - up * (.15f * bend);

            var lower = (wrist - elbow).normalized;
            var upper = (elbow - shoulder).normalized;
            var angle = (upper + lower).normalized;
            int last = -1;
            for (int ring = 0; ring < 6; ring++)
            {
                var centre = ring == 0 ? shoulder : ring < 3 ? Vector3.Lerp(shoulder, elbow, ring == 1 ? .53f : .56f)
                           : ring == 3 ? elbow : ring == 4 ? wrist : wrist + lower * .065f;
                var axis = ring < 3 ? upper : ring == 3 ? angle : lower;
                var across = Vector3.Cross(axis, outward).normalized;
                var side = Vector3.Cross(across, axis);
                float rad = ring switch { 0 => .102f, 1 => .094f, 2 => .072f, 3 => .068f, 4 => .048f, _ => .065f };
                var col = ring < 2 ? shirt : skin;
                motion.z = raised ? -(ring switch { 0 => 0f, 1 or 2 => .32f, 3 => .63f, _ => 1f }) : 0;
                int first = b.VertexCount;
                for (int i = 0; i < 4; i++)
                {
                    var n = i == 0 ? side : i == 1 ? across : i == 2 ? -side : -across;
                    b.Add(centre + n * rad, n, col, StadiumAtlas.WhiteUv, motion);
                }
                if (last >= 0)
                    for (int i = 0; i < 4; i++)
                    {
                        int j = (i + 1) % 4;
                        var n = (i < 2 ? across : -across) + (i == 0 || i == 3 ? side : -side);
                        b.Tri(last + i, last + j, first + i, n);
                        b.Tri(first + i, last + j, first + j, n);
                    }
                last = first;
            }
            int tip = b.Add(wrist + lower * .108f, lower, skin, StadiumAtlas.WhiteUv, motion);
            for (int i = 0; i < 4; i++) b.Tri(last + i, last + (i + 1) % 4, tip, lower);
        }

        public static void Add(Buf b, Vector3 foot, Vector3 front, Color shirt, Color skin,
            Color team, float section, System.Func<float> rand)
        {
            var up = Vector3.up;
            float turn = (rand() - .5f) * 53f;
            front = Quaternion.AngleAxis(turn, up) * front;
            var right = Vector3.Cross(up, front);
            bool standing = rand() < .15f + .30f * section;
            float cheer = rand() + .18f * section;
            bool hands = cheer > .78f;
            float width = Mathf.Lerp(.172f, .229f, rand());
            float size = Mathf.Lerp(.91f, 1.07f, rand());
            float lean = standing ? .012f + .065f * rand() : .068f + .10f * rand();
            // Sit on the front edge of the step behind, with the feet on this step.
            if (!standing) foot -= front * .272f;
            var hip = foot + up * (standing ? .81f : .40f) * size;
            var shoulders = hip + up * (.48f * size) + front * lean + right * ((rand() - .5f) * .082f);
            var neck = shoulders + up * (.092f * size);
            var anim = new Vector4(rand(), (standing ? .102f : .042f) * (.55f + cheer), 0, 0);
            var baseAnim = new Vector4(anim.x, 0, 0, 0);
            var hem = Color.Lerp(shirt, Denim, .32f);
            Leg(b, foot - right * .116f, hip - right * .086f, front, right, !standing, baseAnim);
            Leg(b, foot + right * .116f, hip + right * .086f, front, right, !standing, baseAnim);
            var jersey = baseAnim;
            jersey.w = -3 - Mathf.Floor(rand() * 6);
            int row = Ring(b, -1, hip - up * .054f, right, front, width, .132f, -.35f, Denim, jersey, 0);
            row = Ring(b, row, hip + up * .055f, right, front, width * .91f, .145f, 0, hem, jersey, .12f);
            jersey.y = anim.y;
            row = Ring(b, row, shoulders - up * .067f, right, front, width * 1.03f, .163f, -.05f, shirt, jersey, .72f);
            row = Ring(b, row, shoulders, right, front, width, .138f, .46f, shirt, jersey, .86f);
            Ring(b, row, neck, right, front, .076f, .085f, 1, shirt, jersey, 1);
            bool scarf = cheer > 1.015f;
            Arm(b, shoulders - right * width, -right, front, shirt, skin, anim, hands, scarf, rand());
            Arm(b, shoulders + right * width, right, front, shirt, skin, anim,
                cheer > .96f || (cheer > .66f && !hands), scarf, rand());

            // Heads turn independently towards the oncoming cars. Different hairlines, caps and
            // contrasting trims break up the otherwise regular step pattern of the seating.
            var gaze = Quaternion.AngleAxis(rand() * 56f - 28f, up) * front;
            var side = Vector3.Cross(up, gaze);
            bool cap = rand() < .38f;
            Color hair = cap ? (rand() < .7f ? team : LightCloth) : Hair[(int)(rand() * Hair.Length)];
            hair.a = .18f;
            var face = neck + up * (.135f + rand() * .02f) + gaze * .026f;
            var head = anim;
            row = Ring(b, -1, neck - up * .027f, side, gaze, .061f, .061f, -.6f, skin, head, 0);
            row = Ring(b, row, face - up * .104f, side, gaze, .098f, .121f, -.62f, skin, head, .22f, hair);
            row = Ring(b, row, face - up * .032f, side, gaze, .134f, .148f, -.09f, skin, head, .47f, hair);
            var brow = face + up * (cap ? .055f : .034f + rand() * .031f);
            row = Ring(b, row, brow - up * .006f, side, gaze, .133f, .149f, .08f, skin, head, .74f, hair);
            row = Ring(b, row, brow, side, gaze, .148f, .165f, .16f, hair, head, .78f, hair);
            float crown = cap ? .065f : .056f + .036f * anim.x;
            var part = cap ? Vector3.zero : side * (.076f * anim.x - .038f);
            row = Ring(b, row, brow + up * crown + part, side, gaze, .123f, .132f, .71f, hair, head, .94f, hair);
            head.w = -.15f;
            int top = b.Add(brow + up * (crown + .036f) + part, up, hair, Vector2.up, head);
            for (int j = 0; j < 6; j++) b.Tri(row + j, row + (j + 1) % 6, top, up);
            if (cap)
            {
                var bill = brow + gaze * .226f - up * .017f;
                b.Quad(brow - side * .12f, brow + side * .12f, bill - side * .086f, bill + side * .086f, up, hair, anim);
                b.Quad(brow - side * .12f, brow + side * .12f, bill - side * .086f, bill + side * .086f, -up, Denim, anim);
                var patch = brow + gaze * .148f + up * .007f;
                var high = patch + up * .04f - gaze * .015f;
                b.Quad(patch - side * .025f, patch + side * .025f, high - side * .025f, high + side * .025f,
                    gaze, hair.r > .8f ? Denim : LightCloth, anim);
            }
            else if (rand() < .36f)
            {
                // Longer cuts frame the face with locks sweeping down behind the ears.
                for (int j = -1; j <= 1; j += 2)
                {
                    var outer = side * j;
                    var start = brow + outer * .105f;
                    var end = neck + outer * .11f - gaze * .06f - up * (.03f + rand() * .07f);
                    var n = (outer + gaze * .45f).normalized;
                    b.Quad(start - gaze * .05f, start + gaze * .048f,
                        end - gaze * .092f, end + gaze * .073f, n, hair, anim);
                    b.Quad(start + gaze * .048f, start + gaze * .061f - outer * .028f,
                        end + gaze * .073f, end + gaze * .065f - outer * .028f, gaze, hair, anim);
                }
            }
            if (scarf)
            {
                // A team scarf stretched above both hands, with woven white ends.
                var c = shoulders + front * .165f + up * .492f;
                anim.z = -1;
                for (int i = -1; i <= 1; i++)
                {
                    float x0 = i < 0 ? -.333f : i == 0 ? -.243f : .243f;
                    float x1 = i < 0 ? -.243f : i == 0 ? .243f : .333f;
                    var p = c + right * x0; var q = c + right * x1;
                    b.Quad(p, q, p + up * .108f, q + up * .108f, front, i == 0 ? team : LightCloth, anim);
                }
            }
        }
    }
}
