using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>Surface-aligned turf and pebble patches. Only nearby, visible patches go to the GPU.</summary>
    public sealed class VergeRenderer : MonoBehaviour
    {
        public class Patches
        {
            public readonly List<Matrix4x4> grass = new List<Matrix4x4>();
            public readonly List<Matrix4x4> gravel = new List<Matrix4x4>();
        }

        // Unit patches are centred at zero. Average the opposite edges so the
        // ground plane follows both camber and grade, keeping Y in metres.
        static void Patch(List<Matrix4x4> list, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int seed)
        {
            Vector3 centre = (a+b+c+d)*.25f;
            Vector3 x = (b-a+d-c)*.5f, z = (c-a+d-b)*.5f;
            if (Mathf.Abs(x.x*z.z-x.z*z.x) < .45f) return;
            // Flip independently to break up repeats along a straight.
            var m = Matrix4x4.identity;
            m.SetColumn(0, (seed & 1) == 0 ? x : -x);
            m.SetColumn(2, (seed & 2) == 0 ? z : -z);
            m.SetColumn(3, new Vector4(centre.x,centre.y,centre.z,1));
            list.Add(m);
        }

        public static Patches Plan(StadiumPlan plan, GroundBuilder.Plan terrain, bool[] deck, TrackDetailBuilder.Buf runoff)
        {
            var patches = new Patches();
            var t = plan.Samples;
            float half = plan.Dressing.Width*.5f;
            for (int side = 0; side < 2; side++)
            {
                var trap = plan.Dressing.Runoff[side];
                var kerb = plan.Dressing.Kerb[side];
                Vector3 Root(int k, float metres)
                {
                    Vector3 p = t.positions[k] + t.rights[k] * (side == 0 ? -metres : metres);
                    p.y = terrain.MeshHeight(p);
                    return p;
                }
                for (int i = 0; i < t.Count; i++)
                {
                    int j = (i+1) % t.Count;
                    if (deck[i] || deck[j]) continue;
                    float edge = half + .075f + Mathf.Max(Mathf.Max(trap[i],trap[j]),
                        kerb[i] || kerb[j] ? TrackDressing.KerbWidth : 0);
                    float end = Mathf.Min(edge + 7, Mathf.Min(plan.BarrierOffset[side][i], plan.BarrierOffset[side][j])) - .07f;
                    if (end-edge < .6f) continue;
                    int tiles = Mathf.Max(1, Mathf.RoundToInt((end-edge)/2.3f));
                    for (int k=0; k<tiles; k++)
                    {
                        float a = Mathf.Lerp(edge,end,k/(float)tiles), b = Mathf.Lerp(edge,end,(k+1f)/tiles);
                        Patch(patches.grass, Root(i,a),Root(i,b),Root(j,a),Root(j,b), i+3*k+side);
                    }
                }
            }
            // Use the actual runoff quads. In particular their inner rail sits
            // below the kerbs, and the rest rides just above the terrain.
            var idx = runoff.subs[0];
            var v = runoff.v;
            for (int k=0; k<idx.Count; k+=6)
            {
                Vector3 a=v[idx[k]], b=v[idx[k+2]], c=v[idx[k+1]], d=v[idx[k+5]];
                int tiles = Mathf.Clamp(Mathf.RoundToInt((b-a).magnitude / 2.25f), 1, 4);
                for (int j=0; j<tiles; j++)
                {
                    float lo=j/(float)tiles, hi=(j+1f)/tiles;
                    Patch(patches.gravel, Vector3.Lerp(a,b,lo), Vector3.Lerp(a,b,hi),
                        Vector3.Lerp(c,d,lo), Vector3.Lerp(c,d,hi), k/6+j);
                }
            }
            return patches;
        }

        Mesh _grass, _stones, _grassShadows, _stoneShadows;
        Material _material, _contact;
        Patches _patches;
        TrackWorld _world;
        readonly Matrix4x4[] _batch = new Matrix4x4[480];
        readonly Matrix4x4[] _close = new Matrix4x4[480];
        readonly Plane[] _planes = new Plane[6];
        MaterialPropertyBlock _properties;
        static readonly int Range = Shader.PropertyToID("_VergeRange");

        public void Init(TrackWorld world, Patches patches, TrackArt art)
        {
            _world = world;
            _patches = patches;
            _material = art.verge;
            _contact = art.vergeContact;
            _properties = new MaterialPropertyBlock();
            var roots = new StadiumBuilder.Buf();
            var shadows = new StadiumBuilder.Buf();
            _grass = VergeMeshes.Turf(roots);
            _stones = VergeMeshes.Stones(shadows);
            _grassShadows = roots.ToMesh("Grass contact");
            _stoneShadows = shadows.ToMesh("Stone contact");
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;
        void OnDestroy()
        {
            if (_grass) Destroy(_grass);
            if (_stones) Destroy(_stones);
            if (_grassShadows) Destroy(_grassShadows);
            if (_stoneShadows) Destroy(_stoneShadows);
        }

        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (!_material || !_world || !_world.GridReady || cam.cameraType != CameraType.Game ||
                (cam.cullingMask & (1 << gameObject.layer)) == 0) return;
            var look = Look.CircuitLook.Instance;
            float range = look && look.Preset != null ? look.Preset.vergeDistance : 0f;
            if (range <= 0) return;
            GeometryUtility.CalculateFrustumPlanes(cam,_planes);
            var rp = new RenderParams(_material)
            {
                camera = cam, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, matProps = _properties,
            };
            var eye = transform.InverseTransformPoint(cam.transform.position);
            var root = transform.localToWorldMatrix;
            DrawSet(rp, root, eye, _patches.grass, _grass, _grassShadows, range);
            DrawSet(rp, root, eye, _patches.gravel, _stones, _stoneShadows, range*.76f);
        }

        void DrawSet(RenderParams rp, Matrix4x4 root, Vector3 eye, List<Matrix4x4> tiles, Mesh mesh, Mesh contact, float range)
        {
            int count = 0, close = 0;
            _properties.SetFloat(Range, range);
            float radius = (range+3)*(range+3);
            var shade = rp;
            shade.material = _contact;
            foreach (var m in tiles)
            {
                Vector3 centre = m.GetColumn(3);
                float d2 = (centre-eye).sqrMagnitude;
                if (d2 > radius) continue;
                if (!GeometryUtility.TestPlanesAABB(_planes, new Bounds(root.MultiplyPoint3x4(centre),Vector3.one*6f))) continue;
                Matrix4x4 model = root * m;
                if (_contact && d2 < 23*23)
                {
                    _close[close++] = model;
                    if (close == _close.Length)
                    {
                        Graphics.RenderMeshInstanced(shade, contact, 0, _close, close);
                        close = 0;
                    }
                }
                _batch[count++] = model;
                if (count < _batch.Length) continue;
                Graphics.RenderMeshInstanced(rp, mesh, 0, _batch, count);
                count = 0;
            }
            if (count > 0) Graphics.RenderMeshInstanced(rp, mesh, 0, _batch, count);
            if (close > 0) Graphics.RenderMeshInstanced(shade, contact, 0, _close, close);
        }
    }
}
