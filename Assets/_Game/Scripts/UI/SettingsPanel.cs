using System.Collections.Generic;
using RubberbandRacing.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Settings (M6d): volume sliders per mixer group (saved by <see cref="Mix"/>), graphics quality and fullscreen
    /// (saved in PlayerPrefs, applied at startup), and the controls. Styled by LobbyUI.uss (paper panel).
    /// </summary>
    public class SettingsPanel : VisualElement
    {
        /// <summary>The graphics preset's name (M6l: Low, Medium, High, Ultra; the old index key is ignored).</summary>
        const string QualityKey = "gfx.preset";

        static readonly (string label, Bus[] buses)[] Groups =
        {
            ("Engines", new[] { Bus.Engines }),
            ("Tyres & hits", new[] { Bus.Tyres, Bus.Impacts }),
            ("Rubber band", new[] { Bus.Band }),
            ("Ambience", new[] { Bus.Room, Bus.Outdoor }),
            ("Menus", new[] { Bus.UI }),
            ("Music", new[] { Bus.Music }),
        };

        const string Controls =
            "BAND  Hold left click, swing and release. Curve for spin. Drag the band to tug.\n" +
            "VIEW  Scroll to zoom, drag with the middle mouse button to pan.\n" +
            "CAR  WASD / arrows · R reset to track · Tab spectate · Esc back to your car";

        const string PadControls =
            "BAND  Pull the right stick back and flick it forward (curve it for spin). Left stick moves the hand, hold A to tug.\n" +
            "VIEW  LB / RB zoom, right stick pans, D-pad left / right watches other bands, B back to yours.\n" +
            "CAR  RT throttle, LT brake, left stick steers · Y reset · RB / LB spectate · B back to your car\n" +
            "MENUS  D-pad or left stick to move, A to pick, B to go back, Start for settings";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySaved()
        {
            int q = System.Array.IndexOf(QualitySettings.names, PlayerPrefs.GetString(QualityKey, ""));
            if (q >= 0) QualitySettings.SetQualityLevel(q, true);
        }

        /// <param name="leave">Leaves the session (shown in a session, so a gamepad can leave mid-round).</param>
        public SettingsPanel(System.Action close, System.Action leave = null)
        {
            AddToClassList("panel");
            AddToClassList("settings");

            var title = new Label("Settings");
            title.AddToClassList("panel-title");
            Add(title);

            Add(Heading("Sound"));
            Add(Slider("Master", Mix.MasterVolume, v => Mix.MasterVolume = v));
            foreach (var (label, buses) in Groups)
            {
                var b = buses;
                Add(Slider(label, Mix.GetUserVolume(b[0]), v => { foreach (var x in b) Mix.SetUserVolume(x, v); }));
            }

            Add(Heading("Graphics"));
            var names = new List<string>(QualitySettings.names);
            var quality = new DropdownField("Quality preset", names, QualitySettings.GetQualityLevel());
            quality.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                QualitySettings.SetQualityLevel(i, true);
                PlayerPrefs.SetString(QualityKey, e.newValue);
            });
            Add(quality);
            var full = new Toggle("Fullscreen") { value = Screen.fullScreen };
            full.RegisterValueChangedCallback(e => Screen.fullScreen = e.newValue);
            Add(full);

            Add(Heading("Controls"));
            var controls = new Label(Core.GameInput.UsingPad ? PadControls : Controls);
            controls.AddToClassList("controls");
            Add(controls);

            var row = new VisualElement();
            row.AddToClassList("row");
            var done = new Button(() => { PlayerPrefs.Save(); close?.Invoke(); }) { text = "Done" };
            done.AddToClassList("primary");
            row.Add(done);
            if (leave != null) row.Add(new Button(leave) { text = "Leave session" });
            Add(row);
        }

        static Label Heading(string text)
        {
            var l = new Label(text);
            l.AddToClassList("small-heading");
            return l;
        }

        static Slider Slider(string label, float value, System.Action<float> set)
        {
            var s = new Slider(label, 0f, 1f) { value = value };
            s.RegisterValueChangedCallback(e => set(e.newValue));
            return s;
        }
    }
}
