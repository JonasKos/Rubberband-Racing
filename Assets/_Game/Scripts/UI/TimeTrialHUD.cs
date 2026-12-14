using System.Collections.Generic;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>Time trial HUD (TrackLab): the race HUD's view fed from <see cref="TimeTrial"/>.</summary>
    public class TimeTrialHUD : MonoBehaviour
    {
        public TimeTrial timeTrial;
        public PanelSettings panelSettings;
        public StyleSheet styleSheet;
        public Color trackColor = new Color(0.95f, 0.55f, 0.2f);

        UIDocument _doc;
        RaceHudView _view;
        TrackSamples _mapTrack;
        TimeTrial _hooked;
        readonly RaceHudView.SectorCell[] _cells = new RaceHudView.SectorCell[LapTiming.Sectors];
        readonly List<MinimapElement.Dot> _dots = new List<MinimapElement.Dot>();

        void OnEnable()
        {
            if (!timeTrial) timeTrial = FindAnyObjectByType<TimeTrial>();
            var go = new GameObject("TimeTrialHUD Document");
            go.transform.SetParent(transform, false);
            _doc = go.AddComponent<UIDocument>();
            _doc.panelSettings = panelSettings;
            var root = _doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            _view = new RaceHudView(root, styleSheet);
            RaceHudView.Show(_view.Root, false);
        }

        void OnDisable()
        {
            if (_hooked) _hooked.Flashed -= OnFlash;
            _hooked = null;
            if (_doc) Destroy(_doc.gameObject);
            _doc = null;
            _view = null;
        }

        bool _wasOn;

        void OnFlash(string text, string style) => _view?.Toast(text, style, 2.5f);

        void LateUpdate()
        {
            if (_view == null) return;
            var tt = timeTrial;
            bool on = tt && tt.Active && tt.Car;
            RaceHudView.Show(_view.Root, on);
            if (!on) { _mapTrack = null; _wasOn = false; return; }
            if (!_wasOn) { _wasOn = true; _view.FadeInRace(); }
            if (_hooked != tt) { if (_hooked) _hooked.Flashed -= OnFlash; _hooked = tt; tt.Flashed += OnFlash; }
            _view.Tick();

            var car = tt.Car;
            var t = tt.Timing;
            _view.SetPosition(0, 0);
            _view.SetLap(t.Lap > 0 ? $"LAP {t.Lap}" : "OUT LAP", HudFormat.Num(tt.Samples.length / 1000f, "0.00") + " km");
            _view.SetStandings(null);
            _view.SetSpeed(car.SpeedKmh, car.Gear, car.spec ? car.Rpm / car.spec.maxRpm : 0f);
            RaceHUD.FillSectors(t, _cells);
            _view.SetTiming(true, HudFormat.Time(t.Current(tt.Now)), t.Running && !t.LapValid,
                HudFormat.Time(t.LastLap), t.LastLap >= 0 && !t.LastValid, HudFormat.Time(t.BestLap), _cells);
            _view.SetWrongWay(tt.Tracker != null && tt.Tracker.WrongWay);
            _view.BigMessage(t.Running || (tt.Tracker != null && tt.Tracker.WrongWay) ? null : "CROSS THE LINE TO START THE CLOCK");
            _view.SetStatus(tt.Autopilot ? "AUTOPILOT" : car.WheelsOnGrass > 0 ? "GRASS" : "");
            _view.SetHint(Core.GameInput.UsingPad ? "Y reset · View grid · X autopilot · B exit" : "R reset · Backspace grid · P autopilot · Esc exit");

            if (_mapTrack != tt.Samples)
            {
                _mapTrack = tt.Samples;
                _view.Minimap.SetTrack(_mapTrack, trackColor);
                var line = tt.StartLine;
                _view.Minimap.SetStart(line.position, line.rotation * Vector3.right);
            }
            _dots.Clear();
            _dots.Add(new MinimapElement.Dot { position = car.transform.position, color = new Color(0.2f, 0.8f, 1f), focus = true });
            _view.Minimap.SetDots(_dots);
        }
    }
}
