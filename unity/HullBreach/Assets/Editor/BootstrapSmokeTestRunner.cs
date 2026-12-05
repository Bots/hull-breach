using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.Editor
{
    /// <summary>
    /// Boots the REAL first scene a Player launches into (Bootstrap.unity,
    /// per Build Settings order) and asserts it actually leads somewhere
    /// -- i.e. the exact failure mode a built Player hit (auto-running
    /// Photon's leftover demo bootstrap, never loading Lobby/MainMenu,
    /// blank screen forever) cannot silently reappear unnoticed.
    /// </summary>
    public static class BootstrapSmokeTestRunner
    {
        private const float TimeoutSeconds = 15f;

        [MenuItem("Tools/Hull Breach/Run Bootstrap Smoke Test")]
        public static void RunSmokeTest()
        {
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            EditorSceneManager.OpenScene("Assets/Scenes/Bootstrap.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private static float _elapsed;
        private static bool _finished;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _finished)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime;

            string active = SceneManager.GetActiveScene().name;
            if (active == "Lobby")
            {
                Finish(true, $"Bootstrap loaded Lobby after {_elapsed:F1}s.");
                return;
            }

            if (_elapsed > TimeoutSeconds)
            {
                Finish(false, $"Timed out after {TimeoutSeconds}s still on scene '{active}' " +
                    "(expected 'Lobby'). Bootstrap is not leading anywhere -- this is the exact " +
                    "blank-screen failure mode.");
            }
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;

            if (pass)
            {
                Debug.Log($"[BOOTSTRAP SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[BOOTSTRAP SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
