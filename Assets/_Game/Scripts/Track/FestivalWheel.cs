using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>The wheel on the playmat, at circuit scale. A single mesh, local origin at the axle.
    /// Dressing rotates the rim (-3) and translates each cabin by its moving hinge (-4).</summary>
    public static class FestivalWheel
    {
        public const float HubHeight = 53f;
        const float Radius = 42f;
        const int Cabins = 24;
        static readonly Color Ivory = new(.98f, .93f, .78f, .48f);
        static readonly Color Coral = new(1f, .24f, .12f, .59f);
        static readonly Color Ocean = new(.025f, .65f, .74f, .59f);
        static readonly Color Gold = new(1f, .69f, .045f, .55f);
        static readonly Color Glass = new(.09f, .24f, .34f, .92f);
        static readonly Color Ink = new(.105f, .135f, .24f, .44f);

        public static StadiumBuilder.Buf Build()
        {
            var b = new StadiumBuilder.Buf();
            var x = Vector3.right;
            var y = Vector3.up;
            var z = Vector3.forward;
            Vector4 spin = new(-3, 0, 0, 0), lamp = new(-3, 0, 0, 2.8f);
            Vector3 Ray(float i)
            {
                float a = i * (2 * Mathf.PI / Cabins);
                return new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            }
            void Beam(Vector3 a, Vector3 end, float width, Color color, Vector4 motion = default)
            {
                var d = (end - a) * .5f;
                var u = Vector3.Cross(d, z).normalized;
                b.Block(a + d, u * width, d, Vector3.Cross(d.normalized, u) * width, color, motion);
            }

            // Fixed A-frames straddle both rims. Sink their footings below the lowest eligible slope.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 end = z * (sign * 6);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 foot = x * (18 * side) + z * (10 * sign) - y * HubHeight;
                    b.Block(foot - y * 8, x * 4, y * 10, z * 4, Ink);
                    b.Block(foot + y * 2, x * 4, y * .5f, z * 4, Gold);
                    Beam(foot, end, 1.55f, Coral);
                    Beam(foot + z * sign * 1.55f, end + z * sign * 1.55f, .26f, Ivory);
                }
                Beam(end - y * 32 - x * 11 + z * sign * 2.4f, end - y * 32 + x * 11 + z * sign * 2.4f, .62f, Coral);
            }
            b.Block(Vector3.zero, x * 2, y * 2, z * 7, Ink);

            for (int i = 0; i < Cabins; i++)
            {
                var radial = Ray(i);
                var hinge = radial * Radius;
                var tangent = Vector3.Cross(z, radial);
                Color color = (i % 3) switch { 0 => Coral, 1 => Gold, _ => Ocean };
                b.Block(hinge, radial * .3f, tangent * .3f, z * 3, Ink, spin);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 depth = z * (sign * 2.9f);
                    Beam(hinge + depth, radial * 4 + depth, .21f, Ivory, spin);
                    Beam(Ray(i + .5f) * 38 + depth, hinge + depth, .28f, Coral, spin);
                    Beam(Ray(i - .5f) * 38 + depth, hinge + depth, .28f, Coral, spin);
                    for (int j = 0; j < 2; j++)
                    {
                        var a = Ray(i + j * .5f);
                        var next = Ray(i + (j + 1) * .5f);
                        Beam(a * Radius + depth, next * Radius + depth, .51f, Coral, spin);
                        Beam(a * 38 + depth, next * 38 + depth, .30f, Ivory, spin);
                        var point = a * Radius + depth + z * (sign * .53f);
                        b.Block(point, a * .32f, Vector3.Cross(z, a) * .65f, z * .13f, Gold, lamp);
                    }
                    // Round hub with a two-tone sunburst and a luminous outer rim.
                    Vector3 hub = z * (sign * 7.9f);
                    int HubPoint(Vector3 v) => b.Add(v, z * sign, i % 2 == 0 ? Coral : Gold, StadiumAtlas.WhiteUv, spin);
                    b.Tri(HubPoint(hub), HubPoint(hub + radial * 5), HubPoint(hub + Ray(i + 1) * 5), z * sign);
                    Beam(hub + radial * 5, hub + Ray(i + 1) * 5, .29f, Ivory, lamp);
                }

                Vector4 ride = new(-4, hinge.x, hinge.y, 0);
                // A folded yoke, striped skirt, wrap-around tinted glass and overhanging roof.
                for (int side = -1; side <= 1; side += 2)
                    Beam(hinge, hinge + x * side * 1.45f - y * 1.7f, .13f, Ink, ride);
                void Tier(float drop, float halfHeight, float w, Color tint)
                    => b.Block(hinge - y * drop, x * w, y * halfHeight, z * (w * .88f), tint, ride);
                Tier(1.75f, .29f, 2.43f, color);
                Tier(2.96f, 1f, 2.09f, Glass);
                Tier(3.94f, .15f, 2.22f, Ivory);
                Tier(4.63f, .56f, 2.19f, color);
                Tier(5.26f, .14f, 1.85f, Ink);
            }
            return b;
        }
    }
}
