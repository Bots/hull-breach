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
    /// then solve all 3 Phase 4 puzzle types in order -- each through
    /// its own real networked RPC path, not a shortcut that bypasses
    /// puzzle logic -- confirming each solve actually unlocks the
    /// airlock gating the next section (the puzzle -> progression
    /// link, now exercised 3 times instead of 1), and finally confirm
    /// ExtractionZone's own hold-timer/all-players-present logic
    /// actually completes the dive given a present player (exercised
    /// directly via DebugSetPlayerPresent rather than physically
    /// walking a Fusion-networked CharacterController there -- that
    /// turned into its own unreliable rabbit hole in this harness,
    /// unrelated to what this test is actually meant to catch
    /// regressions in).
    ///
    /// The 3 gated airlocks are told apart by Z position, not identity
    /// -- the layout is strictly increasing Z (A-B-C-D-E), so sorting
    /// all Airlocks by world Z ascending always gives [airlock1
    /// (direct), airlock2 (Conflux Vents gate), airlock3 (Cipher Lock
    /// gate), airlock4 (Dead Man's Switch gate)] in that exact order,
    /// regardless of spawn/instantiation order.
    ///
    /// Phase 6 rides along: the run uses a seeded throwaway save, checks the
    /// unlocked skills show up in the dive (extra beacon, ping, ghost call),
    /// and checks extraction pays the right salvage into the save file.
    ///
    /// What this does NOT prove: that comms degradation is audible,
    /// that the puzzle/layout is actually fun, or that a player can
    /// physically walk the corridors without getting stuck -- those
    /// need a human playing it, same honest limitation as every other
    /// automated check in this project.
    /// </summary>
    public static class MvpLoopSmokeTestRunner
    {
        private const float TimeoutSeconds = 90f;

        [MenuItem("Tools/Hull Breach/Run MVP Loop Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            SeedSave();

            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private enum Step
        {
            WaitForConnector,
            WaitForLobby,
            WaitForDive,
            CheckSkills,
            OpenAirlock1,
            SolveConfluxVents,
            WaitForAirlock2,
            SolveCipherLock,
            WaitForAirlock3,
            SolveDeadMansSwitch,
            WaitForAirlock4,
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
        private static bool _confluxPullsIssued;
        private static float _skillsCheckStarted;
        private static bool _skillsUsed;
        private static int _beacons;
        private static bool _pingOk;
        private static bool _ghostOk;
        private static bool _sightRefused;

        /// <summary>
        /// Points the save at a throwaway file holding 5 salvage and some Signal/Scan
        /// unlocks, so the run checks skill effects and the payout without touching a
        /// real save. Domain reload is off, so the override carries into Play Mode.
        /// </summary>
        private static void SeedSave()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hb_mvploop_save.json");
            var seed = new HullBreach.SkillTree.SaveData { Salvage = 5 };
            seed.Unlocked.AddRange(new[] { "sig_carrier", "sig_ghost_call", "sig_shielding", "sig_beacon_rack", "scan_ping" });
            System.IO.File.WriteAllText(path, JsonUtility.ToJson(seed));
            HullBreach.SkillTree.SaveData.PathOverride = path;
            HullBreach.SkillTree.SaveData.Reload();
        }
        private static bool _cipherSubmitIssued;
        private static bool _dmsOccupyIssued;
        private static bool _dmsReleaseIssued;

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
                            _step = Step.CheckSkills;
                            _skillsCheckStarted = _elapsed;
                        }
                    }
                    break;

                case Step.CheckSkills:
                    {
                        // Phase 6: the seeded save's unlocks show up in the dive.
                        PlayerSkills skills = PlayerSkills.Local;
                        Inventory inventory = skills != null ? skills.GetComponent<Inventory>() : null;
                        if (skills == null || inventory == null || !inventory.Object.IsValid)
                        {
                            break;
                        }
                        if (!_skillsUsed)
                        {
                            _skillsUsed = true;
                            _beacons = 0;
                            for (int i = 0; i < Inventory.SlotCount; i++)
                            {
                                if (inventory.Slots[i] == ItemId.RelayBeacon) _beacons++;
                            }
                            _pingOk = skills.TryPing() && skills.DebugPingVisible && !skills.TryPing(); // second press is on cooldown
                            _ghostOk = skills.TryGhostCall() && !skills.TryGhostCall(); // once per dive
                            _sightRefused = !skills.TryWallSight(); // not unlocked in the seeded save
                        }
                        if (skills.GhostCallActive)
                        {
                            if (_beacons != 2 || !_pingOk || !_ghostOk || !_sightRefused)
                            {
                                Finish(false, $"Skill effects wrong in the dive: beacons={_beacons} (want 2), ping={_pingOk}, ghost={_ghostOk}, wallSightRefused={_sightRefused}.");
                                return;
                            }
                            Debug.Log("[MVP LOOP SMOKE TEST] skills ok: 2 beacons (Beacon Rack), ping marks + cooldown, ghost call open on the network, wall sight refused when not owned.");
                            _step = Step.OpenAirlock1;
                        }
                        else if (_elapsed - _skillsCheckStarted > 10f)
                        {
                            Finish(false, $"Ghost call never went active on the network (beacons={_beacons}, ping={_pingOk}, ghost={_ghostOk}).");
                            return;
                        }
                    }
                    break;

                case Step.OpenAirlock1:
                    {
                        Airlock[] sorted = SortedAirlocks();
                        if (sorted.Length >= 1)
                        {
                            sorted[0].Unlock();
                            _step = Step.SolveConfluxVents;
                        }
                    }
                    break;

                case Step.SolveConfluxVents:
                    {
                        ConfluxVentsPuzzle puzzle = Object.FindAnyObjectByType<ConfluxVentsPuzzle>();
                        if (puzzle != null && !_confluxPullsIssued)
                        {
                            _confluxPullsIssued = true;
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
                            _step = Step.WaitForAirlock2;
                        }
                    }
                    break;

                case Step.WaitForAirlock2:
                    {
                        Airlock[] sorted = SortedAirlocks();
                        if (sorted.Length >= 2 && sorted[1].DoorState == Airlock.State.Unlocked)
                        {
                            _step = Step.SolveCipherLock;
                        }
                    }
                    break;

                case Step.SolveCipherLock:
                    {
                        CipherLockPuzzle puzzle = Object.FindAnyObjectByType<CipherLockPuzzle>();
                        if (puzzle != null && !_cipherSubmitIssued)
                        {
                            _cipherSubmitIssued = true;
                            // Same "read the real networked target,
                            // submit through the real RPC path" approach
                            // as Conflux Vents above -- exactly what
                            // KeypadSlot.Interact + KeypadConfirmButton
                            // would do.
                            for (int i = 0; i < CipherLockPuzzle.GlyphCount; i++)
                            {
                                puzzle.RequestSetSlot(i, puzzle.TargetSequence[i]);
                            }
                            puzzle.RequestSubmit();
                        }

                        if (puzzle != null && puzzle.State == PuzzleState.Solved)
                        {
                            _step = Step.WaitForAirlock3;
                        }
                    }
                    break;

                case Step.WaitForAirlock3:
                    {
                        Airlock[] sorted = SortedAirlocks();
                        if (sorted.Length >= 3 && sorted[2].DoorState == Airlock.State.Unlocked)
                        {
                            _step = Step.SolveDeadMansSwitch;
                        }
                    }
                    break;

                case Step.SolveDeadMansSwitch:
                    {
                        DeadMansSwitchPuzzle puzzle = Object.FindAnyObjectByType<DeadMansSwitchPuzzle>();
                        if (puzzle != null && !_dmsOccupyIssued)
                        {
                            _dmsOccupyIssued = true;
                            // Same "exactly what PressurePlate's trigger
                            // would call" real-RPC-path approach as the
                            // other two puzzles -- occupy all plates to
                            // arm the attempt.
                            for (int i = 0; i < DeadMansSwitchPuzzle.PlateCount; i++)
                            {
                                puzzle.RequestSetPlateOccupied(i, true);
                            }
                        }
                        else if (puzzle != null && _dmsOccupyIssued && !_dmsReleaseIssued
                            && puzzle.State == PuzzleState.InProgress)
                        {
                            _dmsReleaseIssued = true;
                            // Release all 3 "together" -- these RPCs all
                            // land within the same editor frame/tick,
                            // well inside the puzzle's sync window, same
                            // as a real coordinated callout would aim for.
                            for (int i = 0; i < DeadMansSwitchPuzzle.PlateCount; i++)
                            {
                                puzzle.RequestSetPlateOccupied(i, false);
                            }
                        }

                        if (puzzle != null && puzzle.State == PuzzleState.Solved)
                        {
                            _step = Step.WaitForAirlock4;
                        }
                    }
                    break;

                case Step.WaitForAirlock4:
                    {
                        Airlock[] sorted = SortedAirlocks();
                        if (sorted.Length >= 4 && sorted[3].DoorState == Airlock.State.Unlocked)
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
                            // Phase 6.6: 3/3 solved pays 160 on top of the seeded 5, and it's on disk.
                            HullBreach.SkillTree.SaveData.Reload();
                            int onDisk = HullBreach.SkillTree.SaveData.Current.Salvage;
                            if (zone.SalvageEarned != 160 || zone.PuzzlesSolved != 3 || onDisk != 165)
                            {
                                Finish(false, $"Dive completed but payout is wrong: earned={zone.SalvageEarned} solved={zone.PuzzlesSolved}/{zone.PuzzleCount} saved={onDisk} (want 160, 3/3, 165).");
                                return;
                            }
                            Finish(true, "Full MVP loop completed: lobby -> dive -> airlock opened -> " +
                                "Conflux Vents solved -> Cipher Lock solved -> Dead Man's Switch solved -> " +
                                $"extraction reached, paid {zone.SalvageEarned} salvage (saved {onDisk}), after {_elapsed:F1}s.");
                            return;
                        }
                    }
                    break;
            }

            CheckTimeout();
        }

        /// <summary>All Airlocks in the scene, sorted by world Z ascending -- see class doc comment for why this is how they're told apart.</summary>
        private static Airlock[] SortedAirlocks()
        {
            return Object.FindObjectsByType<Airlock>(FindObjectsSortMode.None)
                .OrderBy(a => a.transform.position.z)
                .ToArray();
        }

        private static void CheckTimeout()
        {
            if (_elapsed > TimeoutSeconds)
            {
                ConfluxVentsPuzzle conflux = Object.FindAnyObjectByType<ConfluxVentsPuzzle>();
                CipherLockPuzzle cipher = Object.FindAnyObjectByType<CipherLockPuzzle>();
                DeadMansSwitchPuzzle dms = Object.FindAnyObjectByType<DeadMansSwitchPuzzle>();
                ExtractionZone zone = Object.FindAnyObjectByType<ExtractionZone>();
                PlayerController player = Object.FindAnyObjectByType<PlayerController>();
                Finish(false, $"Timed out after {TimeoutSeconds}s at step={_step} createIssued={_createIssued} " +
                    $"readyIssued={_readyIssued} diveIssued={_diveIssued} confluxState={conflux?.State} " +
                    $"confluxProgress={conflux?.NextExpectedIndex} cipherState={cipher?.State} " +
                    $"dmsState={dms?.State} diveComplete={zone?.DiveComplete} " +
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
