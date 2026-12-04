using System.Collections.Generic;
using RubberbandRacing.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// The race HUD's visual tree (UI Toolkit, built in code, styled by RaceHud.uss), shared by the online race
    /// (<see cref="RaceHUD"/>) and the offline time trial (<see cref="TimeTrialHUD"/>). It only shows what it is
    /// given; the two drivers decide what that is. Nothing here takes pointer input.
    /// </summary>
    public class RaceHudView
    {
        public struct StandingRow
        {
            public int position;
            public string name;
            public Color color;
            public string gap;
            public bool focus, finished;
        }

        public struct ResultRow
        {
            public int position;
            public string name;
            public Color color;
            public string time, best;
            public bool you;
        }

        public struct SectorCell
        {
            /// <summary>Sector time, or empty.</summary>
            public string time;
            /// <summary>-1 faster than best, +1 slower, 0 no comparison.</summary>
            public int sign;
            public bool current;
        }

        public readonly VisualElement Root;
        public readonly MinimapElement Minimap;

        readonly VisualElement _race;
        // Position + lap
        readonly VisualElement _posBlock;
        readonly Label _pos, _posOf, _lap, _clock;
        // Tower
        readonly VisualElement _tower;
        readonly List<(VisualElement row, Label pos, VisualElement chip, Label name, Label gap)> _rows = new List<(VisualElement, Label, VisualElement, Label, Label)>();
        // Timing
        readonly VisualElement _timing;
        readonly Label _current, _currentTag, _last, _best;
        readonly Label[] _sectors = new Label[3];
        // Speed
        readonly VisualElement _speedo;
        readonly RpmArcElement _rpm;
        readonly Label _speed, _gear;
        // Center
        readonly StartLightsElement _lights;
        readonly Label _go, _wrongWay, _toast, _bigMessage, _hint, _status;
        float _toastUntil, _bigUntil;
        // Name tags
        readonly VisualElement _tags;
        readonly List<Label> _tagPool = new List<Label>();
        int _tagsUsed;
        // Results
        readonly VisualElement _results, _resultRows;
        readonly Label _resultsFooter, _resultsTitle;
        int _lastPosition;
        // Helmet intro
        readonly HelmetVisorElement _helmet;
        float _helmetT = -1f;
        bool _helmetSound;
        const float HelmetDrop = 0.55f, HelmetHold = 1.6f, HelmetFade = 0.9f;
        const string HelmetKey = "ui.helmet";

        /// <summary>Play the helmet intro when the camera settles on the car (setting, on by default).</summary>
        public static bool HelmetEnabled
        {
            get => PlayerPrefs.GetInt(HelmetKey, 1) != 0;
            set => PlayerPrefs.SetInt(HelmetKey, value ? 1 : 0);
        }

        public RaceHudView(VisualElement parent, StyleSheet style)
        {
            Root = El("hud-root");
            if (style) Root.styleSheets.Add(style);
            Root.style.position = Position.Absolute;
            Root.style.left = Root.style.top = Root.style.right = Root.style.bottom = 0;
            parent.Add(Root);

            _tags = El("tags", Root);
            _race = El("hud-race", Root);

            // Top left: position + lap + clock, then the tower.
            var tl = El("hud-tl", _race);
            _posBlock = El("pos-block", tl);
            _pos = Text("pos", _posBlock);
            _posOf = Text("pos-of", _posBlock);
            var lapRow = El("lap-row", tl);
            _lap = Text("lap", lapRow);
            _clock = Text("clock", lapRow);
            _tower = El("tower", tl);

            // Top right: timing.
            _timing = El("timing", _race);
            var cur = El("timing-current", _timing);
            _currentTag = Text("timing-tag", cur, "LAP");
            _current = Text("timing-big", cur, HudFormat.NoTime);
            var sec = El("sectors", _timing);
            for (int i = 0; i < 3; i++) _sectors[i] = Text("sector", sec, $"S{i + 1}");
            _last = TimingRow("LAST");
            _best = TimingRow("BEST");

            // Bottom right: speed.
            _speedo = El("speedo", _race);
            _rpm = new RpmArcElement();
            _rpm.AddToClassList("rpm");
            _speedo.Add(_rpm);
            var sc = El("speedo-center", _speedo);
            _speed = Text("speed", sc, "0");
            Text("speed-unit", sc, "KM/H");
            _gear = Text("gear", sc, "N");

            // Bottom left: minimap.
            Minimap = new MinimapElement();
            _race.Add(Minimap);

            // The helmet sits over the driving HUD (whose panels move inside the visor while it is on).
            _helmet = new HelmetVisorElement();
            Root.Add(_helmet);
            Show(_helmet, false);

            // Centre column.
            var center = El("hud-center", Root);
            _lights = new StartLightsElement();
            center.Add(_lights);
            _go = Text("go", center, "GO!");
            _wrongWay = Text("wrong-way", center, "WRONG WAY");
            _bigMessage = Text("big-message", center);
            _toast = Text("toast", center);

            _status = Text("status", Root);
            _hint = Text("hint", Root);

            // Results.
            _results = El("results", Root);
            var card = El("results-card", _results);
            _resultsTitle = Text("results-title", card, "RESULTS");
            var head = El("result-row", card);
            head.AddToClassList("result-head");
            Text("r-pos", head, "POS");
            Text("r-name", head, "DRIVER");
            Text("r-time", head, "TIME");
            Text("r-best", head, "BEST LAP");
            _resultRows = El("result-rows", card);
            _resultsFooter = Text("results-footer", card);

            Show(_results, false);
            Show(_lights, false);
            Show(_go, false);
            Show(_wrongWay, false);
            Show(_bigMessage, false);
            Show(_toast, false);
        }

        // ── Building helpers ────────────────────────────────────────────────────────────────
        static VisualElement El(string cls, VisualElement parent = null)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            parent?.Add(e);
            return e;
        }

        static Label Text(string cls, VisualElement parent, string text = "")
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            parent.Add(l);
            return l;
        }

        Label TimingRow(string tag)
        {
            var row = El("timing-row", _timing);
            Text("timing-tag", row, tag);
            return Text("timing-value", row, HudFormat.NoTime);
        }

        public static void Show(VisualElement e, bool v)
        {
            var d = v ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != d) e.style.display = d;
        }

        static void SetText(Label l, string t)
        {
            if (l.text != t) l.text = t;
        }

        // ── Public API ─────────────────────────────────────────────────────────────────────
        /// <summary>Shows or hides the driving HUD (tower, timing, speed, minimap); centre messages stay.</summary>
        public void SetRaceVisible(bool v) => Show(_race, v);

        public void SetPosition(int position, int total)
        {
            Show(_posBlock, position > 0);
            if (position <= 0) return;
            SetText(_pos, position.ToString());
            SetText(_posOf, $"{HudFormat.Ordinal(position)}\n/{total}");
            if (_lastPosition > 0 && position != _lastPosition)
            {
                _posBlock.RemoveFromClassList("pos-up");
                _posBlock.RemoveFromClassList("pos-down");
                _posBlock.AddToClassList(position < _lastPosition ? "pos-up" : "pos-down");
                _posBlock.schedule.Execute(() => { _posBlock.RemoveFromClassList("pos-up"); _posBlock.RemoveFromClassList("pos-down"); }).StartingIn(700);
            }
            _lastPosition = position;
        }

        public void SetLap(string lap, string clock)
        {
            SetText(_lap, lap);
            SetText(_clock, clock);
            Show(_clock, !string.IsNullOrEmpty(clock));
        }

        public void SetStandings(IReadOnlyList<StandingRow> rows)
        {
            Show(_tower, rows != null && rows.Count > 0);
            if (rows == null) return;
            while (_rows.Count < rows.Count)
            {
                var row = El("tower-row", _tower);
                var pos = Text("tower-pos", row);
                var chip = El("tower-chip", row);
                var name = Text("tower-name", row);
                var gap = Text("tower-gap", row);
                _rows.Add((row, pos, chip, name, gap));
            }
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                bool on = i < rows.Count;
                Show(r.row, on);
                if (!on) continue;
                var d = rows[i];
                SetText(r.pos, d.position > 0 ? d.position.ToString() : "-");
                r.chip.style.backgroundColor = d.color;
                SetText(r.name, d.name);
                SetText(r.gap, d.gap);
                r.row.EnableInClassList("tower-focus", d.focus);
                r.row.EnableInClassList("tower-finished", d.finished);
            }
        }

        public void SetTiming(bool visible, string current, bool currentInvalid, string last, bool lastInvalid, string best, SectorCell[] sectors)
        {
            Show(_timing, visible);
            if (!visible) return;
            SetText(_current, current);
            _current.EnableInClassList("invalid", currentInvalid);
            SetText(_currentTag, currentInvalid ? "INVALID" : "LAP");
            _currentTag.EnableInClassList("invalid", currentInvalid);
            SetText(_last, last);
            _last.EnableInClassList("invalid", lastInvalid);
            SetText(_best, best);
            for (int i = 0; i < _sectors.Length; i++)
            {
                var s = sectors != null && i < sectors.Length ? sectors[i] : default;
                SetText(_sectors[i], string.IsNullOrEmpty(s.time) ? $"S{i + 1}" : s.time);
                _sectors[i].EnableInClassList("sector-faster", s.sign < 0);
                _sectors[i].EnableInClassList("sector-slower", s.sign > 0);
                _sectors[i].EnableInClassList("sector-current", s.current);
            }
        }

        /// <summary>Gear &lt; 0 = reverse, 0 = neutral, below -1 hides the gear.</summary>
        public void SetSpeed(float kmh, int gear, float rpm01)
        {
            SetText(_speed, Mathf.RoundToInt(Mathf.Abs(kmh)).ToString());
            Show(_gear, gear >= -1);
            SetText(_gear, gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString());
            _rpm.SetRpm(rpm01);
            _speedo.EnableInClassList("redline", rpm01 > 0.94f);
        }

        public void SetLights(bool visible, int count, int lit, bool go)
        {
            Show(_lights, visible);
            Show(_go, visible && go);
            if (visible) _lights.Set(count, lit, go);
        }

        public void SetWrongWay(bool on) => Show(_wrongWay, on);

        /// <summary>A short line under the lights (lap times, sector deltas, resets). <paramref name="cls"/>: good/bad/best.</summary>
        public void Toast(string text, string cls = null, float seconds = 2.5f)
        {
            SetText(_toast, text);
            foreach (var c in new[] { "good", "bad", "best" }) _toast.EnableInClassList(c, c == cls);
            _toastUntil = Time.unscaledTime + seconds;
            Show(_toast, true);
            _toast.RemoveFromClassList("toast-in");
            _toast.schedule.Execute(() => _toast.AddToClassList("toast-in")).StartingIn(16);
        }

        /// <summary>A big centred line (e.g. "FINISHED P2"); empty hides it. Seconds &lt;= 0 keeps it up.</summary>
        public void BigMessage(string text, float seconds = 0f)
        {
            Show(_bigMessage, !string.IsNullOrEmpty(text));
            SetText(_bigMessage, text ?? "");
            _bigUntil = seconds > 0f ? Time.unscaledTime + seconds : float.MaxValue;
        }

        public void SetHint(string text) => SetText(_hint, text ?? "");

        /// <summary>A small coloured status line above the hint (autopilot, spectating).</summary>
        public void SetStatus(string text) { SetText(_status, text ?? ""); Show(_status, !string.IsNullOrEmpty(text)); }

        /// <summary>
        /// Helmet intro: the helmet drops over the screen with the HUD inside its visor, holds, then fades away and
        /// the HUD glides out to the screen corners.
        /// </summary>
        public void PlayHelmet(Color stripe)
        {
            if (!HelmetEnabled) { StopHelmet(); return; }
            _helmet.SetColor(stripe);
            _helmetT = 0f;
            _helmetSound = false;
            _race.AddToClassList("in-visor");
            Show(_helmet, true);
            ApplyHelmet();
        }

        public void StopHelmet()
        {
            _helmetT = -1f;
            Show(_helmet, false);
            _race.RemoveFromClassList("in-visor");
            _race.style.translate = new Translate(0, 0);
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.4f, c3 = c1 + 1f;
            x -= 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        void ApplyHelmet()
        {
            float t = _helmetT;
            float drop = t < HelmetDrop ? EaseOutBack(Mathf.Clamp01(t / HelmetDrop)) : 1f;
            var tr = new Translate(0, Length.Percent(-100f * (1f - drop)));
            _helmet.style.translate = tr;
            _race.style.translate = tr;
            float fadeT = t - HelmetDrop - HelmetHold;
            _helmet.style.opacity = fadeT <= 0f ? 1f : 1f - Mathf.Clamp01(fadeT / HelmetFade);
            if (fadeT > 0f) _race.RemoveFromClassList("in-visor");
            if (!_helmetSound && t >= HelmetDrop * 0.75f)
            {
                _helmetSound = true;
                Mix.Play2D(Sfx.Helmet, Bus.UI, 0.9f);
            }
            if (fadeT >= HelmetFade) StopHelmet();
        }

        public void Tick()
        {
            if (_helmetT >= 0f)
            {
                _helmetT += Mathf.Min(Time.unscaledDeltaTime, 1f / 20f); // a spawn hitch must not skip the drop
                ApplyHelmet();
            }
            if (_toast.style.display == DisplayStyle.Flex && Time.unscaledTime > _toastUntil)
            {
                Show(_toast, false);
                _toast.RemoveFromClassList("toast-in");
            }
            if (_bigMessage.style.display == DisplayStyle.Flex && Time.unscaledTime > _bigUntil) Show(_bigMessage, false);
        }

        // ── Name tags ──────────────────────────────────────────────────────────────────────
        public void BeginTags() => _tagsUsed = 0;

        /// <summary>A name over a car, at a screen position from <see cref="RuntimePanelUtils.CameraTransformWorldToPanel"/>.</summary>
        public void Tag(Vector2 panelPos, string text, Color color, float alpha)
        {
            if (_tagsUsed == _tagPool.Count) _tagPool.Add(Text("tag", _tags));
            var l = _tagPool[_tagsUsed++];
            SetText(l, text);
            l.style.color = color;
            l.style.opacity = alpha;
            l.style.left = panelPos.x;
            l.style.top = panelPos.y;
            Show(l, true);
        }

        public void EndTags()
        {
            for (int i = _tagsUsed; i < _tagPool.Count; i++) Show(_tagPool[i], false);
        }

        // ── Results ────────────────────────────────────────────────────────────────────────
        public void ShowResults(IReadOnlyList<ResultRow> rows, string footer)
        {
            bool first = _results.style.display != DisplayStyle.Flex;
            Show(_results, true);
            SetText(_resultsFooter, footer);
            if (!first && _resultRows.childCount == rows.Count) return;
            _resultRows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                var d = rows[i];
                var row = El("result-row", _resultRows);
                if (d.position >= 1 && d.position <= 3) row.AddToClassList($"podium-{d.position}");
                if (d.you) row.AddToClassList("result-you");
                Text("r-pos", row, d.position > 0 ? d.position.ToString() : "-");
                var nameCell = El("r-name", row);
                var chip = El("tower-chip", nameCell);
                chip.style.backgroundColor = d.color;
                Text("r-name-text", nameCell, d.name + (d.you ? "  (YOU)" : ""));
                Text("r-time", row, d.time);
                Text("r-best", row, d.best);
                // Stagger the rows in.
                int delay = 120 + i * 90;
                row.schedule.Execute(() => row.AddToClassList("row-in")).StartingIn(delay);
            }
            _results.RemoveFromClassList("results-in");
            _results.schedule.Execute(() => _results.AddToClassList("results-in")).StartingIn(16);
        }

        public void HideResults()
        {
            if (_results.style.display == DisplayStyle.Flex) _resultRows.Clear();
            Show(_results, false);
        }
    }
}
