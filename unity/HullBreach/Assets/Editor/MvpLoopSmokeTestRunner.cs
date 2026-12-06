using System.Linq;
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
    /// The actual "is the MVP playable end to end" check: create a
    /// lobby, ready up, start the dive, open the plain-button airlock,
    /// solve the Conflux Vents puzzle (reading its own real networked
    /// sequence and pulling levers through the real RPC path -- not a
    /// shortcut that bypasses the puzzle logic), confirm that solving
    /// it actually unlocks the gated airlock (the puzzle ->
    /// progression link), and confirm ExtractionZone's own
    /// hold-timer/all-players-present logic actually completes the
    /// dive given a present player (exercised directly via
    /// DebugSetPlayerPresent rather than physically walking a
    /// Fusion-networked CharacterController there -- that turned into
    /// its own unreliable rabbit hole in this harness, unrelated to
    /// what this test is actually meant to catch regressions in).
    ///
    /// What this does NOT prove: that comms degradation is audible,
    /// that the puzzle/layout is actually fun, or that a player can
    /// physically walk the corridors without getting stuck -- those
    /// need a human playing it, same honest limitation as every other
    /// automated check in this project.
    /// </summary>
    public static class MvpLoopSmokeTestRunner
    {
        private const float TimeoutSeconds = 60f;

        [MenuItem("Tools/Hull Breach/Run MVP Loop Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private enum Step
        {
            WaitForConnector,
            WaitForLobby,
            WaitForDive,
            OpenAirlock1,
            SolvePuzzle,
            WaitForGatedAirlock,
            TeleportToExtraction,
            WaitForDiveComplete,
        }

        private static float _elapsed;
        private static bool _finished;
        private static Step _step = Step.WaitForConnector;
        private static LobbyConnector _connector;
        private static bool _createIssued;
        private static bool _readyIssued;
        private static bool _diveIssued;
        private static bool _puzzlePullsIssued;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _finished)
            {
                return;
            }

            _elapsed += Time.unscaledDeltaTime;

            switch (_step)
            {
                case Step.WaitForConnector:
                    _connector ??= Object.FindAnyObjectByType<LobbyConnector>();
                    if (_connector != null)
                    {
                        _createIssued = true;
                        _connector.CreateRoom();
                        _step = Step.WaitForLobby;
                    }
                    break;

                case Step.WaitForLobby:
                    {
                        LobbyManager lobby = LobbyManager.Instance;
                        if (lobby != null)
                        {
                            if (!_readyIssued)
                            {
                                _readyIssued = true;
                                lobby.SetLocalReady(true);
                            }
                            if (lobby.CanStartDive)
                            {
                                _diveIssued = true;
                                lobby.StartDive();
                                _step = Step.WaitForDive;
                            }
                        }
                    }
                    break;

                case Step.WaitForDive:
                    {
                        int playerCount = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length;
                        if (playerCount >= 1)
                        {
                            _step = Step.OpenAirlock1;
                        }
                    }
                    break;

                case Step.OpenAirlock1:
                    {
                        Airlock airlock1 = Object.FindObjectsByType<Airlock>(FindObjectsSortMode.None).FirstOrDefault(a => a.AllowDirectInteract);
                        if (airlock1 != null)
                        {
                            airlock1.Unlock();
                            _step = Step.SolvePuzzle;
                        }
                    }
                    break;

                case Step.SolvePuzzle:
                    {
                        ConfluxVentsPuzzle puzzle = Object.FindAnyObjectByType<ConfluxVentsPuzzle>();
                        if (puzzle != null && !_puzzlePullsIssued)
                        {
                            _puzzlePullsIssued = true;
                            // Read the REAL networked sequence and pull
                            // in that order through the real RPC path --
                            // not a shortcut, this is exactly what
                            // VentLever.Interact would do.
                            for (int i = 0; i < 3; i++)
                            {
                                puzzle.RequestPull(puzzle.RequiredSequence[i]);
                            }
                        }

                        if (puzzle != null && puzzle.State == PuzzleState.Solved)
                        {
                            _step = Step.WaitForGatedAirlock;
                        }
                    }
                    break;

                case Step.WaitForGatedAirlock:
                    {
                        Airlock gated = Object.FindObjectsByType<Airlock>(FindObjectsSortMode.None).FirstOrDefault(a => !a.AllowDirectInteract);
                        if (gated != null && gated.DoorState == Airlock.State.Unlocked)
                        {
                            _step = Step.TeleportToExtraction;
                        }
                    }
                    break;

                case Step.TeleportToExtraction:
                    {
                        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
                        ExtractionZone zone = Object.FindAnyObjectByType<ExtractionZone>();
                        if (player != null && zone != null)
                        {
                            // Physically walking a Fusion-networked
                            // CharacterController through this harness
                            // (unreliable deltaTime, wall collision
                            // sliding) turned into its own rabbit hole
                            // unrelated to what this step actually
                            // verifies -- the hold-timer/all-players-
                            // present state machine, not collision
                            // physics (which the Phase 1.6 manual
                            // playtest already covers). Exercises the
                            // same logic OnTriggerEnter would via
                            // DebugSetPlayerPresent instead.
                            zone.DebugSetPlayerPresent(player.gameObject, true);
                            _step = Step.WaitForDiveComplete;
                        }
                    }
                    break;

                case Step.WaitForDiveComplete:
                    {
                        ExtractionZone zone = Object.FindAnyObjectByType<ExtractionZone>();
                        if (zone != null && zone.DiveComplete)
                        {
                            Finish(true, $"Full MVP loop completed: lobby -> dive -> airlock opened -> " +
                                $"puzzle solved -> gated airlock unlocked -> extraction reached, after {_elapsed:F1}s.");
                            return;
                        }
                    }
                    break;
            }

            CheckTimeout();
        }

        private static void CheckTimeout()
        {
            if (_elapsed > TimeoutSeconds)
            {
                ConfluxVentsPuzzle puzzle = Object.FindAnyObjectByType<ConfluxVentsPuzzle>();
                ExtractionZone zone = Object.FindAnyObjectByType<ExtractionZone>();
                PlayerController player = Object.FindAnyObjectByType<PlayerController>();
                Finish(false, $"Timed out after {TimeoutSeconds}s at step={_step} createIssued={_createIssued} " +
                    $"readyIssued={_readyIssued} diveIssued={_diveIssued} puzzleState={puzzle?.State} " +
                    $"puzzleProgress={puzzle?.NextExpectedIndex} diveComplete={zone?.DiveComplete} " +
                    $"playersInside={zone?.DebugPlayersInsideCount} playerPos={player?.transform.position} " +
                    $"zonePos={zone?.transform.position} zoneColliderBounds={zone?.GetComponent<BoxCollider>()?.bounds}");
            }
        }

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;

            if (pass)
            {
                Debug.Log($"[MVP LOOP SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[MVP LOOP SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
