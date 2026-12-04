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
        const string QualityKey = "gfx.quality";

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
            "BAND  hold LMB, swing and let go to throw · press on your band and pull to tug\n" +
            "CAR  WASD / arrows or a gamepad · R reset to track · Tab spectate · Esc back to your car";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySaved()
        {
            int q = PlayerPrefs.GetInt(QualityKey, -1);
            if (q >= 0 && q < QualitySettings.names.Length) QualitySettings.SetQualityLevel(q, true);
        }

        public SettingsPanel(System.Action close)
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
            var quality = new DropdownField("Quality", names, QualitySettings.GetQualityLevel());
            quality.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                QualitySettings.SetQualityLevel(i, true);
                PlayerPrefs.SetInt(QualityKey, i);
            });
            Add(quality);
            var full = new Toggle("Fullscreen") { value = Screen.fullScreen };
            full.RegisterValueChangedCallback(e => Screen.fullScreen = e.newValue);
            Add(full);

            Add(Heading("Racing"));
            var helmet = new Toggle("Helmet intro") { value = RaceHudView.HelmetEnabled };
            helmet.RegisterValueChangedCallback(e => RaceHudView.HelmetEnabled = e.newValue);
            Add(helmet);

            Add(Heading("Controls"));
            var controls = new Label(Controls);
            controls.AddToClassList("controls");
            Add(controls);

            var row = new VisualElement();
            row.AddToClassList("row");
            var done = new Button(() => { PlayerPrefs.Save(); close?.Invoke(); }) { text = "Done" };
            done.AddToClassList("primary");
            row.Add(done);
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
