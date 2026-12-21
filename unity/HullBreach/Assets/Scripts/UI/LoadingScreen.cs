using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// Full-screen loading overlay that survives scene loads. Two looks:
    ///   Boot: the logo on black while Bootstrap loads the menu.
    ///   Dive: the descent briefing while Fusion loads the ship. Big title, contract line, a
    ///   progress bar, a boarding log that ticks through, and rotating field notes.
    /// Shown by GameBootstrap and LobbyConnector.OnSceneLoadStart (so every peer gets it, not
    /// just the host), hidden when the target scene has loaded and a minimum time has passed.
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        private static LoadingScreen _instance;

        public static bool Visible => _instance != null && _instance._showing;

        private static readonly string[] Tips =
        {
            "Comms get crunchy with distance and interference. Drop a relay and that bit of ship goes quiet and clear.",
            "Conflux Vents: only one of you can see the order. Everyone else just has to trust them. Good luck with that.",
            "Cipher Lock glyphs only show when comms are quiet. Somebody has to stand still and talk. Not you, you're loud.",
            "Dead Man's Switch: let go together on the count. Early or late sets off the alarm and everyone blames you.",
            "Something on this ship listens. Alarms and wrong answers bring it over. It's a repo drone. You owe it money.",
            "Four airlocks between you and extraction. None of them open for one person. Make friends.",
            "Relays are one use. Spend them where the signal's dead, not where it's just annoying.",
            "Botsone Industries reminds all contractors that the hull was built to hold. Legal has asked us to stop saying that.",
            "The crew wear hard hats in space. Nobody at Botsone can tell you why.",
            "If a crewmate's arm goes through a wall, no it didn't.",
            "Lasers don't reload, they recharge. Same button, fancier word.",
            "Getting downed isn't the end. Lying there while your friends argue about who revives you is.",
            "Shooting a downed crewmate does no damage. It does make them flop. We checked.",
            "Your suit is rated to 1.4 atmospheres and roughly zero sarcasm.",
        };

        private static readonly (string text, string result, string cls)[] DiveLog =
        {
            ("DOCKING CLAMPS", "ENGAGED", "ok"),
            ("CABIN PRESSURE, SECTION A", "HOLDING", "ok"),
            ("AIRLOCK SEALS A-B THROUGH D-E", "PROBABLY FINE", "warn"),
            ("MAIN POWER", "5% AND FALLING", "warn"),
            ("CREW HANDS", "ATTACHED", "ok"),
            ("SAFETY INSPECTION", "SKIPPED", "bad"),
            ("BIOLOGICAL SCAN", "INCONCLUSIVE", "bad"),
        };

        private UIDocument _doc;
        private VisualElement _root, _boot, _dive, _progressFill, _log;
        private Label _percent, _tip, _phase, _bootCaption;
        private UiBackdrop _backdrop;
        private bool _showing;
        private string _waitScene;
        private float _shownAt, _progress, _fade;
        private int _logShown, _tipIndex;
        private float _nextTip;
        private readonly List<VisualElement> _logLines = new();

        /// <summary>Logo on black while the first scene loads.</summary>
        public static void ShowBoot(string waitForScene) => Get()?.Open(false, waitForScene, "POWERING DECK TERMINAL");

        /// <summary>The crew heading back to the room after a dive (the boot look, its own caption).</summary>
        public static void ShowReturn() => Get()?.Open(false, "Lobby", "CREW RECOVERED   //   MOSTLY");

        /// <summary>The dive briefing, until the Dive scene is in.</summary>
        public static void ShowDive(string waitForScene = "Dive") => Get()?.Open(true, waitForScene, null);

        /// <summary>Fade out now (still respecting the minimum display time).</summary>
        public static void Done()
        {
            if (_instance != null)
            {
                _instance._waitScene = null;
            }
        }

        private static LoadingScreen Get()
        {
            if (_instance != null)
            {
                return _instance;
            }

            if (UiAssets.Load() == null)
            {
                Debug.LogWarning("LoadingScreen: Resources/HullBreachUi is missing, run Tools/Hull Breach/Build Front End.");
                return null;
            }

            var go = new GameObject("LoadingScreen");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LoadingScreen>();
            _instance.Build();
            return _instance;
        }

        private void Build()
        {
            _doc = UiAssets.Document("LoadingScreenPanel", 1000, out _root, transform);
            _root.pickingMode = PickingMode.Position; // swallow clicks while up

            // boot: logo alone on black
            _boot = UiAssets.Box("boot-block");
            var logo = new Image { image = UiAssets.Load().Logo, uv = UiAssets.LogoUv, scaleMode = ScaleMode.ScaleToFit };
            logo.AddToClassList("boot-logo");
            _boot.Add(logo);
            _bootCaption = UiAssets.Text("POWERING DECK TERMINAL", "caption");
            _bootCaption.style.marginTop = 30;
            _boot.Add(_bootCaption);
            _root.Add(_boot);

            // dive briefing
            _dive = UiAssets.Box("hb-fill");
            _root.Add(_dive);
            _backdrop = new UiBackdrop(_dive, UiAssets.Load().Background, 0.55f, true, 40);

            var block = UiAssets.Box("load-block");
            _dive.Add(block);
            block.Add(UiAssets.Text("NOW BOARDING   //   CONTRACT BN-0471", "kicker"));
            block.Add(UiAssets.Text("DESCENDING INTO THE HULL", "load-title"));
            var progress = UiAssets.Box("progress");
            _progressFill = UiAssets.Box("progress-fill");
            progress.Add(_progressFill);
            block.Add(progress);
            var row = UiAssets.Box("progress-row");
            _phase = UiAssets.Text("MATCHING DRIFT", "caption");
            _percent = UiAssets.Text("0%", "caption");
            _percent.style.color = new Color(1f, 0.54f, 0.16f);
            row.Add(_phase);
            row.Add(_percent);
            block.Add(row);

            _log = UiAssets.Box("log");
            block.Add(_log);
            foreach ((string text, string result, string cls) in DiveLog)
            {
                var line = UiAssets.Box("log-line");
                line.Add(UiAssets.Text($"> {text}"));
                line.Add(UiAssets.Text(result, cls));
                line.style.opacity = 0;
                _log.Add(line);
                _logLines.Add(line);
            }

            var tip = UiAssets.Box("tip");
            tip.Add(UiAssets.Text("FIELD NOTE", "kicker", "tip-label"));
            _tip = UiAssets.Text("", "tip-text");
            tip.Add(_tip);
            _dive.Add(tip);

            _root.style.display = DisplayStyle.None;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void Open(bool dive, string waitForScene, string caption)
        {
            if (caption != null)
            {
                _bootCaption.text = caption;
            }

            if (_showing && _boot.style.display == (dive ? DisplayStyle.None : DisplayStyle.Flex))
            {
                _waitScene = waitForScene; // already up in this look
                return;
            }

            _showing = true;
            _waitScene = waitForScene;
            _shownAt = Time.unscaledTime;
            _progress = 0f;
            _fade = 0f;
            _logShown = 0;
            _tipIndex = Random.Range(0, Tips.Length);
            _nextTip = 0f;
            _root.style.display = DisplayStyle.Flex;
            _root.style.opacity = 1f;
            _boot.style.display = dive ? DisplayStyle.None : DisplayStyle.Flex;
            _dive.style.display = dive ? DisplayStyle.Flex : DisplayStyle.None;
            _root.style.backgroundColor = Color.black;
            foreach (VisualElement l in _logLines)
            {
                l.style.opacity = 0;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_waitScene != null && scene.name == _waitScene)
            {
                _waitScene = null;
            }
        }

        private void Update()
        {
            if (!_showing)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            float age = Time.unscaledTime - _shownAt;
            bool dive = _dive.style.display == DisplayStyle.Flex;
            bool loaded = _waitScene == null || age > 90f; // never strand anyone behind it
            float minTime = dive ? 3.2f : 0.9f;

            if (dive)
            {
                _backdrop.Tick(dt);

                // creep toward 90% while waiting, then run home once the scene is in
                // (and never faster than a steady fill, so a quick load still reads as a load)
                float cap = Mathf.Clamp01(age / 2.6f);
                float target = loaded ? 1f : 0.9f;
                _progress = Mathf.MoveTowards(_progress, Mathf.Min(target, cap), dt * Mathf.Max(0.05f, 0.6f * (target - _progress) + (loaded ? 0.35f : 0f)));

                _progressFill.style.width = Length.Percent(_progress * 100f);
                _percent.text = $"{Mathf.FloorToInt(_progress * 100f)}%";
                _phase.text = _progress < 0.25f ? "MATCHING DRIFT" : _progress < 0.5f ? "EXTENDING BOARDING TUBE" : _progress < 0.7f ? "FINDING EVERYONE'S HARD HATS"
                    : _progress < 0.95f ? "EQUALISING PRESSURE" : "HATCH OPEN";

                int want = Mathf.Min(_logLines.Count, Mathf.FloorToInt(age / 0.38f));
                for (; _logShown < want; _logShown++)
                {
                    _logLines[_logShown].style.opacity = 1;
                }

                if (Time.unscaledTime >= _nextTip)
                {
                    _tip.text = Tips[_tipIndex++ % Tips.Length];
                    _nextTip = Time.unscaledTime + 6f;
                }
            }

            if (loaded && age >= minTime && (!dive || _progress >= 0.999f))
            {
                _fade += dt / 0.6f;
                _root.style.opacity = 1f - Mathf.SmoothStep(0f, 1f, _fade);
                _root.pickingMode = PickingMode.Ignore;
                if (_fade >= 1f)
                {
                    _showing = false;
                    _root.style.display = DisplayStyle.None;
                    _root.pickingMode = PickingMode.Position;
                }
            }
        }
    }
}
