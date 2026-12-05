using System.Collections.Generic;
using RubberbandRacing.Net;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Online race HUD and results (M6d, UI Toolkit through <see cref="RaceHudView"/>): start-light gantry, position,
    /// lap and race clock, standings tower, own lap/sector timing with deltas, speed/gear/rpm, minimap, wrong way,
    /// name tags over the other cars, and the results card.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        public PanelSettings panelSettings;
        public StyleSheet styleSheet;
        [Tooltip("Above the lobby/throw UI on the same panel.")]
        public float sortingOrder = 10f;
        public float tagRange = 400f;

        RaceHudView _view;
        UIDocument _doc;
        readonly List<NetworkCar> _order = new List<NetworkCar>();
        readonly List<RaceHudView.StandingRow> _rows = new List<RaceHudView.StandingRow>();
        readonly List<RaceHudView.ResultRow> _results = new List<RaceHudView.ResultRow>();
        readonly List<MinimapElement.Dot> _dots = new List<MinimapElement.Dot>();
        readonly RaceHudView.SectorCell[] _cells = new RaceHudView.SectorCell[LapTiming.Sectors];
        TrackSamples _mapTrack;
        bool _mapStartSet;
        NetworkCar _timingCar;
        int _seenResets;
        bool _finishShown;
        bool _helmetPlayed;

        GamePhaseManager Game => GamePhaseManager.Instance;
        RaceManager Race => RaceManager.Instance;

        void OnEnable()
        {
            var go = new GameObject("RaceHUD Document");
            go.transform.SetParent(transform, false);
            _doc = go.AddComponent<UIDocument>();
            _doc.panelSettings = panelSettings;
            _doc.sortingOrder = sortingOrder;
            var root = _doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0;
            BandToyUI.RegisterRoot(root);
            _view = new RaceHudView(root, styleSheet);
            RaceHudView.Show(_view.Root, false);
        }

        void OnDisable()
        {
            Unhook();
            if (_doc) Destroy(_doc.gameObject);
            _doc = null;
            _view = null;
        }

        void SortCars()
        {
            _order.Clear();
            foreach (var c in NetworkCar.All) if (c.IsSpawned) _order.Add(c);
            _order.Sort((a, b) => (a.Position.Value == 0 ? 99 : a.Position.Value).CompareTo(b.Position.Value == 0 ? 99 : b.Position.Value));
        }

        void LateUpdate()
        {
            if (_view == null) return;
            var gm = Game;
            var view = RaceView.Instance;
            var race = Race;
            bool show = gm != null && gm.IsSpawned && race != null && view != null && view.InRace;
            RaceHudView.Show(_view.Root, show);
            if (!show)
            {
                Unhook();
                _mapTrack = null;
                _finishShown = false;
                _helmetPlayed = false;
                _view.StopHelmet();
                return;
            }
            SortCars();
            double now = gm.ServerNow;
            var phase = gm.Phase.Value;
            _view.Tick();

            if (phase == GamePhase.Results)
            {
                _view.SetRaceVisible(false);
                _view.SetLights(false, 0, 0, false);
                _view.SetWrongWay(false);
                _view.BigMessage(null);
                _view.SetHint("");
                _view.SetStatus("");
                _view.BeginTags();
                _view.EndTags();
                DrawResults(gm);
                return;
            }
            _view.HideResults();

            UpdateLights(race, now);
            bool driving = view.DiveDone && phase == GamePhase.Racing;
            _view.SetRaceVisible(view.DiveDone);
            UpdateTags(view, view.DiveDone);
            UpdateMinimap(gm, view.Target);
            if (!view.DiveDone) return;

            var me = view.Target;
            // The camera has settled on the car: the helmet goes on.
            if (!_helmetPlayed) { _helmetPlayed = true; _view.PlayHelmet(me ? me.Color : Color.white); }
            Hook(me);
            int laps = race.Laps.Value;
            double raceTime = race.RaceTime(now);

            // Position, lap, clock.
            if (me)
            {
                _view.SetPosition(driving ? me.Position.Value : 0, _order.Count);
                string lap = me.Finished ? "FINISHED" : $"LAP {Mathf.Clamp(me.Lap.Value, 1, laps)}/{laps}";
                _view.SetLap(lap, raceTime >= 0 ? HudFormat.Time(raceTime) : "");
            }

            // Tower.
            _rows.Clear();
            float leader = _order.Count > 0 ? _order[0].Progress.Value : 0f;
            float lapLength = RaceTrack.Current != null ? RaceTrack.Current.Samples.length : 4000f;
            foreach (var c in _order)
            {
                string gap;
                if (c.Finished) gap = c == _order[0] ? HudFormat.Time(c.FinishTime.Value) : HudFormat.Gap(c.FinishTime.Value - _order[0].FinishTime.Value);
                else if (c == _order[0]) gap = raceTime >= 0 ? "LEADER" : "";
                else gap = HudFormat.GapMetres((_order[0].Finished ? (laps + 1) * lapLength : leader) - c.Progress.Value, lapLength);
                _rows.Add(new RaceHudView.StandingRow
                {
                    position = c.Position.Value, name = c.DisplayName, color = c.Color, gap = gap,
                    focus = c == me, finished = c.Finished,
                });
            }
            _view.SetStandings(_rows);

            // Speed.
            if (me && me.Car)
            {
                var car = me.Car;
                float kmh = me.SpeedKmh;
                int gear = -2;
                float rpm = 0f;
                if (me.IsOwner) { gear = car.Gear; rpm = car.Rpm; }
                else if (car.spec) gear = car.spec.GearFor(kmh, out rpm);
                float max = car.spec ? car.spec.maxRpm : 12500f;
                _view.SetSpeed(kmh, gear, rpm / max);
            }

            // Own timing (only the owner times laps).
            bool own = me && me.IsOwner;
            if (own)
            {
                var t = me.Timing;
                FillSectors(t, _cells);
                _view.SetTiming(true, HudFormat.Time(me.CurrentLapTime), false, HudFormat.Time(t.LastLap), false,
                    HudFormat.Time(t.BestLap), _cells);
                _view.SetWrongWay(driving && me.Tracker != null && me.Tracker.WrongWay && !me.Finished);
                if (me.Resets != _seenResets) { _seenResets = me.Resets; if (me.IsLocalPlayerCar) _view.Toast("RESET", "bad", 1.2f); }
                if (me.Finished && !_finishShown && me.IsLocalPlayerCar)
                {
                    _finishShown = true;
                    _view.BigMessage($"FINISHED P{me.Position.Value}\n<size=60%>{HudFormat.Time(me.FinishTime.Value)}</size>", 5f);
                }
                _view.SetStatus(me.Autopilot && !me.Finished ? "AUTOPILOT" : "");
                _view.SetHint("R reset · Tab spectate");
            }
            else
            {
                _view.SetTiming(false, null, false, null, false, null, null);
                _view.SetWrongWay(false);
                _view.SetStatus(me ? $"SPECTATING {me.DisplayName.ToUpperInvariant()}" : "");
                _view.SetHint("Tab next car · Esc back");
            }
        }

        /// <summary>Sector cells for the timing panel: finished sectors of this lap against the best lap's.</summary>
        public static void FillSectors(LapTiming t, RaceHudView.SectorCell[] cells)
        {
            int n = cells.Length;
            int current = -1;
            if (t.Running)
            {
                current = 0;
                for (int s = 1; s < n; s++) if (t.Splits[s] > 0) current = s;
            }
            for (int i = 0; i < n; i++)
            {
                var cell = new RaceHudView.SectorCell { current = i == current };
                // Sector i ends at split i+1 (the last one ends at the line, never shown on a running lap).
                if (t.Running && i + 1 < n && t.Splits[i + 1] > 0)
                {
                    double start = i == 0 ? 0 : t.Splits[i];
                    double time = t.Splits[i + 1] - start;
                    var best = t.BestSplits;
                    if (best != null && best[i + 1] > 0)
                    {
                        double bestTime = best[i + 1] - (i == 0 ? 0 : best[i]);
                        double d = time - bestTime;
                        cell.time = HudFormat.Delta(d);
                        cell.sign = d < 0 ? -1 : d > 0 ? 1 : 0;
                    }
                    else cell.time = HudFormat.Num(time, "0.0");
                }
                cells[i] = cell;
            }
        }

        void Hook(NetworkCar car)
        {
            if (car == _timingCar) return;
            Unhook();
            _timingCar = car;
            if (car && car.IsOwner)
            {
                car.Timing.Changed += OnTiming;
                _seenResets = car.Resets;
            }
        }

        void Unhook()
        {
            if (_timingCar) _timingCar.Timing.Changed -= OnTiming;
            _timingCar = null;
        }

        void OnTiming(LapTiming.Event e)
        {
            // The arch over the line flashes as the local car passes it (M6i).
            var arches = TrackWorld.Current ? TrackWorld.Current.Arches : null;
            if (arches) arches.Pulse(e.kind == LapTiming.EventKind.LapDone ? 0 : e.sector);
            if (_view == null || !_timingCar || _timingCar.Finished) return;
            if (e.kind == LapTiming.EventKind.LapDone)
            {
                string delta = double.IsNaN(e.delta) ? "" : "   " + HudFormat.Delta(e.delta);
                _view.Toast($"LAP {e.lap}  {HudFormat.Time(e.time)}{delta}", e.newBest && !double.IsNaN(e.delta) ? "best" : e.delta > 0 ? "bad" : null, 3f);
            }
            else if (!double.IsNaN(e.delta))
                _view.Toast($"S{e.sector}  {HudFormat.Delta(e.delta)}", e.delta < 0 ? "good" : "bad", 2f);
        }

        void UpdateLights(RaceManager race, double now)
        {
            bool on = race.LightsStart.Value > 0d && now >= race.LightsStart.Value - 0.5;
            double sinceOut = now - race.LightsOut.Value;
            if (on && race.LightsOut.Value > 0d && sinceOut > 1.4) on = false;
            bool go = race.LightsOut.Value > 0d && sinceOut >= 0;
            _view.SetLights(on, race.lightCount, race.LitLights(now), go);
            // The start arch's gantry shows the same lights.
            var arches = TrackWorld.Current ? TrackWorld.Current.Arches : null;
            if (arches) arches.SetStartLights(race.LitLights(now), go);
        }

        void UpdateMinimap(GamePhaseManager gm, NetworkCar me)
        {
            var track = RaceTrack.Current;
            if (track == null) return;
            if (_mapTrack != track.Samples)
            {
                _mapTrack = track.Samples;
                var winner = GamePhaseManager.FindBand(gm.WinnerBand.Value);
                _view.Minimap.SetTrack(track.Samples, winner ? winner.Color : new Color(0.95f, 0.55f, 0.2f));
                _mapStartSet = false;
            }
            if (!_mapStartSet && gm.StartChosen.Value)
            {
                var line = track.grid.StartLine(gm.StartDistance.Value, gm.StartReversed.Value);
                _view.Minimap.SetStart(line.position, line.rotation * Vector3.right);
                _mapStartSet = true;
            }
            _dots.Clear();
            foreach (var c in _order)
                _dots.Add(new MinimapElement.Dot { position = c.transform.position, color = c.Color, focus = c == me });
            _view.Minimap.SetDots(_dots);
        }

        void UpdateTags(RaceView view, bool on)
        {
            _view.BeginTags();
            var cam = Camera.main;
            var panel = _view.Root.panel;
            if (on && cam && panel != null)
            {
                foreach (var c in _order)
                {
                    if (c == view.Target) continue;
                    Vector3 world = c.transform.position + Vector3.up * 1.6f;
                    Vector3 vp = cam.WorldToViewportPoint(world);
                    if (vp.z <= 0f || vp.z > tagRange || vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.1f) continue;
                    Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, world, cam);
                    float alpha = Mathf.Clamp01((tagRange - vp.z) / (tagRange * 0.3f));
                    _view.Tag(p, c.DisplayName, c.Color, alpha);
                }
            }
            _view.EndTags();
        }

        void DrawResults(GamePhaseManager gm)
        {
            _results.Clear();
            double winner = _order.Count > 0 && _order[0].Finished ? _order[0].FinishTime.Value : -1;
            foreach (var c in _order)
            {
                string time = !c.Finished ? "DNF" : c == _order[0] ? HudFormat.Time(c.FinishTime.Value) : HudFormat.Gap(c.FinishTime.Value - winner);
                _results.Add(new RaceHudView.ResultRow
                {
                    position = c.Position.Value, name = c.DisplayName, color = c.Color, time = time,
                    best = c.BestLapNet.Value > 0f ? HudFormat.Time(c.BestLapNet.Value) : "—",
                    you = c.IsLocalPlayerCar,
                });
            }
            _view.ShowResults(_results, $"Back to the lobby in {Mathf.CeilToInt(gm.TimeLeft)} s");
        }
    }
}
