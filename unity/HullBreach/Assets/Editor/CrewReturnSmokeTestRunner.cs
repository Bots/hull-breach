using System.Linq;
using HullBreach.AI;
using HullBreach.Gameplay;
using HullBreach.Networking;
using HullBreach.Player;
using HullBreach.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 7: one crew, several dives, one session. Creates a room, then for each dive:
    /// ready up, start, wait for the avatar and the drones, extract (DebugSetPlayerPresent, same as
    /// the MVP loop test), check the payout, have the host call the crew back, and check the room
    /// came back clean: same crew code, menu on the room, nobody ready, no avatar, no drones or
    /// pickups left over. The next dive has to spawn a fresh set (the spawners used to only ever
    /// fire once per session), and the counts have to match the first dive, not stack up.
    ///
    /// Uses a throwaway save (SaveData.PathOverride) and checks it ends with one completed dive
    /// per loop. Batch: -executeMethod HullBreach.Editor.CrewReturnSmokeTestRunner.RunSmokeTest
    /// </summary>
    public static class CrewReturnSmokeTestRunner
    {
        private const int Dives = 3;
        private const float TimeoutSeconds = 150f;

        private enum Step { WaitForConnector, WaitForRoom, WaitForDive, WaitForThreat, WaitForComplete, WaitForRoomAgain }

        private static Step _step;
        private static float _elapsed, _stepStarted;
        private static bool _finished, _readyIssued;
        private static int _dive;
        private static string _code;
        private static int _firstDrones = -1, _firstPickups = -1;
        private static float _completeAt = -1f;

        [MenuItem("Tools/Hull Breach/Run Crew Return Smoke Test")]
        public static void RunSmokeTest()
        {
            PlayerSettings.allowUnsafeCode = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hb_crewreturn_save.json");
            System.IO.File.WriteAllText(path, JsonUtility.ToJson(new HullBreach.SkillTree.SaveData()));
            HullBreach.SkillTree.SaveData.PathOverride = path;
            HullBreach.SkillTree.SaveData.Reload();

            _step = Step.WaitForConnector;
            _elapsed = 0f;
            _finished = false;
            _dive = 0;
            EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        private static void Go(Step s)
        {
            _step = s;
            _stepStarted = _elapsed;
            Debug.Log($"[CREW RETURN SMOKE TEST] dive {_dive + 1}: {s} at {_elapsed:F1}s");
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
                Finish(false, $"Timed out after {TimeoutSeconds}s on dive {_dive + 1} at {_step} ({Describe()}).");
                return;
            }

            switch (_step)
            {
                case Step.WaitForConnector:
                    {
                        var connector = Object.FindAnyObjectByType<LobbyConnector>();
                        if (connector != null)
                        {
                            connector.CreateRoom();
                            Go(Step.WaitForRoom);
                        }
                    }
                    break;

                case Step.WaitForRoom:
                    {
                        LobbyManager lobby = LobbyManager.Instance;
                        if (lobby == null || lobby.Runner == null)
                        {
                            break;
                        }

                        if (!_readyIssued)
                        {
                            _readyIssued = true;
                            lobby.SetLocalReady(true);
                        }

                        if (lobby.CanStartDive)
                        {
                            _code ??= Object.FindAnyObjectByType<LobbyConnector>()?.CurrentRoomCode;
                            lobby.StartDive();
                            Go(Step.WaitForDive);
                        }
                    }
                    break;

                case Step.WaitForDive:
                    if (PlayerController.Local != null && PlayerController.Local.Object != null && Object.FindAnyObjectByType<ExtractionZone>() != null)
                    {
                        Go(Step.WaitForThreat);
                    }
                    break;

                case Step.WaitForThreat:
                    {
                        // the drones and pickups go out 2s after the first spawn; give them a moment more
                        if (InStep < 4f)
                        {
                            break;
                        }

                        int drones = LiveDrones(), pickups = LivePickups(), avatars = Avatars();
                        if (avatars != 1)
                        {
                            Finish(false, $"Dive {_dive + 1} has {avatars} avatars for one player.");
                            return;
                        }

                        if (_dive == 0)
                        {
                            _firstDrones = drones;
                            _firstPickups = pickups;
                            if (drones == 0 || pickups == 0)
                            {
                                Finish(false, $"First dive spawned {drones} drones and {pickups} pickups, want some of each.");
                                return;
                            }
                        }
                        else if (drones != _firstDrones || pickups != _firstPickups)
                        {
                            Finish(false, $"Dive {_dive + 1} has {drones} drones and {pickups} pickups, the first had {_firstDrones} and {_firstPickups}.");
                            return;
                        }

                        Debug.Log($"[CREW RETURN SMOKE TEST] dive {_dive + 1}: 1 avatar, {drones} drones, {pickups} pickups.");
                        Object.FindAnyObjectByType<ExtractionZone>().DebugSetPlayerPresent(PlayerController.Local.gameObject, true);
                        Go(Step.WaitForComplete);
                    }
                    break;

                case Step.WaitForComplete:
                    {
                        ExtractionZone zone = Object.FindAnyObjectByType<ExtractionZone>();
                        if (zone == null || !zone.DiveComplete)
                        {
                            break;
                        }

                        HullBreach.SkillTree.SaveData.Reload();
                        int dives = HullBreach.SkillTree.SaveData.Current.DivesCompleted;
                        if (dives != _dive + 1 || zone.SalvageEarned != HullBreach.SkillTree.SalvageAward.Compute(zone.PuzzlesSolved, zone.PuzzleCount))
                        {
                            Finish(false, $"Dive {_dive + 1} paid {zone.SalvageEarned} and the save shows {dives} dives done.");
                            return;
                        }

                        if (_completeAt < 0f)
                        {
                            _completeAt = _elapsed;
                        }

                        if (_elapsed - _completeAt < 1f)
                        {
                            break; // let the end screen come up, like a person would see it
                        }

                        _completeAt = -1f;

                        if (!EndScreen.IsOpen)
                        {
                            Finish(false, $"Dive {_dive + 1} completed but the end screen isn't up ({EndScreen.DebugState}, local {PlayerController.Local != null}).");
                            return;
                        }

                        if (!LobbyManager.CanReturnCrew(PlayerController.Local.Runner))
                        {
                            Finish(false, "The only player can't call the crew back (should be the host).");
                            return;
                        }

                        LobbyManager.ReturnCrew(PlayerController.Local.Runner);
                        _readyIssued = false;
                        Go(Step.WaitForRoomAgain);
                    }
                    break;

                case Step.WaitForRoomAgain:
                    {
                        MainMenuView menu = MainMenuView.Instance;
                        LobbyManager lobby = LobbyManager.Instance;
                        if (menu == null || menu.Current != MainMenuView.State.Room || lobby == null || lobby.Runner == null || InStep < 1.5f)
                        {
                            break;
                        }

                        string code = Object.FindAnyObjectByType<LobbyConnector>()?.CurrentRoomCode;
                        int avatars = Avatars(), drones = LiveDrones(), pickups = LivePickups();
                        bool ready = lobby.IsReady(lobby.Runner.LocalPlayer);
                        if (code != _code || avatars != 0 || drones != 0 || pickups != 0 || ready || EndScreen.IsOpen)
                        {
                            Finish(false, $"Room after dive {_dive + 1} isn't clean: code {code} (want {_code}), {avatars} avatars, {drones} drones, " +
                                $"{pickups} pickups, ready={ready}, endScreen={EndScreen.IsOpen}.");
                            return;
                        }

                        Debug.Log($"[CREW RETURN SMOKE TEST] dive {_dive + 1}: back in room {code}, clean.");
                        _dive++;
                        if (_dive >= Dives)
                        {
                            Finish(true, $"{Dives} dives in one session, crew {_code}: each extracted, paid into the save " +
                                $"({HullBreach.SkillTree.SaveData.Current.DivesCompleted} dives, {HullBreach.SkillTree.SaveData.Current.Salvage} salvage), " +
                                $"came back to a clean room and dived again with fresh drones and pickups, after {_elapsed:F1}s.");
                            return;
                        }

                        Go(Step.WaitForRoom);
                    }
                    break;
            }
        }

        private static int Avatars() => Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Count(p => p.Object != null && p.Object.IsValid);
        private static int LiveDrones() => RepoDrone.All.Count(d => d != null && d.Object != null && d.Object.IsValid);
        private static int LivePickups() => Object.FindObjectsByType<ItemPickup>(FindObjectsSortMode.None).Count(p => p.Object != null && p.Object.IsValid);

        private static string Describe() =>
            $"avatars {Avatars()}, drones {LiveDrones()}, pickups {LivePickups()}, lobby {(LobbyManager.Instance != null)}, " +
            $"menu {MainMenuView.Instance?.Current.ToString() ?? "none"}, endScreen {EndScreen.IsOpen}";

        private static void Finish(bool pass, string detail)
        {
            _finished = true;
            EditorApplication.update -= Tick;
            HullBreach.SkillTree.SaveData.PathOverride = null;
            HullBreach.SkillTree.SaveData.Reload();
            if (pass)
            {
                Debug.Log($"[CREW RETURN SMOKE TEST] PASS -- {detail}");
            }
            else
            {
                Debug.LogError($"[CREW RETURN SMOKE TEST] FAIL -- {detail}");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
