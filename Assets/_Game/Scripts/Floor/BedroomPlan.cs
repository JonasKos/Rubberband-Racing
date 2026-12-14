using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Floor
{
    /// <summary>
    /// Where everything in the child's bedroom goes (plan M6k), relative to the play rug's centre (x across, z away
    /// from the player). Furniture stands against the walls; toys lie around the rug's edges, never on it (the throw
    /// area) and clear of the player's hand. Pure and fixed (the same room every round), so it is EditMode-tested.
    /// </summary>
    public class BedroomPlan
    {
        public enum Kind { Bed, Shelf, ToyBox, Beanbag, BlockTower, Blocks, Bear, Ball, ToyCar, Crayons, TrainSet, Marshal }

        public struct Prop
        {
            public Kind kind;
            /// <summary>Centre on the floor, relative to the rug's centre.</summary>
            public Vector2 position;
            /// <summary>Rotation about up (°).</summary>
            public float yaw;
            /// <summary>Footprint radius (m), for spacing.</summary>
            public float radius;
            /// <summary>Half size of its rectangular footprint before the yaw (furniture against a wall); toys use the radius.</summary>
            public Vector2 halfSize;
            public int variant;

            /// <summary>Axis-aligned bounds of the footprint on the floor.</summary>
            public Rect Footprint
            {
                get
                {
                    float c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
                    Vector2 e = new Vector2(halfSize.x * c + halfSize.y * s, halfSize.x * s + halfSize.y * c);
                    return new Rect(position - e, e * 2f);
                }
            }
        }

        /// <summary>The room's floor (x, z), relative to the rug's centre.</summary>
        public Rect room;
        public float wallHeight = 2.6f;
        /// <summary>The window in the left (−x) wall: z range along the wall, sill and top heights.</summary>
        public Vector2 windowZ, windowY;
        public Vector2 rugSize;
        public readonly List<Prop> props = new List<Prop>();
        /// <summary>Posters: wall (0 = back +z, 1 = right +x), position along the wall, height of the centre, atlas tile, tilt (°).</summary>
        public readonly List<(int wall, float along, float height, int tile, float tilt)> posters = new List<(int, float, float, int, float)>();

        /// <summary>Lays out the room around a rug of <paramref name="rugSize"/>.</summary>
        public static BedroomPlan Make(Vector2 rugSize)
        {
            float hx = rugSize.x * 0.5f, hz = rugSize.y * 0.5f;
            var p = new BedroomPlan
            {
                rugSize = rugSize,
                room = Rect.MinMaxRect(-hx - 1.8f, -hz - 1.6f, hx + 1.8f, hz + 1.9f),
            };
            p.windowZ = new Vector2(-0.45f, 1.25f);
            p.windowY = new Vector2(0.75f, 2.1f);

            // Furniture against the walls.
            var r = p.room;
            p.Add(Kind.Bed, new Vector2(r.xMax - 0.55f, r.yMax - 1.05f), 0f, 1.1f, 0, new Vector2(0.53f, 1.03f));
            p.Add(Kind.Shelf, new Vector2(-1.04f, r.yMax - 0.18f), 0f, 0.62f, 0, new Vector2(0.6f, 0.16f));
            p.Add(Kind.ToyBox, new Vector2(r.xMin + 0.5f, r.yMax - 0.55f), 12f, 0.42f, 0, new Vector2(0.36f, 0.3f));
            p.Add(Kind.Beanbag, new Vector2(hx + 0.95f, -0.35f), 63f, 0.42f, 0, new Vector2(.38f, .36f));

            // Toys around the rug's edges.
            p.Add(Kind.Bear, new Vector2(hx + 0.3f, 0.65f), -110f, 0.17f);
            p.Add(Kind.BlockTower, new Vector2(-hx - 0.22f, 0.9f), 8f, 0.1f);
            p.Add(Kind.Blocks, new Vector2(-hx - 0.36f, 0.35f), 0f, 0.2f);
            p.Add(Kind.Ball, new Vector2(-hx - 0.45f, -0.6f), 0f, 0.1f);
            p.Add(Kind.ToyCar, new Vector2(hx + 0.24f, -0.8f), 35f, 0.08f, 0);
            p.Add(Kind.ToyCar, new Vector2(0.6f, hz + 0.24f), -75f, 0.08f, 1);
            p.Add(Kind.Crayons, new Vector2(-0.55f, hz + 0.24f), 15f, 0.15f);
            p.Add(Kind.Marshal, new Vector2(0.02f, hz + 0.41f), 185f, 0.36f);
            p.Add(Kind.BlockTower, new Vector2(.88f, hz + .24f), -12f, .1f);
            p.Add(Kind.Blocks, new Vector2(-1f, hz + .3f), 18f, .21f);
            p.Add(Kind.TrainSet, new Vector2(-hx - 0.78f, -hz + 0.05f), 0f, 0.46f);

            p.posters.Add((0, 1.0f, 1.45f, RoomTextures.PosterRainbow, -3f));
            p.posters.Add((0, -1.9f, 1.55f, RoomTextures.PosterRocket, 4f));
            p.posters.Add((1, -1.3f, 1.4f, RoomTextures.PosterCar, -2f));
            return p;
        }

        void Add(Kind kind, Vector2 pos, float yaw, float radius, int variant = 0, Vector2? halfSize = null) =>
            props.Add(new Prop { kind = kind, position = pos, yaw = yaw, radius = radius, variant = variant, halfSize = halfSize ?? new Vector2(radius, radius) });

        /// <summary>The rug (throw area) as a rect, relative to its centre.</summary>
        public Rect Rug => new Rect(-rugSize.x * 0.5f, -rugSize.y * 0.5f, rugSize.x, rugSize.y);
    }
}
