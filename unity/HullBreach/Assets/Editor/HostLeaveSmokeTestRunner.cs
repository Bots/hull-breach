using System.Linq;
using Fusion;
using HullBreach.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// The host quits and the crew carries on. Two peers in one Editor process (same setup as the
    /// lobby smoke test): A creates a crew, B joins with the code and readies up, then A shuts its
    /// runner down. B should end up master client and scene authority, still holding the room's
    /// LobbyManager (handed over, not despawned) with its ready light intact and A's slot gone.
    /// Then B stands down and readies again, to prove the ready RPCs reach the new authority, and
    /// starts a dive on its own.
    ///
    /// Batch: -executeMethod HullBreach.Editor.HostLeaveSmokeTestRunner.RunSmokeTest
    /// </summary>
    public static class HostLeaveSmokeTestRunner
    {
        private const float TimeoutSeconds = 90f;

        private enum Step { WaitForConnector, WaitForRoom, WaitForJoin, WaitForReady, WaitForTakeover, WaitForStandDown, WaitForReadyAgain, WaitForDive }

        private static Step _step;
        private static float _elapsed, _stepStarted;
        private static bool _finished, _hostReadyIssued;
        private static LobbyConnector _a, _b;
        private static string _code;
        private static int _lobbyId = -1;
        private static PlayerRef _hostPlayer;

        [MenuItem("Tools/Hull Breach/Run Host Leave Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            _step = Step.WaitForConnector;
            _elapsed = 0f;
            _finished = false;
            _a = _b = null;
            _code = null;
            _hostReadyIssued = false;
            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private static void Go(Step s)
        {
            _step = s;
            _stepStarted = _elapsed;
            Debug.Log($"[HOST LEAVE SMOKE TEST] {s} at {_elapsed:F1}s");
        }

        private static float InStep => _elapsed - _stepStarted;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _finished)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed > TimeoutSeconds)
            {
                Finish(false, $"Timed out after {TimeoutSeconds}s at {_step} ({Describe()}).");
                return;
            }

            NetworkRunner rb = _b != null ? _b.Runner : null;
            LobbyManager lobbyB = rb != null ? LobbyManager.For(rb) : null;

            switch (_step)
            {
                case Step.WaitForConnector:
                    _a = Object.FindAnyObjectByType<LobbyConnector>();
                    if (_a != null)
                    {
                        var goB = new GameObject("LobbyConnector_PeerB");
                        Object.DontDestroyOnLoad(goB); // the editor's open Lobby scene is the host's, and goes when it shuts down
                        _b = goB.AddComponent<LobbyConnector>();
                        var from = new SerializedObject(_a);
                        var to = new SerializedObject(_b);
                        to.FindProperty("_runnerPrefab").objectReferenceValue = from.FindProperty("_runnerPrefab").objectReferenceValue;
                        to.FindProperty("_lobbyManagerPrefab").objectReferenceValue = from.FindProperty("_lobbyManagerPrefab").objectReferenceValue;
                        to.ApplyModifiedPropertiesWithoutUndo();
                        _a.RoomJoined += code => _code = code;
                        _a.CreateRoom();
                        Go(Step.WaitForRoom);
                    }
                    break;

                case Step.WaitForRoom:
                    if (_code != null && _a.Runner != null && LobbyManager.For(_a.Runner) != null)
                    {
                        _hostPlayer = _a.Runner.LocalPlayer;
                        if (!_a.Runner.IsSceneAuthority)
                        {
                            Finish(false, "The peer that created the crew isn't scene authority.");
                            return;
                        }

                        _b.JoinRoom(_code);
                        Go(Step.WaitForJoin);
                    }
                    break;

                case Step.WaitForJoin:
                    if (lobbyB != null && rb.ActivePlayers.Count() == 2 && InStep > 1f)
                    {
                        if (rb.IsSceneAuthority || lobbyB.HasStateAuthority)
                        {
                            Finish(false, "The joiner already has the room before the host left.");
                            return;
                        }

                        _lobbyId = (int)lobbyB.Object.Id.Raw;
                        lobbyB.SetLocalReady(true);
                        Go(Step.WaitForReady);
                    }
                    break;

                case Step.WaitForReady:
                    {
                        LobbyManager lobbyA = LobbyManager.For(_a.Runner);
                        if (lobbyB.IsReady(rb.LocalPlayer) && lobbyA != null && lobbyA.IsReady(rb.LocalPlayer))
                        {
                            // the host readies too, so there's a stale light to clear once it's gone
                            if (!lobbyA.IsReady(_hostPlayer))
                            {
                                if (!_hostReadyIssued)
                                {
                                    _hostReadyIssued = true;
                                    lobbyA.SetLocalReady(true);
                                }

                                break;
                            }

                            if (!lobbyB.IsReady(_hostPlayer))
                            {
                                break;
                            }

                            Debug.Log($"[HOST LEAVE SMOKE TEST] host {_hostPlayer} quitting, joiner {rb.LocalPlayer} ready.");
                            _a.Runner.Shutdown();
                            Go(Step.WaitForTakeover);
                        }
                    }
                    break;

                case Step.WaitForTakeover:
                    if (rb.ActivePlayers.Count() != 1 || !rb.IsSharedModeMasterClient || lobbyB == null || !lobbyB.HasStateAuthority || InStep < 1f)
                    {
                        break;
                    }

                    if (!rb.IsSceneAuthority)
                    {
                        Finish(false, "The joiner is master client now but not scene authority.");
                        return;
                    }

                    if ((int)lobbyB.Object.Id.Raw != _lobbyId)
                    {
                        Debug.Log($"[HOST LEAVE SMOKE TEST] note: LobbyManager was respawned ({_lobbyId} -> {lobbyB.Object.Id.Raw}), not handed over.");
                    }

                    if (!lobbyB.IsReady(rb.LocalPlayer))
                    {
                        Finish(false, "The joiner's ready light got lost in the handover.");
                        return;
                    }

                    if (lobbyB.IsReady(_hostPlayer))
                    {
                        Finish(false, "The old host's ready light is still on after it left.");
                        return;
                    }

                    if (!LobbyManager.CanReturnCrew(rb))
                    {
                        Finish(false, "The new host can't call the crew back.");
                        return;
                    }

                    lobbyB.SetLocalReady(false);
                    Go(Step.WaitForStandDown);
                    break;

                case Step.WaitForStandDown:
                    if (lobbyB != null && !lobbyB.IsReady(rb.LocalPlayer))
                    {
                        if (lobbyB.CanStartDive)
                        {
                            Finish(false, "Nobody's ready but the new host can start the dive.");
                            return;
                        }

                        lobbyB.SetLocalReady(true);
                        Go(Step.WaitForReadyAgain);
                    }
                    break;

                case Step.WaitForReadyAgain:
                    if (lobbyB != null && lobbyB.CanStartDive)
                    {
                        lobbyB.StartDive();
                        Go(Step.WaitForDive);
                    }
                    break;

                case Step.WaitForDive:
                    {
                        bool dive = Object.FindObjectsByType<HullBreach.Gameplay.DiveSceneBootstrap>(FindObjectsSortMode.None)
                            .Any(d => NetworkRunner.GetRunnerForGameObject(d.gameObject) == rb || d.gameObject.scene.name == "Dive");
                        if (dive)
                        {
                            Finish(true, $"Host {_hostPlayer} quit; joiner {rb.LocalPlayer} took the room over " +
                                $"(lobby object {(lobbyB != null ? lobbyB.Object.Id.Raw.ToString() : "gone")}, was {_lobbyId}), kept its ready light, " +
                                $"dropped the host's, readied again and started a dive, after {_elapsed:F1}s.");
                            return;
                        }
                    }
                    break;
            }
        }

        private static string Describe()
        {
            NetworkRunner rb = _b != null ? _b.Runner : null;
            LobbyManager lobbyB = rb != null ? LobbyManager.For(rb) : null;
            return $"code {_code ?? "none"}, joiner runner {(rb != null && rb.IsRunning)}, players {(rb != null && rb.IsRunning ? rb.ActivePlayers.Count() : 0)}, " +
                $"master {(rb != null && rb.IsRunning && rb.IsSharedModeMasterClient)}, scene authority {(rb != null && rb.IsRunning && rb.IsSceneAuthority)}, " +
                $"lobby {(lobbyB != null)}, lobby authority {(lobbyB != null && lobbyB.HasStateAuthority)}";
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;
            if (pass)
            {
                Debug.Log($"[HOST LEAVE SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[HOST LEAVE SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
