using System.Collections.Generic;
using UnityEngine;

namespace RubberbandRacing.Track
{
    public enum Surface { Tarmac, Grass, Gravel }

    /// <summary>
    /// What a wheel stands on, by collider (plan M6f). The road collider a car is given is tarmac; colliders registered
    /// here (gravel traps) have their own surface; anything else (the ground) is grass.
    /// </summary>
    public static class TrackSurfaces
    {
        static readonly Dictionary<Collider, Surface> s_map = new Dictionary<Collider, Surface>();

        public static void Register(Collider c, Surface s) { if (c) s_map[c] = s; }
        public static void Unregister(Collider c) { if (!ReferenceEquals(c, null)) s_map.Remove(c); }

        /// <param name="road">The car's road collider; null means everything counts as tarmac.</param>
        public static Surface Of(Collider hit, Collider road)
        {
            if (!road || hit == road) return Surface.Tarmac;
            return hit && s_map.TryGetValue(hit, out var s) ? s : Surface.Grass;
        }
    }
}
