using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The full-size race world built from a track: road (with its MeshCollider), painted borders, the racing line,
    /// raised kerbs, arrows, gravel run-off (its own collider, a gravel surface), bridge decks with parapets and
    /// pillars, the start/finish and grid markings, the hilly grass ground (<see cref="GroundBuilder"/>, with
    /// colliders) plus a flat plain beyond it to the horizon, the park's trees, and the trackside dressing (M6i:
    /// barriers, signs, grandstands, towers; the arches once the start is picked). The colliders work from the moment it is built; the
    /// renderers can be hidden so the world can be prepared while the floor is still on screen (plan 3.6).
    /// </summary>
    public class TrackWorld : MonoBehaviour
    {
        public MeshCollider Road { get; private set; }
        public bool Visible { get; private set; } = true;
        public KerbMap Kerbs { get; private set; }
        public GroundSurface Ground { get; private set; }
        public TrackDressing Dressing { get; private set; }
        public TrackSamples Samples { get; private set; }
        public Color Accent { get; private set; }
        /// <summary>The park's trees and bushes (M6h); null without a foliage material.</summary>
        public FoliageRenderer Foliage { get; private set; }
        /// <summary>Where the barriers, signs, stands and towers stand (M6i).</summary>
        public StadiumPlan Stadium { get; private set; }
        /// <summary>The start/finish and sector arches (null until the start is picked, or without a dressing material).</summary>
        public TrackArches Arches { get; private set; }
        /// <summary>The race world of the round in progress (null on the floor).</summary>
        public static TrackWorld Current { get; set; }

        TrackArt _art;
        float _width;
        GameObject _markings, _plain, _ground;
        Transform _overlays;
        Vector3 _startPoint;
        MeshCollider _runoff, _parapets, _barriers;
        GameObject _stadium;
        Material _archMaterial;
        /// <summary>Extra depth (m, world) the ground keeps below the road while the world is squashed in the swell.</summary>
        const float SwellGroundDrop = 0.3f;
        /// <summary>A material slot that fades from what lies under it to its own colour over the swell (M6f).</summary>
        struct Fade { public Renderer r; public int slot, prop; public Color from, to; public bool isFloat; }
        readonly List<Fade> _fades = new List<Fade>();
        float _fade = 1f;
        /// <summary>Extra height (m, world) the paint and kerbs keep above the road while squashed (same reason).</summary>
        const float SwellOverlayLift = 0.12f;

        public static TrackWorld Build(TrackSamples samples, float width, HeightField field, TrackArt art, Transform parent = null, float groundSize = 120000f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var root = new GameObject("TrackWorld");
            if (parent) root.transform.SetParent(parent, false);
            var world = root.AddComponent<TrackWorld>();
            world._art = art;
            world._width = width;
            world.Samples = samples;
            world.Ground = new GroundSurface(samples, width, field);
            Shader.SetGlobalFloat(GroundDetailId, 1f);
            var d = world.Dressing = TrackDressing.Plan(samples, width);
            world.Accent = art ? art.Accent(d.AccentIndex) : Color.blue;
            var deck = TrackDetailBuilder.DeckSamples(samples, world.Ground);

            var road = Part(root.transform, "Road", TrackMeshBuilder.BuildRoad(samples, width, world.Ground, deck),
                art ? art.road : null, art && art.skirt ? art.skirt : art ? art.road : null);
            road.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On; // bridges shade the road below
            world.Road = road.AddComponent<MeshCollider>();
            world.Road.sharedMesh = TrackMeshBuilder.BuildRoadCollider(samples, width);

            // Everything painted on or standing on the road edge, lifted together during the swell.
            world._overlays = new GameObject("Overlays").transform;
            world._overlays.SetParent(root.transform, false);
            var o = world._overlays;
            var paint = Part(o, "Paint", TrackDetailBuilder.BuildPaint(samples, width), art ? art.paintWhite : null, art ? art.paintAccent : null);
            world.Tint(paint, 1);
            var line = Part(o, "RacingLine", TrackDetailBuilder.BuildRacingLine(d), art ? art.racingLine : null);
            var arrows = Part(o, "Arrows", TrackDetailBuilder.BuildArrows(d), art ? art.paintWhite : null);
            var kerbs = Part(o, "Kerbs", TrackDetailBuilder.BuildKerbs(d, deck), art ? art.kerbRed : null, art ? art.kerbWhite : null);
            world.AddFades(paint);
            world.AddFades(arrows);
            world.AddFades(kerbs);
            world._fades.Add(new Fade { r = line.GetComponent<Renderer>(), slot = 0, prop = StrengthId, from = Color.clear, to = Color.white, isFloat = true });
            world.Kerbs = KerbMap.Current = new KerbMap(d);

            var bridges = TrackDetailBuilder.BuildBridges(samples, width, world.Ground, deck);
            var bridgeGo = Part(root.transform, "Bridges", bridges.visual, art ? art.concrete : null, art ? art.paintAccent : null);
            bridgeGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            world.Tint(bridgeGo, 1);
            world.AddFades(bridgeGo);
            if (bridges.collider.vertexCount > 0)
            {
                world._parapets = bridgeGo.AddComponent<MeshCollider>();
                world._parapets.sharedMesh = bridges.collider;
            }
            else Destroy(bridges.collider);

            // The stadium park around the track (M6g: mown lawn, outer grass, backdrop hills), then a level plain to the
            // horizon at the height the ground's outer ring flattens to.
            var groundMat = art ? (art.ground ? art.ground : art.grass) : null;
            world._ground = GroundBuilder.Build(root.transform, world.Ground, groundMat, out _);
            // Gravel lies on the ground, so it moves with it in the swell.
            var runoffMesh = TrackDetailBuilder.BuildRunoff(d, world.Ground, deck);
            if (runoffMesh.vertexCount > 0)
            {
                var runoff = Part(world._ground.transform, "Runoff", runoffMesh, art ? art.gravel : null);
                runoff.GetComponent<MeshRenderer>().receiveShadows = true;
                world._runoff = runoff.AddComponent<MeshCollider>();
                world._runoff.sharedMesh = runoffMesh;
                TrackSurfaces.Register(world._runoff, Surface.Gravel);
                if (art && art.gravel)
                    world._fades.Add(new Fade { r = runoff.GetComponent<Renderer>(), slot = 0, prop = BaseColorId, from = art.gravelAsGrass, to = art.gravel.GetColor(BaseColorId) });
            }
            else Destroy(runoffMesh);

            // Barriers, banners, corner signs, grandstands and light towers (M6i), on the ground like the gravel.
            var stadium = world.Stadium = StadiumPlan.Plan(d, world.Ground, deck);
            if (art && art.dressing) world.BuildStadium(stadium, art.dressing);

            // Trees and bushes (M6h), on the ground so they follow it in the swell, clear of the stands.
            if (art && art.foliage)
            {
                var plan = FoliagePlacer.Plan(world.Ground, samples, stadium.Blocked);
                world.Foliage = FoliageRenderer.Create(world._ground.transform, plan, art.foliage, world);
            }

            world._plain = GroundBuilder.BuildPlain(root.transform, world.Ground, groundMat, groundSize);

            Debug.Log($"[TrackWorld] Built in {sw.ElapsedMilliseconds} ms ({d.Corners.Count} corners, {d.Arrows.Count} arrows, " +
                $"{stadium.Signs.Count} signs, {stadium.Stands.Count} stands, {(world.Foliage ? world.Foliage.InstanceCount : 0)} trees/bushes)");
            return world;
        }

        void BuildStadium(StadiumPlan plan, Material mat)
        {
            _stadium = new GameObject("Stadium");
            var root = _stadium.transform;
            root.SetParent(_ground.transform, false);
            // The dressing fades in from what lies under it at the dive's swap (the plain lawn, or the road under an arch).
            if (_art.grass) Shader.SetGlobalColor(DressLawnId, _art.grass.GetColor(BaseColorId));
            Shader.SetGlobalColor(DressRoadId, _art.roadAverage);
            Shader.SetGlobalFloat(DressFadeId, 1f);

            var barriers = StadiumBuilder.BuildBarriers(plan, Accent);
            var bGo = Part(root, "Barriers", barriers.visual, mat);
            bGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            if (barriers.collider.vertexCount > 0)
            {
                _barriers = bGo.AddComponent<MeshCollider>();
                _barriers.sharedMesh = barriers.collider;
            }
            else Destroy(barriers.collider);
            Part(root, "Signs", StadiumBuilder.BuildSigns(plan), mat).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            Part(root, "Towers", StadiumBuilder.BuildTowers(plan), mat).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            for (int k = 0; k < plan.Stands.Count; k++)
            {
                var s = plan.Stands[k];
                var go = Part(root, $"Stand{k + 1}", StadiumBuilder.BuildStand(s, Accent, Dressing.AccentIndex * 13 + k), mat);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
                // One box keeps cars out of the stand's front and rows.
                var c = new GameObject("Collider");
                c.transform.SetParent(go.transform, false);
                float depth = StadiumPlan.StandDepth + 0.3f, height = StadiumPlan.Podium + StadiumPlan.StandRows * StadiumPlan.RowRise + 1.1f - (s.foot - s.origin.y);
                c.transform.SetPositionAndRotation(s.Point(s.length * 0.5f, depth * 0.5f, (s.foot - s.origin.y) + height * 0.5f),
                    Quaternion.LookRotation(s.outward, Vector3.up));
                c.AddComponent<BoxCollider>().size = new Vector3(s.length, height, depth);
            }
            if (plan.Stands.Count > 0) root.gameObject.AddComponent<Audio.StadiumCrowd>().Init(plan);
            _archMaterial = new Material(mat) { name = "DressingArch" };
            _archMaterial.SetFloat(FadeToRoadId, 1f);
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static readonly int GroundDetailId = Shader.PropertyToID("_RbrGroundDetail");
        static readonly int DressFadeId = Shader.PropertyToID("_RbrDressFade"), DressLawnId = Shader.PropertyToID("_RbrDressFadeLawn"),
            DressRoadId = Shader.PropertyToID("_RbrDressFadeRoad"), FadeToRoadId = Shader.PropertyToID("_FadeToRoad");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), StrengthId = Shader.PropertyToID("_Strength");

        /// <summary>Every slot of a renderer fades from the road's colour to its own (or the accent where tinted).</summary>
        void AddFades(GameObject go)
        {
            var r = go.GetComponent<MeshRenderer>();
            var mats = r.sharedMaterials;
            Color from = _art ? _art.roadAverage : new Color(0.25f, 0.25f, 0.27f);
            for (int s = 0; s < mats.Length; s++)
            {
                if (!mats[s] || !mats[s].HasProperty(BaseColorId)) continue;
                bool accent = _art && mats[s] == _art.paintAccent;
                _fades.Add(new Fade { r = r, slot = s, prop = BaseColorId, from = from, to = accent ? Accent : mats[s].GetColor(BaseColorId) });
            }
        }

        /// <summary>0 = the details look like what lies under them (road / grass, racing line off), 1 = their own colours.</summary>
        public void SetDetailFade(float k)
        {
            k = Mathf.Clamp01(k);
            if (Mathf.Approximately(k, _fade)) return;
            _fade = k;
            // The ground's stripes, texture and colour variation too (the grass disc of the dive is plain lawn).
            Shader.SetGlobalFloat(GroundDetailId, k);
            // The trackside dressing too (it lies flat under the squashed world, coloured like what is under it). Squared:
            // white roofs and walls would otherwise stand out against the lawn within the first frames of the swell.
            Shader.SetGlobalFloat(DressFadeId, k * k);
            var mpb = new MaterialPropertyBlock();
            foreach (var f in _fades)
            {
                if (!f.r) continue;
                f.r.GetPropertyBlock(mpb, f.slot);
                if (f.isFloat) mpb.SetFloat(f.prop, k);
                else mpb.SetColor(f.prop, Color.Lerp(f.from, f.to, k));
                f.r.SetPropertyBlock(mpb, f.slot);
            }
        }

        /// <summary>The track's accent colour on one material slot of a renderer.</summary>
        void Tint(GameObject go, int slot)
        {
            var r = go.GetComponent<MeshRenderer>();
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb, slot);
            mpb.SetColor(BaseColorId, Accent);
            r.SetPropertyBlock(mpb, slot);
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
            // The paint, kerbs and gravel come in with the hills, so nothing pops at the swap.
            SetDetailFade(amount);
            // The dressing stays hidden at the swap itself (squashed flat it only adds shading noise on the lawn).
            bool dress = amount > 0.02f;
            if (_stadium && _stadium.activeSelf != dress) _stadium.SetActive(dress);
            if (Arches && Arches.gameObject.activeSelf != dress) Arches.gameObject.SetActive(dress);
            // Trees grow in a wave outward from the start point as the hills rise.
            if (Foliage) Foliage.SetGrow(amount, _startPoint);
            if (amount >= 1f)
            {
                transform.localPosition = Vector3.zero;
                transform.localScale = Vector3.one;
                if (_ground) _ground.transform.localPosition = Vector3.zero;
                if (_overlays) _overlays.localPosition = Vector3.zero;
            }
            else
            {
                transform.localPosition = new Vector3(0f, pivotHeight * (1f - k), 0f);
                transform.localScale = new Vector3(1f, k, 1f);
                // Squashed, the 0.15 m between road and ground shrinks to a fraction of a millimetre and the ground
                // shows through the road in patches (seen from hundreds of metres up at the swap). Drop the ground by
                // a fixed world distance that fades out as the hills rise (local offset × k = world offset). The paint
                // and kerbs, a few cm above the road, are lifted the same way.
                if (_ground) _ground.transform.localPosition = new Vector3(0f, -SwellGroundDrop * (1f - k) / k, 0f);
                if (_overlays) _overlays.localPosition = new Vector3(0f, SwellOverlayLift * (1f - k) / k, 0f);
            }
        }

        /// <summary>The checkered start/finish line, grid boxes and sector lines (the start is picked after the world is built).</summary>
        public void SetStartLine(StartGrid grid, float startDistance, bool reversed)
        {
            if (_markings) { Destroy(_markings.GetComponent<MeshFilter>().sharedMesh); Destroy(_markings); }
            _startPoint = grid.StartLine(startDistance, reversed).position;
            var mesh = TrackDetailBuilder.BuildStartMarkings(grid, Samples, _width, startDistance, reversed);
            _markings = Part(_overlays ? _overlays : transform, "StartMarkings", mesh,
                _art ? _art.paintWhite : null, _art ? _art.paintBlack : null, _art ? _art.paintAccent : null);
            Tint(_markings, 2);
            _markings.GetComponent<MeshRenderer>().enabled = Visible;
            // The start/finish arch with the start lights, and the sector arches (M6i), standing over the road.
            if (Arches) Destroy(Arches.gameObject);
            Arches = null;
            if (_archMaterial)
            {
                Arches = TrackArches.Build(_overlays ? _overlays : transform, Stadium, startDistance, reversed, _archMaterial, Accent, Dressing.AccentIndex);
                foreach (var r in Arches.GetComponentsInChildren<Renderer>(true)) r.enabled = Visible;
            }
            _fades.RemoveAll(f => !f.r);
            AddFades(_markings);
            float k = _fade;
            _fade = -1f;
            SetDetailFade(k);
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            Shader.SetGlobalFloat(GroundDetailId, 1f);
            Shader.SetGlobalFloat(DressFadeId, 1f);
            if (_barriers && _barriers.sharedMesh) Destroy(_barriers.sharedMesh);
            if (_archMaterial) Destroy(_archMaterial);
            if (Kerbs != null && KerbMap.Current == Kerbs) KerbMap.Current = null;
            TrackSurfaces.Unregister(_runoff);
            // Generated meshes aren't assets; free them with the world.
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh && f.sharedMesh.name.StartsWith("Track")) Destroy(f.sharedMesh);
            if (Road && Road.sharedMesh) Destroy(Road.sharedMesh);
            if (_parapets && _parapets.sharedMesh) Destroy(_parapets.sharedMesh);
        }
    }
}
