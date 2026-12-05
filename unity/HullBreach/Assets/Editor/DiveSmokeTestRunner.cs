using Fusion;
using HullBreach.Gameplay;
using HullBreach.Networking;
using HullBreach.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Automated slice of the MVP_PLAN Phase 1.6 checkpoint covering the
    /// part LobbySmokeTestRunner's own doc comment explicitly calls out
    /// as NOT covered there: ready-up -> StartDive -> scene transition
    /// -> the Dive scene's networked content actually spawning.
    /// Deliberately single-peer (not the create/join-by-code pair) --
    /// multi-peer-in-one-process gives each local peer its own isolated
    /// scene sandbox, which would make "did the OTHER peer's view also
    /// load Dive and see the button" unreliable to assert here for
    /// harness reasons, not gameplay ones (see LobbySmokeTestRunner).
    /// A lone peer is sufficient to prove: a solo-ready lobby can start
    /// the dive, the scene transition actually lands in Dive, and
    /// DiveSceneBootstrap's scene-authority spawn of TestButtonProp
    /// works. Two humans doing the real multi-peer version is still
    /// what the manual playtest half of 1.6 is for.
    /// </summary>
    public static class DiveSmokeTestRunner
    {
        private const float TimeoutSeconds = 45f;

        [MenuItem("Tools/Hull Breach/Run Dive Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private static float _elapsed;
        private static bool _finished;
        private static LobbyConnector _connector;
        private static bool _createIssued;
        private static bool _readyIssued;
        private static bool _diveIssued;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _finished)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime;

            // Check completion FIRST, independent of everything below --
            // once the Dive scene has loaded, the Lobby scene (and the
            // LobbyConnector GameObject living in it) is gone, so
            // anything downstream that depends on re-finding _connector
            // must never gate this check or it will never be reached
            // again after the scene transition (this was a real bug
            // here: _connector goes Unity "fake-null" post-transition,
            // the stale connector-lookup block below early-returns every
            // single frame from then on, and the pass-check 2 lines
            // below it never runs again).
            if (_diveIssued)
            {
                int buttonCount = Object.FindObjectsByType<TestButtonProp>(FindObjectsSortMode.None).Length;
                int playerCount = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length;
                if (buttonCount >= 1 && playerCount >= 1)
                {
                    Finish(true, $"Dive triggered, {buttonCount} TestButtonProp(s) and {playerCount} " +
                        $"PlayerController avatar(s) spawned, after {_elapsed:F1}s.");
                    return;
                }

                CheckTimeout();
                return;
            }

            if (_connector == null)
            {
                _connector = Object.FindAnyObjectByType<LobbyConnector>();
                if (_connector == null)
                {
                    CheckTimeout();
                    return;
                }
            }

            if (!_createIssued)
            {
                _createIssued = true;
                ObserveFaults(_connector.CreateRoom(), "connector.CreateRoom");
            }

            LobbyManager lobby = LobbyManager.Instance;

            if (lobby != null && !_readyIssued)
            {
                _readyIssued = true;
                lobby.SetLocalReady(true);
            }

            if (lobby != null && _readyIssued && lobby.CanStartDive)
            {
                _diveIssued = true;
                lobby.StartDive();
            }

            CheckTimeout();
        }

        private static void CheckTimeout()
        {
            if (_elapsed > TimeoutSeconds)
            {
                LobbyManager lobby = LobbyManager.Instance;
                Finish(false, $"Timed out after {TimeoutSeconds}s. createIssued={_createIssued} " +
                    $"lobbyManagerFound={lobby != null} readyIssued={_readyIssued} " +
                    $"canStartDive={lobby?.CanStartDive} diveIssued={_diveIssued} " +
                    $"buttonCount={Object.FindObjectsByType<TestButtonProp>(FindObjectsSortMode.None).Length} " +
                    $"playerCount={Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length}");
            }
        }

        private static void ObserveFaults(System.Threading.Tasks.Task task, string label)
        {
            task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Debug.LogError($"DiveSmokeTestRunner DEBUG: {label} faulted: {t.Exception}");
                }
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;

            if (pass)
            {
                Debug.Log($"[DIVE SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[DIVE SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
