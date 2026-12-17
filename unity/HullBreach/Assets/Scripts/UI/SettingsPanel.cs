using System;
using HullBreach.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// The options screen: Controls, Video, Audio and Gameplay tabs of sliders and left/right
    /// pickers. Used by the pause menu in a dive and by SETTINGS on the main menu. Every change
    /// saves and applies at once; there is no apply button.
    /// </summary>
    public class SettingsPanel
    {
        private static readonly string[] Tabs = { "CONTROLS", "VIDEO", "AUDIO", "GAMEPLAY" };

        public VisualElement Root { get; }

        private readonly VisualElement _body;
        private readonly Button[] _tabButtons = new Button[Tabs.Length];
        private int _tab;

        public SettingsPanel(Action onBack)
        {
            Root = UiAssets.Box("settings");
            Root.Add(UiAssets.Text("OPTIONS", "kicker"));
            Root.Add(UiAssets.Text("SETTINGS", "settings-title", "display"));

            var tabs = UiAssets.Box("settings-tabs");
            for (int i = 0; i < Tabs.Length; i++)
            {
                int t = i;
                var b = new Button(() => ShowTab(t)) { text = Tabs[i] };
                b.RemoveFromClassList(Button.ussClassName);
                b.AddToClassList("settings-tab");
                tabs.Add(b);
                _tabButtons[i] = b;
            }

            Root.Add(tabs);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("settings-scroll");
            _body = scroll.contentContainer;
            Root.Add(scroll);

            var footer = UiAssets.Box("settings-footer");
            var back = new Button(onBack) { text = "BACK" };
            back.RemoveFromClassList(Button.ussClassName);
            back.AddToClassList("btn");
            footer.Add(back);
            footer.Add(UiAssets.Text("CHANGES SAVE AS YOU MAKE THEM", "caption"));
            Root.Add(footer);

            ShowTab(0);
        }

        public void ShowTab(int t)
        {
            _tab = t;
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                _tabButtons[i].EnableInClassList("on", i == t);
            }

            _body.Clear();
            switch (t)
            {
                case 0:
                    Slider("MOUSE SENSITIVITY", 0.1f, 4f, () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v, v => v.ToString("0.00") + "x");
                    Toggle("INVERT MOUSE Y", () => GameSettings.InvertY, v => GameSettings.InvertY = v);
                    Slider("FIELD OF VIEW", 70f, 115f, () => GameSettings.HorizontalFov, v => GameSettings.HorizontalFov = v, v => Mathf.Round(v) + "°");
                    Header("KEYS");
                    Keys("MOVE", "W A S D");
                    Keys("SPRINT / CROUCH / JUMP", "SHIFT / CTRL / SPACE");
                    Keys("USE ITEM / AIM", "LEFT MOUSE / RIGHT MOUSE");
                    Keys("RELOAD / INTERACT", "R / E");
                    Keys("SWITCH ITEM", "1 - 6 / MOUSE WHEEL");
                    Keys("DROP RELAY BEACON", "Q");
                    Keys("PAUSE", "ESC");
                    break;
                case 1:
                    string[] res = Array.ConvertAll(GameSettings.Resolutions(), r => $"{r.width} x {r.height}");
                    Choice("WINDOW MODE", GameSettings.WindowModeNames, () => GameSettings.WindowMode, v => GameSettings.WindowMode = v);
                    Choice("RESOLUTION", res, () => GameSettings.ResolutionIndex, v => GameSettings.ResolutionIndex = v);
                    Choice("QUALITY", Array.ConvertAll(QualitySettings.names, n => n.ToUpperInvariant()), () => GameSettings.Quality, v => GameSettings.Quality = v);
                    Toggle("VSYNC", () => GameSettings.VSync, v => GameSettings.VSync = v);
                    int[] caps = GameSettings.FrameCaps;
                    Choice("FRAME LIMIT", Array.ConvertAll(caps, c => c == 0 ? "UNLIMITED" : c + " FPS"),
                        () => Mathf.Max(0, Array.IndexOf(caps, GameSettings.FrameCap)), v => GameSettings.FrameCap = caps[v]);
                    Slider("BRIGHTNESS", -1f, 1f, () => GameSettings.Brightness, v => GameSettings.Brightness = v, v => (v >= 0 ? "+" : "") + v.ToString("0.0"));
                    Toggle("MOTION BLUR", () => GameSettings.MotionBlur, v => GameSettings.MotionBlur = v);
                    break;
                case 2:
                    Slider("MASTER", 0f, 1f, () => AudioVolumes.Master, v => AudioVolumes.Master = v, Pct);
                    Slider("EFFECTS AND WEAPONS", 0f, 1f, () => AudioVolumes.GetGroup(AudioCategory.Sfx), v => AudioVolumes.Set(AudioCategory.Sfx, v), Pct);
                    Slider("SHIP AMBIENCE", 0f, 1f, () => AudioVolumes.GetGroup(AudioCategory.Ambience), v => AudioVolumes.Set(AudioCategory.Ambience, v), Pct);
                    Slider("FOOTSTEPS", 0f, 1f, () => AudioVolumes.GetGroup(AudioCategory.Footsteps), v => AudioVolumes.Set(AudioCategory.Footsteps, v), Pct);
                    break;
                default:
                    Toggle("HEAD BOB", () => GameSettings.HeadBob, v => GameSettings.HeadBob = v);
                    Toggle("CROSSHAIR", () => GameSettings.Crosshair, v => GameSettings.Crosshair = v);
                    Toggle("FPS COUNTER", () => GameSettings.ShowFps, v => GameSettings.ShowFps = v);
                    break;
            }
        }

        private static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";

        private VisualElement Row(string name)
        {
            var row = UiAssets.Box("set-row");
            row.Add(UiAssets.Text(name, "set-name"));
            _body.Add(row);
            return row;
        }

        private void Header(string text) => _body.Add(UiAssets.Text(text, "kicker", "set-header"));

        private void Keys(string name, string keys) => Row(name).Add(UiAssets.Text(keys, "set-keys"));

        private void Slider(string name, float min, float max, Func<float> get, Action<float> set, Func<float, string> fmt)
        {
            VisualElement row = Row(name);
            var value = UiAssets.Text(fmt(get()), "set-value");
            var s = new Slider(min, max) { value = get() };
            s.AddToClassList("set-slider");
            s.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                value.text = fmt(get());
            });
            row.Add(s);
            row.Add(value);
        }

        private void Toggle(string name, Func<bool> get, Action<bool> set) =>
            Choice(name, new[] { "OFF", "ON" }, () => get() ? 1 : 0, v => set(v == 1));

        private void Choice(string name, string[] options, Func<int> get, Action<int> set)
        {
            VisualElement row = Row(name);
            var picker = UiAssets.Box("set-picker");
            var value = UiAssets.Text(options.Length > 0 ? options[Mathf.Clamp(get(), 0, options.Length - 1)] : "-", "set-choice");

            void Step(int d)
            {
                if (options.Length == 0) return;
                int i = ((get() + d) % options.Length + options.Length) % options.Length;
                set(i);
                value.text = options[Mathf.Clamp(get(), 0, options.Length - 1)];
                value.EnableInClassList("off", value.text == "OFF");
            }

            picker.Add(Arrow("<", () => Step(-1)));
            picker.Add(value);
            picker.Add(Arrow(">", () => Step(1)));
            value.EnableInClassList("off", value.text == "OFF");
            row.Add(picker);
        }

        private static Button Arrow(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.RemoveFromClassList(Button.ussClassName);
            b.AddToClassList("set-arrow");
            return b;
        }
    }
}
