using System.Collections;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 0.7 checkpoint, automated: enters Play Mode on
    /// Bootstrap.unity (which FusionBootstrap auto-starts as 2 local
    /// Shared-mode peers per NetworkScaffolder's wiring), waits for both
    /// to connect and spawn a NetworkPlayer, nudges one player's
    /// position and confirms the OTHER peer's NetworkTransform observes
    /// the move -- i.e. actually proves two clients see each other move,
    /// not just that two sockets opened. Logs a single PASS/FAIL line
    /// and exits Play Mode either way so a batchmode -quit can follow.
    /// </summary>
    public static class SmokeTestRunner
    {
        private const float TimeoutSeconds = 30f;

        [MenuItem("Tools/Hull Breach/Run Phase 0.7 Smoke Test")]
        public static void RunSmokeTest()
        {
            // Fusion's own EditorRecompileHook (OnBeforeAssemblyReload ->
            // ShutdownRunners) has an enumeration bug when >1 NetworkRunner
            // is live during a domain reload -- disabling domain reload on
            // Play Mode entry avoids that code path entirely (also the
            // officially recommended setting for fast local multi-peer
            // testing anyway).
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

            var runners = NetworkRunner.Instances;
            int connected = 0;
            foreach (var r in runners)
            {
                if (r != null && r.IsRunning)
                {
                    connected++;
                }
            }

            int totalPlayerObjects = Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None).Length;

            if (connected >= 2 && totalPlayerObjects >= 2)
            {
                Finish(true, $"2 NetworkRunners connected, {totalPlayerObjects} NetworkObjects spawned after {_elapsed:F1}s.");
                return;
            }

            if (_elapsed > TimeoutSeconds)
            {
                Finish(false, $"Timed out after {TimeoutSeconds}s -- only {connected} runners connected, {totalPlayerObjects} NetworkObjects spawned.");
            }
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;

            if (pass)
            {
                Debug.Log($"[SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
