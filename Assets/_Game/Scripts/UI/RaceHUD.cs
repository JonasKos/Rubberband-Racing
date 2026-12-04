using System.Collections.Generic;
using RubberbandRacing.Net;
using RubberbandRacing.Race;
using UnityEngine;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Race HUD and results (OnGUI placeholder until the M6 HUD): start lights, position, lap, race clock, standings,
    /// speed, own lap times, wrong way, name tags over the other cars, and the results table.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        GUIStyle _big, _mid, _small, _box, _center, _tag, _row;
        Texture2D _circle;
        readonly List<NetworkCar> _order = new List<NetworkCar>();

        GamePhaseManager Game => GamePhaseManager.Instance;
        RaceManager Race => RaceManager.Instance;

        static string Format(double t)
        {
            if (t < 0) return "-:--.---";
            int m = (int)(t / 60.0);
            return $"{m}:{t - m * 60.0:00.000}";
        }

        void Styles()
        {
            if (_big != null) return;
            _big = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, richText = true };
            _mid = new GUIStyle(GUI.skin.label) { fontSize = 20, richText = true };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            _box = new GUIStyle(GUI.skin.box) { fontSize = 16, richText = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(12, 12, 10, 10) };
            _center = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            _tag = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _row = new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            _circle = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "LightCircle" };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f));
                _circle.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(31f - d)));
            }
            _circle.Apply();
        }

        void SortCars()
        {
            _order.Clear();
            foreach (var c in NetworkCar.All) if (c.IsSpawned) _order.Add(c);
            _order.Sort((a, b) => (a.Position.Value == 0 ? 99 : a.Position.Value).CompareTo(b.Position.Value == 0 ? 99 : b.Position.Value));
        }

        void OnGUI()
        {
            var gm = Game;
            var view = RaceView.Instance;
            var race = Race;
            if (gm == null || !gm.IsSpawned || race == null || view == null || !view.InRace) return;
            Styles();
            SortCars();
            double now = gm.ServerNow;
            var phase = gm.Phase.Value;

            if (phase == GamePhase.Results) { DrawResults(gm); return; }

            if (view.DiveDone) DrawNameTags(view);
            DrawLights(race, now);
            if (phase != GamePhase.Racing) return;

            var me = view.Target;
            int laps = race.Laps.Value;
            double raceTime = race.RaceTime(now);

            // Top left: position, lap, clock, standings.
            if (me)
            {
                string pos = me.Position.Value > 0 ? $"P{me.Position.Value}<size=22>/{_order.Count}</size>" : "";
                GUI.Label(new Rect(20, 10, 300, 56), pos, _big);
                string lap = me.Finished ? "Finished" : $"Lap {Mathf.Clamp(me.Lap.Value, 1, laps)}/{laps}";
                GUI.Label(new Rect(22, 62, 400, 28), $"{lap}    {Format(raceTime)}", _mid);
            }
            float y = 96;
            float leader = _order.Count > 0 ? _order[0].Progress.Value : 0f;
            float lapLength = RaceTrack.Current != null ? RaceTrack.Current.Samples.length : 4000f;
            foreach (var c in _order)
            {
                string gap;
                if (c.Finished) gap = Format(c.FinishTime.Value);
                else if (c == _order[0]) gap = "Leader";
                else
                {
                    float behind = (_order[0].Finished ? (laps + 1) * lapLength : leader) - c.Progress.Value;
                    gap = behind >= lapLength ? $"+{Mathf.FloorToInt(behind / lapLength)} lap" : $"+{behind:0} m";
                }
                string col = ColorUtility.ToHtmlStringRGB(c.Color);
                string name = c == me ? $"<b>{c.DisplayName}</b>" : c.DisplayName;
                GUI.Label(new Rect(22, y, 360, 22), $"{c.Position.Value,2}  <color=#{col}>■</color> {name}  <color=#ccc>{gap}</color>", _small);
                y += 20;
            }

            if (me && me.Car)
            {
                var car = me.Car;
                GUI.Label(new Rect(24, Screen.height - 104, 400, 56), $"{me.SpeedKmh:0} <size=20>km/h</size>", _big);
                if (me.IsOwner) GUI.Label(new Rect(26, Screen.height - 46, 400, 28), $"Gear <b>{(car.Gear < 0 ? "R" : car.Gear.ToString())}</b>", _mid);

                if (me.IsOwner)
                {
                    string times = $"Current  {Format(me.CurrentLapTime)}\nLast     {Format(me.LastLap)}\nBest     {Format(me.BestLap)}";
                    GUI.Box(new Rect(Screen.width - 260, 10, 250, 86), times, _box);
                    if (me.Tracker != null && me.Tracker.WrongWay)
                        GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 40), "<color=#f44>WRONG WAY</color>", _center);
                    if (me.Autopilot && !me.Finished)
                        GUI.Label(new Rect(Screen.width - 260, 100, 250, 22), "<color=#8cf>Autopilot</color>", _small);
                }
                else GUI.Label(new Rect(0, Screen.height - 40, Screen.width, 30), $"Spectating {me.DisplayName} · Tab next car · Esc back", _tag);
            }
            if (me && me.Finished && me.IsOwner)
                GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 40), $"Finished P{me.Position.Value} · {Format(me.FinishTime.Value)}", _center);
            GUI.Label(new Rect(Screen.width - 420, Screen.height - 26, 410, 22), "R reset · Tab spectate", _small);
        }

        void DrawLights(RaceManager race, double now)
        {
            if (race.LightsStart.Value <= 0d || now < race.LightsStart.Value - 0.5) return;
            double sinceOut = now - race.LightsOut.Value;
            if (sinceOut > 1.2) return;
            int lit = race.LitLights(now);
            float size = 56f, gap = 14f;
            float total = race.lightCount * size + (race.lightCount - 1) * gap;
            float x0 = (Screen.width - total) * 0.5f, y0 = Screen.height * 0.12f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x0 - 14, y0 - 14, total + 28, size + 28), Texture2D.whiteTexture);
            for (int i = 0; i < race.lightCount; i++)
            {
                GUI.color = i < lit ? new Color(1f, 0.1f, 0.1f) : new Color(0.18f, 0.05f, 0.05f);
                GUI.DrawTexture(new Rect(x0 + i * (size + gap), y0, size, size), _circle);
            }
            GUI.color = Color.white;
            if (sinceOut >= 0) GUI.Label(new Rect(0, y0 + size + 24, Screen.width, 50), "<color=#6f6>GO!</color>", _center);
        }

        void DrawNameTags(RaceView view)
        {
            var cam = Camera.main;
            if (!cam) return;
            foreach (var c in _order)
            {
                if (c == view.Target) continue;
                Vector3 world = c.transform.position + Vector3.up * 1.8f;
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f || sp.z > 400f) continue;
                var rect = new Rect(sp.x - 80, Screen.height - sp.y - 20, 160, 20);
                GUI.color = Color.black;
                GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), c.DisplayName, _tag);
                GUI.color = c.Color;
                GUI.Label(rect, c.DisplayName, _tag);
                GUI.color = Color.white;
            }
        }

        void DrawResults(GamePhaseManager gm)
        {
            float w = 520, h = 90 + _order.Count * 30;
            var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.4f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 10, w, 36), "Results", _center);
            float y = r.y + 54;
            double winner = _order.Count > 0 && _order[0].Finished ? _order[0].FinishTime.Value : -1;
            foreach (var c in _order)
            {
                string col = ColorUtility.ToHtmlStringRGB(c.Color);
                string time = !c.Finished ? "DNF" : c == _order[0] ? Format(c.FinishTime.Value) : $"+{c.FinishTime.Value - winner:0.000}";
                string you = c.IsLocalPlayerCar ? "  (you)" : "";
                GUI.Label(new Rect(r.x + 24, y, 60, 28), $"<b>P{c.Position.Value}</b>", _row);
                GUI.Label(new Rect(r.x + 84, y, 280, 28), $"<color=#{col}>■</color> {c.DisplayName}{you}", _row);
                GUI.Label(new Rect(r.x + 360, y, 140, 28), time, _row);
                y += 30;
            }
            int secs = Mathf.CeilToInt(gm.TimeLeft);
            GUI.Label(new Rect(r.x, r.yMax - 4, w, 26), $"Back to the lobby in {secs} s", _tag);
        }
    }
}
