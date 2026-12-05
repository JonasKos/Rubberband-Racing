using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The full-size race world built from a track: road (with its MeshCollider), kerbs, start line and the hilly
    /// grass ground (<see cref="GroundBuilder"/>, with colliders) plus a flat plain beyond it to the horizon. The colliders work from the moment it is built; the renderers can be hidden
    /// so the world can be prepared while the floor is still on screen (plan 3.6: build before the dive).
    /// </summary>
    public class TrackWorld : MonoBehaviour
    {
        public struct Materials
        {
            public Material road, skirt, kerbRed, kerbWhite, grass, startLine;
        }

        public MeshCollider Road { get; private set; }
        public bool Visible { get; private set; } = true;
        public KerbMap Kerbs { get; private set; }
        public GroundSurface Ground { get; private set; }
        /// <summary>The race world of the round in progress (null on the floor).</summary>
        public static TrackWorld Current { get; set; }

        Materials _materials;
        float _width;
        GameObject _startLine, _plain, _ground;
        /// <summary>Extra depth (m, world) the ground keeps below the road while the world is squashed in the swell.</summary>
        const float SwellGroundDrop = 0.3f;

        public static TrackWorld Build(TrackSamples samples, float width, HeightField field, Materials m, float groundSize = 120000f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var root = new GameObject("TrackWorld");
            var world = root.AddComponent<TrackWorld>();
            world._materials = m;
            world._width = width;
            world.Ground = new GroundSurface(samples, width, field);

            var road = new GameObject("Road", typeof(MeshFilter), typeof(MeshRenderer));
            road.transform.SetParent(root.transform, false);
            road.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildRoad(samples, width, world.Ground);
            road.GetComponent<MeshRenderer>().sharedMaterials = new[] { m.road, m.skirt ? m.skirt : m.road };
            world.Road = road.AddComponent<MeshCollider>();
            world.Road.sharedMesh = TrackMeshBuilder.BuildRoadCollider(samples, width);

            var kerbs = new GameObject("Kerbs", typeof(MeshFilter), typeof(MeshRenderer));
            kerbs.transform.SetParent(root.transform, false);
            kerbs.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildKerbs(samples, width);
            kerbs.GetComponent<MeshRenderer>().sharedMaterials = new[] { m.kerbRed, m.kerbWhite };
            world.Kerbs = KerbMap.Current = new KerbMap(samples, width);

            // Hilly grass around the track, then a flat plain to the horizon (a thin box under the lowest ground; the
            // ground's outer ring flattens out to 0, so it only shows far away).
            world._ground = GroundBuilder.Build(root.transform, world.Ground, m.grass, out float minGround);
            var plain = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plain.name = "Plain";
            plain.transform.SetParent(root.transform, false);
            plain.transform.localPosition = new Vector3(0f, Mathf.Min(minGround, 0f) - 1.5f, 0f);
            plain.transform.localScale = new Vector3(groundSize, 1f, groundSize);
            if (m.grass) plain.GetComponent<Renderer>().sharedMaterial = m.grass;
            world._plain = plain;

            Debug.Log($"[TrackWorld] Built in {sw.ElapsedMilliseconds} ms");
            return world;
        }

        /// <summary>
        /// The dive's swell (plan M6c): at 0 the whole world is flat at <paramref name="pivotHeight"/> (the start
        /// grid's height, matching the flat floor at the swap); at 1 it has its real hills.
        /// </summary>
        public void SetSwell(float amount, float pivotHeight)
        {
            float k = Mathf.Clamp(amount, 0.002f, 1f);
            // The plain would end up level with the squashed road and ground; it isn't needed until the hills are up.
            if (_plain) _plain.SetActive(amount >= 1f);
            if (amount >= 1f)
            {
                transform.localPosition = Vector3.zero;
                transform.localScale = Vector3.one;
                if (_ground) _ground.transform.localPosition = Vector3.zero;
            }
            else
            {
                transform.localPosition = new Vector3(0f, pivotHeight * (1f - k), 0f);
                transform.localScale = new Vector3(1f, k, 1f);
                // Squashed, the 0.15 m between road and ground shrinks to a fraction of a millimetre and the ground
                // shows through the road in patches (seen from hundreds of metres up at the swap). Drop the ground by
                // a fixed world distance that fades out as the hills rise (local offset × k = world offset).
                if (_ground) _ground.transform.localPosition = new Vector3(0f, -SwellGroundDrop * (1f - k) / k, 0f);
            }
        }

        /// <summary>Puts the start/finish line across the road (the start is picked after the world is built).</summary>
        public void SetStartLine(StartGrid grid, float startDistance, bool reversed)
        {
            if (_startLine) Destroy(_startLine);
            var line = grid.StartLine(startDistance, reversed);
            _startLine = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _startLine.name = "StartLine";
            Destroy(_startLine.GetComponent<Collider>());
            _startLine.transform.SetParent(transform, false);
            _startLine.transform.SetPositionAndRotation(line.position + Vector3.up * (TrackMeshBuilder.RoadLift + 0.01f), line.rotation);
            _startLine.transform.localScale = new Vector3(_width, 0.01f, 1.2f);
            var r = _startLine.GetComponent<Renderer>();
            if (_materials.startLine) r.sharedMaterial = _materials.startLine;
            r.enabled = Visible;
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (Kerbs != null && KerbMap.Current == Kerbs) KerbMap.Current = null;
            // Generated meshes aren't assets; free them with the world.
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh && f.sharedMesh.name.StartsWith("Track")) Destroy(f.sharedMesh);
            if (Road && Road.sharedMesh) Destroy(Road.sharedMesh);
        }
    }
}
