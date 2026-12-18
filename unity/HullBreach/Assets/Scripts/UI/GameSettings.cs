using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.UI
{
    /// <summary>
    /// Player options, saved in PlayerPrefs. Audio lives in HullBreach.Audio.AudioVolumes; this is
    /// everything else. Display options (window mode, resolution, vsync, frame cap, quality) are
    /// only pushed to the engine once the player has changed them, so a fresh install keeps the
    /// project's own defaults.
    /// </summary>
    public static class GameSettings
    {
        public static event System.Action Changed;

        public static readonly int[] FrameCaps = { 0, 30, 60, 90, 120, 144, 165, 240 };
        public static readonly FullScreenMode[] WindowModes = { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed, FullScreenMode.ExclusiveFullScreen };
        public static readonly string[] WindowModeNames = { "BORDERLESS", "WINDOWED", "FULLSCREEN" };

        private static Volume _volume;
        private static ColorAdjustments _grade;
        private static MotionBlur _blur;

        // ------------------------------------------------------------ controls

        /// <summary>Multiplier on mouse look. 1 is the old fixed speed.</summary>
        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat("hb.sens", 1f);
            set => SetF("hb.sens", Mathf.Clamp(value, 0.1f, 4f));
        }

        public static bool InvertY
        {
            get => PlayerPrefs.GetInt("hb.invertY", 0) == 1;
            set => SetI("hb.invertY", value ? 1 : 0);
        }

        /// <summary>Horizontal field of view in degrees, as players think of it.</summary>
        public static float HorizontalFov
        {
            get => PlayerPrefs.GetFloat("hb.fov", 90f);
            set => SetF("hb.fov", Mathf.Clamp(Mathf.Round(value), 70f, 115f));
        }

        /// <summary>The vertical angle Camera.fieldOfView wants, for the current window shape.</summary>
        public static float FieldOfView
        {
            get
            {
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
                return 2f * Mathf.Atan(Mathf.Tan(HorizontalFov * 0.5f * Mathf.Deg2Rad) / aspect) * Mathf.Rad2Deg;
            }
        }

        // ------------------------------------------------------------ gameplay

        public static bool HeadBob
        {
            get => PlayerPrefs.GetInt("hb.bob", 1) == 1;
            set => SetI("hb.bob", value ? 1 : 0);
        }

        public static bool Crosshair
        {
            get => PlayerPrefs.GetInt("hb.crosshair", 1) == 1;
            set => SetI("hb.crosshair", value ? 1 : 0);
        }

        public static bool ShowFps
        {
            get => PlayerPrefs.GetInt("hb.fps", 0) == 1;
            set => SetI("hb.fps", value ? 1 : 0);
        }

        // ------------------------------------------------------------ video

        /// <summary>Post exposure in EV, -1 to +1.</summary>
        public static float Brightness
        {
            get => PlayerPrefs.GetFloat("hb.bright", 0f);
            set
            {
                SetF("hb.bright", Mathf.Clamp(value, -1f, 1f));
                ApplyPost();
            }
        }

        public static bool MotionBlur
        {
            get => PlayerPrefs.GetInt("hb.blur", 1) == 1;
            set
            {
                SetI("hb.blur", value ? 1 : 0);
                ApplyPost();
            }
        }

        public static int Quality
        {
            get => PlayerPrefs.GetInt("hb.quality", QualitySettings.GetQualityLevel());
            set
            {
                SetI("hb.quality", Mathf.Clamp(value, 0, QualitySettings.names.Length - 1));
                QualitySettings.SetQualityLevel(Quality, true);
            }
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt("hb.vsync", QualitySettings.vSyncCount > 0 ? 1 : 0) == 1;
            set
            {
                SetI("hb.vsync", value ? 1 : 0);
                QualitySettings.vSyncCount = value ? 1 : 0;
            }
        }

        /// <summary>0 = unlimited.</summary>
        public static int FrameCap
        {
            get => PlayerPrefs.GetInt("hb.cap", 0);
            set
            {
                SetI("hb.cap", value);
                Application.targetFrameRate = value > 0 ? value : -1;
            }
        }

        public static int WindowMode
        {
            get => PlayerPrefs.GetInt("hb.window", System.Array.IndexOf(WindowModes, Screen.fullScreenMode) is int i and >= 0 ? i : 0);
            set
            {
                SetI("hb.window", Mathf.Clamp(value, 0, WindowModes.Length - 1));
                ApplyDisplay();
            }
        }

        /// <summary>Index into <see cref="Resolutions"/>.</summary>
        public static int ResolutionIndex
        {
            get
            {
                Resolution[] all = Resolutions();
                int w = PlayerPrefs.GetInt("hb.resW", Screen.width), h = PlayerPrefs.GetInt("hb.resH", Screen.height);
                int best = all.Length - 1;
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].width == w && all[i].height == h) best = i;
                }

                return Mathf.Max(0, best);
            }
            set
            {
                Resolution[] all = Resolutions();
                if (all.Length == 0) return;
                Resolution r = all[Mathf.Clamp(value, 0, all.Length - 1)];
                PlayerPrefs.SetInt("hb.resW", r.width);
                SetI("hb.resH", r.height);
                ApplyDisplay();
            }
        }

        /// <summary>The screen's modes, one per size (refresh rates folded together), smallest first.</summary>
        public static Resolution[] Resolutions()
        {
            var list = new System.Collections.Generic.List<Resolution>();
            foreach (Resolution r in Screen.resolutions)
            {
                if (r.width < 1024) continue;
                if (list.Count > 0 && list[^1].width == r.width && list[^1].height == r.height) continue;
                list.Add(r);
            }

            if (list.Count == 0)
            {
                list.Add(new Resolution { width = Screen.width, height = Screen.height });
            }

            return list.ToArray();
        }

        // ------------------------------------------------------------ apply

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplySaved()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            if (PlayerPrefs.HasKey("hb.quality")) QualitySettings.SetQualityLevel(Quality, true);
            if (PlayerPrefs.HasKey("hb.vsync")) QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (PlayerPrefs.HasKey("hb.cap")) Application.targetFrameRate = FrameCap > 0 ? FrameCap : -1;
            if (PlayerPrefs.HasKey("hb.window") || PlayerPrefs.HasKey("hb.resW")) ApplyDisplay();
            ApplyPost();
        }

        private static void ApplyDisplay()
        {
            FullScreenMode mode = WindowModes[Mathf.Clamp(PlayerPrefs.GetInt("hb.window", 0), 0, WindowModes.Length - 1)];
            int w = PlayerPrefs.GetInt("hb.resW", Screen.currentResolution.width);
            int h = PlayerPrefs.GetInt("hb.resH", Screen.currentResolution.height);
            Screen.SetResolution(w, h, mode);
        }

        /// <summary>A global volume on top of every scene's, carrying only the player's own overrides.</summary>
        private static void ApplyPost()
        {
            if (_volume == null)
            {
                var go = new GameObject("PlayerSettingsVolume");
                Object.DontDestroyOnLoad(go);
                _volume = go.AddComponent<Volume>();
                _volume.isGlobal = true;
                _volume.priority = 1000f;
                VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _grade = profile.Add<ColorAdjustments>();
                _blur = profile.Add<MotionBlur>();
                _volume.sharedProfile = profile;
            }

            float b = Brightness;
            // post exposure rather than the exposure override: it works whatever exposure mode the scene uses
            _grade.postExposure.overrideState = Mathf.Abs(b) > 0.001f;
            _grade.postExposure.value = b;
            _blur.intensity.overrideState = !MotionBlur;
            _blur.intensity.value = 0f;
        }

        private static void SetF(string key, float v)
        {
            PlayerPrefs.SetFloat(key, v);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private static void SetI(string key, int v)
        {
            PlayerPrefs.SetInt(key, v);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
