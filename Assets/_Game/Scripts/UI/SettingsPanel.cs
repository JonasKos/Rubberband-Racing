using System.Collections.Generic;
using RubberbandRacing.Audio;
using RubberbandRacing.Look;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubberbandRacing.UI
{
    /// <summary>
    /// Settings (M6d): volume sliders per mixer group (saved by <see cref="Mix"/>), graphics quality (saved in
    /// PlayerPrefs, applied at startup), resolution and fullscreen (remembered by Unity), and the controls. Styled by LobbyUI.uss (paper panel).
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
            GraphicsOptions.Load();
        }

        /// <param name="leave">Leaves the session (shown in a session, so a gamepad can leave mid-round).</param>
        public SettingsPanel(System.Action close, System.Action leave = null)
        {
            AddToClassList("panel");
            AddToClassList("settings");

            var title = new Label("Settings");
            title.AddToClassList("panel-title");
            Add(title);

            // Keep the actions on screen even on wide displays and with the longer pad legend.
            var tabs = new VisualElement();
            tabs.AddToClassList("row");
            tabs.AddToClassList("settings-tabs");
            Add(tabs);
            var controls = new Label(Core.GameInput.UsingPad ? PadControls : Controls);
            controls.AddToClassList("controls");
            var pages = new[] { GraphicsPage(), SoundPage(), controls };
            var labels = new[] { "Graphics", "Sound", "Controls" };
            void SelectPage(int index)
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    tabs[i].EnableInClassList("selected", i == index);
                    pages[i].style.display = i == index ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
            for (int i = 0; i < pages.Length; i++)
            {
                int index = i;
                tabs.Add(new Button(() => SelectPage(index)) { text = labels[i] });
                Add(pages[i]);
            }
            SelectPage(0);

            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("settings-actions");
            var done = new Button(() => { PlayerPrefs.Save(); close?.Invoke(); }) { text = "Done" };
            done.AddToClassList("primary");
            row.Add(done);
            if (leave != null) row.Add(new Button(leave) { text = "Leave session" });
            Add(row);
        }

        static VisualElement SoundPage()
        {
            var page = new VisualElement();
            page.Add(Slider("Master", Mix.MasterVolume, v => Mix.MasterVolume = v));
            foreach (var (label, buses) in Groups)
            {
                var b = buses;
                page.Add(Slider(label, Mix.GetUserVolume(b[0]), v => { foreach (var x in b) Mix.SetUserVolume(x, v); }));
            }
            return page;
        }

        static VisualElement GraphicsPage()
        {
            var page = new VisualElement();
            var names = new List<string>(QualitySettings.names);
            var quality = new DropdownField("Quality preset", names, QualitySettings.GetQualityLevel());
            quality.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                QualitySettings.SetQualityLevel(i, true);
                PlayerPrefs.SetString(QualityKey, e.newValue);
            });
            page.Add(quality);
            page.Add(ResolutionDropdown());
            var full = new Toggle("Fullscreen") { value = Screen.fullScreen };
            full.RegisterValueChangedCallback(e => Screen.fullScreen = e.newValue);
            page.Add(full);

            var heading = new Label("Advanced graphics");
            heading.AddToClassList("small-heading");
            page.Add(heading);
            var dlss = new DropdownField("NVIDIA DLSS", new List<string>
            {
                "Off", "Quality", "Balanced", "Performance", "Ultra Performance", "DLAA (native)"
            }, (int)GraphicsOptions.Dlss);
            if (!GraphicsOptions.DlssSupported)
            {
                dlss.SetValueWithoutNotify("Unavailable");
                dlss.SetEnabled(false);
            }
            var dlssNote = Note(DlssDescription());
            dlss.RegisterValueChangedCallback(_ =>
            {
                GraphicsOptions.SetDlss((GraphicsOptions.DlssMode)dlss.index);
                dlssNote.text = DlssDescription();
            });
            page.Add(dlss);
            page.Add(dlssNote);

            var rays = new DropdownField("Ray tracing", new List<string> { "Off", "Road reflections", "Full ray tracing" },
                (int)GraphicsOptions.RayTracing);
            if (!GraphicsOptions.RayTracingSupported)
            {
                rays.SetValueWithoutNotify("Unavailable");
                rays.SetEnabled(false);
            }
            var rayNote = Note(RayDescription());
            rays.RegisterValueChangedCallback(_ =>
            {
                GraphicsOptions.SetRayTracing((GraphicsOptions.RayMode)rays.index);
                rayNote.text = RayDescription();
            });
            page.Add(rays);
            page.Add(rayNote);
            return page;
        }

        static string RayDescription()
        {
            if (!GraphicsOptions.RayTracingSupported) return "Ray tracing requires DirectX 12 and a GPU with inline ray tracing.";
            return GraphicsOptions.RayTracing switch
            {
                GraphicsOptions.RayMode.RoadReflections => "Traces cars and scenery in wet asphalt, even outside the camera view.",
                GraphicsOptions.RayMode.Full => "Adds reflections on car paint, soft sun shadows and global illumination. Highest GPU cost.",
                _ => "Uses the preset's shadows and reflections. Choose Full for ray-traced lighting on the circuit.",
            };
        }

        static string DlssDescription()
        {
            if (!GraphicsOptions.DlssSupported) return "DLSS requires a compatible NVIDIA RTX GPU and driver.";
            return GraphicsOptions.Dlss switch
            {
                GraphicsOptions.DlssMode.Off => "Uses the preset's render scale and anti-aliasing.",
                GraphicsOptions.DlssMode.Quality => "Upscales the picture while keeping fine detail sharp.",
                GraphicsOptions.DlssMode.Balanced => "Balances image detail and frame rate.",
                GraphicsOptions.DlssMode.Performance => "Renders fewer pixels for a higher frame rate.",
                GraphicsOptions.DlssMode.UltraPerformance => "Prioritizes speed at very high resolutions. Fine details may look softer.",
                _ => "Smooths edges at native resolution without upscaling.",
            };
        }

        /// <summary>
        /// The monitor's sizes, largest first (refresh rates folded together), plus the current size if it is not one of
        /// them (a resized window). Unity remembers the chosen size and fullscreen mode between launches itself.
        /// </summary>
        static DropdownField ResolutionDropdown()
        {
            var sizes = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var s = new Vector2Int(r.width, r.height);
                if (!sizes.Contains(s)) sizes.Add(s);
            }
            var current = new Vector2Int(Screen.width, Screen.height);
            if (!sizes.Contains(current)) sizes.Add(current);
            sizes.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));

            var labels = sizes.ConvertAll(s => $"{s.x} × {s.y}");
            var field = new DropdownField("Resolution", labels, sizes.IndexOf(current));
            field.RegisterValueChangedCallback(e =>
            {
                int i = labels.IndexOf(e.newValue);
                if (i >= 0) Screen.SetResolution(sizes[i].x, sizes[i].y, Screen.fullScreenMode);
            });
            return field;
        }

        static Label Note(string text)
        {
            var l = new Label(text);
            l.AddToClassList("graphics-note");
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
