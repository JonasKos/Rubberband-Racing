using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The full-size race world built from a track: road (with its MeshCollider), kerbs, start line and a large
    /// grass ground with a collider. The colliders work from the moment it is built; the renderers can be hidden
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
        /// <summary>The race world of the round in progress (null on the floor).</summary>
        public static TrackWorld Current { get; set; }

        Materials _materials;
        float _width;
        GameObject _startLine;

        public static TrackWorld Build(TrackSamples samples, float width, Materials m, float groundSize = 120000f)
        {
            var root = new GameObject("TrackWorld");
            var world = root.AddComponent<TrackWorld>();
            world._materials = m;
            world._width = width;

            var road = new GameObject("Road", typeof(MeshFilter), typeof(MeshRenderer));
            road.transform.SetParent(root.transform, false);
            road.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildRoad(samples, width);
            road.GetComponent<MeshRenderer>().sharedMaterials = new[] { m.road, m.skirt ? m.skirt : m.road };
            world.Road = road.AddComponent<MeshCollider>();
            world.Road.sharedMesh = TrackMeshBuilder.BuildRoadCollider(samples, width);

            var kerbs = new GameObject("Kerbs", typeof(MeshFilter), typeof(MeshRenderer));
            kerbs.transform.SetParent(root.transform, false);
            kerbs.GetComponent<MeshFilter>().sharedMesh = TrackMeshBuilder.BuildKerbs(samples, width);
            kerbs.GetComponent<MeshRenderer>().sharedMaterials = new[] { m.kerbRed, m.kerbWhite };
            world.Kerbs = KerbMap.Current = new KerbMap(samples, width);

            // Grass everywhere. A thin box: its top face is the ground and it collides.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.SetParent(root.transform, false);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(groundSize, 1f, groundSize);
            if (m.grass) ground.GetComponent<Renderer>().sharedMaterial = m.grass;

            return world;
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
