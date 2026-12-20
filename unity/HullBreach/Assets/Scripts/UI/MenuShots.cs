using System.Collections;
using System.IO;
using System.Linq;
using HullBreach.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HullBreach.UI
{
    /// <summary>
    /// Dev tool, dormant unless the player is launched with -hbmenushot &lt;dir&gt;. Walks the whole
    /// front end for real (boot, title, join, create a crew over Photon, ready, start the dive,
    /// the descent screen, arriving in the ship) and saves a screenshot of each state, then quits.
    /// </summary>
    public class MenuShots : MonoBehaviour
    {
        private string _dir;
        private string _joinFile; // joiner mode: wait for the host's crew code in this file

        /// <summary>
        /// -hbhostquit room|dive: the host quits (in the crew room once the joiner's ready, or part
        /// way into the dive) and the joiner has to carry on alone: take the room over, ready up and
        /// dive, or call itself back from the dive and go again.
        /// </summary>
        private static string HostQuit
        {
            get
            {
                string[] args = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(args, "-hbhostquit");
                return i < 0 ? null : i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "room";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-hbmenushot");
            if (i < 0 || i + 1 >= args.Length)
            {
                return;
            }

            var go = new GameObject("MenuShots");
            DontDestroyOnLoad(go);
            var shots = go.AddComponent<MenuShots>();
            shots._dir = args[i + 1];
            int j = System.Array.IndexOf(args, "-hbmenujoin");
            if (j >= 0 && j + 1 < args.Length)
            {
                shots._joinFile = args[j + 1];
            }
        }

        /// <summary>A throwaway save part way up the tree, so the skill tree shot has every card state in it.</summary>
        private void SeedSave()
        {
            string path = Path.Combine(_dir, "shot_save.json");
            var seed = new HullBreach.SkillTree.SaveData { Salvage = 120, LifetimeSalvage = 320, DivesCompleted = 2 };
            seed.Unlocked.AddRange(new[] { "sig_carrier", "scan_ping" });
            File.WriteAllText(path, JsonUtility.ToJson(seed));
            HullBreach.SkillTree.SaveData.PathOverride = path;
            HullBreach.SkillTree.SaveData.Reload();
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(_dir);
            SeedSave();
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            if (_joinFile != null)
            {
                yield return Joiner();
                yield break;
            }

            yield return new WaitForSecondsRealtime(0.45f);
            yield return Shot("00_boot");

            yield return Until(() => MainMenuView.Instance != null, 20f);
            MainMenuView menu = MainMenuView.Instance;
            yield return new WaitForSecondsRealtime(0.35f);
            yield return Shot("01_title_revealing");
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Shot("02_title");

            menu.Show(MainMenuView.State.Credits);
            yield return new WaitForSecondsRealtime(1.4f);
            yield return Shot("02b_credits");

            menu.Show(MainMenuView.State.Skills);
            yield return new WaitForSecondsRealtime(1.4f);
            yield return Shot("02c_skill_tree");

            menu.Show(MainMenuView.State.Join);
            yield return new WaitForSecondsRealtime(0.3f);
            menu.SetJoinCode("K7Q2X");
            yield return new WaitForSecondsRealtime(1.4f);
            yield return Shot("03_join");

            menu.Show(MainMenuView.State.Main);
            yield return new WaitForSecondsRealtime(0.4f);
            menu.CreateRoom();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("04_connecting");
            yield return Until(() => menu.Current == MainMenuView.State.Room, 40f);
            string codeFile = Path.Combine(_dir, "crew_code.txt");
            File.WriteAllText(codeFile + ".tmp", menu.RoomCode);
            File.Move(codeFile + ".tmp", codeFile);
            yield return Until(() => Crew() >= 2, 40f); // a joiner, if one was launched
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("05_room");

            if (HostQuit == "room")
            {
                // wait for the joiner's ready light, ready up ourselves so there's a stale one to clear, then go
                yield return Until(() => LobbyManager.Instance != null && LobbyManager.Instance.Runner.ActivePlayers
                    .Any(p => p != LobbyManager.Instance.Runner.LocalPlayer && LobbyManager.Instance.IsReady(p)), 40f);
                menu.ToggleReady();
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("05h_host_leaving");
                Debug.Log($"[MenuShots] host quitting from the room, crew {Crew()}");
                Application.Quit();
                yield break;
            }

            menu.ToggleReady();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("06_room_ready");
            yield return Until(() => LobbyManager.Instance != null && LobbyManager.Instance.CanStartDive, 30f);

            menu.StartDive();
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot("07_loading");
            yield return new WaitForSecondsRealtime(1.6f);
            yield return Shot("08_loading_late");
            yield return Until(() => !LoadingScreen.Visible, 90f);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("09_dive");
            bool quick = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hbquickreturn") >= 0;
            if (DiveShots.Enabled || quick)
            {
                if (!quick)
                {
                    yield return DiveShots.Host(Shot, _dir);
                }
                else
                {
                    yield return Until(() => HullBreach.Player.PlayerController.Local != null, 30f);
                    yield return new WaitForSecondsRealtime(4f);
                }

                if (HostQuit == "dive")
                {
                    yield return new WaitForSecondsRealtime(4f); // drones out, the joiner settled in
                    Debug.Log($"[MenuShots] host quitting mid-dive, drones {HullBreach.AI.RepoDrone.All.Count(d => d != null && d.Object != null)}");
                    Application.Quit();
                    yield break;
                }

                // Phase 7: the host calls the crew back to the room, same session
                EndScreen.DevShow(true);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("47_end_host");
                HullBreach.Networking.LobbyManager.ReturnCrew(HullBreach.Player.PlayerController.Local != null ? HullBreach.Player.PlayerController.Local.Runner : null);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("48_returning");
                yield return Until(() => MainMenuView.Instance != null && MainMenuView.Instance.Current == MainMenuView.State.Room && !LoadingScreen.Visible, 60f);
                yield return Until(() => Crew() >= 2, 20f);
                yield return new WaitForSecondsRealtime(2.5f);
                Debug.Log($"[MenuShots] back in the room: crew {Crew()}, avatars {Object.FindObjectsByType<HullBreach.Player.PlayerController>(FindObjectsSortMode.None).Length}, code {MainMenuView.Instance?.RoomCode}");
                Debug.Log($"[MenuShots] menu ui: {MainMenuView.Instance?.DebugUi()}");
                yield return Shot("49_back_in_room");
                // stay in the room until the joiner has its shot, or it'd see the host leave instead
                yield return Until(() => File.Exists(Path.Combine(_dir, "joiner_back.txt")), 90f);
            }

            Debug.Log($"[MenuShots] done, active scene {SceneManager.GetActiveScene().name}");
            Application.Quit();
        }

        private static int Crew()
        {
            LobbyManager lobby = LobbyManager.Instance;
            return lobby == null || lobby.Runner == null ? 0 : System.Linq.Enumerable.Count(lobby.Runner.ActivePlayers);
        }

        private IEnumerator Joiner()
        {
            yield return Until(() => MainMenuView.Instance != null, 20f);
            MainMenuView menu = MainMenuView.Instance;
            yield return Until(() => File.Exists(_joinFile), 60f);
            yield return new WaitForSecondsRealtime(0.5f);
            menu.Show(MainMenuView.State.Join);
            menu.SetJoinCode(File.ReadAllText(_joinFile).Trim());
            menu.JoinRoom();
            yield return Until(() => menu.Current == MainMenuView.State.Room && LobbyManager.Instance != null, 40f);
            yield return new WaitForSecondsRealtime(4f);
            menu.ToggleReady();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("j1_room_ready");
            if (HostQuit == "room")
            {
                yield return JoinerAfterHostQuit(menu, inDive: false);
                yield break;
            }
            yield return Until(() => LoadingScreen.Visible, 60f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("j2_loading");
            yield return Until(() => !LoadingScreen.Visible, 90f);
            yield return new WaitForSecondsRealtime(4f);
            if (HostQuit == "dive")
            {
                yield return JoinerAfterHostQuit(menu, inDive: true);
                yield break;
            }

            bool quick = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hbquickreturn") >= 0;
            if (DiveShots.Enabled || quick)
            {
                if (!quick)
                {
                    yield return DiveShots.Joiner(Shot, Path.GetDirectoryName(_joinFile));
                }

                // the host calls everyone back: we should land in the same room without our avatar
                yield return Until(() => MainMenuView.Instance != null && MainMenuView.Instance.Current == MainMenuView.State.Room && !LoadingScreen.Visible, 90f);
                yield return new WaitForSecondsRealtime(3f);
                Debug.Log($"[MenuShots] joiner lobby objects {Object.FindObjectsByType<LobbyManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
                Debug.Log($"[MenuShots] joiner back in the room: crew {Crew()}, avatars {Object.FindObjectsByType<HullBreach.Player.PlayerController>(FindObjectsSortMode.None).Length}, code {MainMenuView.Instance?.RoomCode}");
                Debug.Log($"[MenuShots] menu ui: {MainMenuView.Instance?.DebugUi()}");
                yield return Shot("j3_back_in_room");
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(_joinFile), "joiner_back.txt"), "back");
            }

            Debug.Log("[MenuShots] joiner done");
            Application.Quit();
        }

        /// <summary>
        /// The host is quitting under us. Wait for it to go, check this peer picked the room up,
        /// then prove it: from the room, stand down, ready again and dive; from a dive, use BACK TO
        /// CREW ROOM ourselves first. Logs one HOST QUIT PASS/FAIL line for whoever's reading.
        /// </summary>
        private IEnumerator JoinerAfterHostQuit(MainMenuView menu, bool inDive)
        {
            var problems = new System.Collections.Generic.List<string>();
            yield return Until(() => Crew() == 1 || (inDive && HullBreach.Player.PlayerController.Local != null
                && System.Linq.Enumerable.Count(HullBreach.Player.PlayerController.Local.Runner.ActivePlayers) == 1), 90f);
            yield return new WaitForSecondsRealtime(3f);
            Fusion.NetworkRunner runner = LobbyManager.Instance != null ? LobbyManager.Instance.Runner
                : HullBreach.Player.PlayerController.Local != null ? HullBreach.Player.PlayerController.Local.Runner : null;
            Debug.Log($"[MenuShots] host gone: players {(runner != null ? runner.ActivePlayers.Count() : -1)}, master {runner?.IsSharedModeMasterClient}, " +
                $"scene authority {runner?.IsSceneAuthority}, lobby {LobbyManager.Instance != null}, lobby authority {LobbyManager.Instance?.HasStateAuthority}, " +
                $"drones {HullBreach.AI.RepoDrone.All.Count(d => d != null && d.Object != null && d.Object.IsValid)}");
            if (runner == null || !runner.IsSceneAuthority) problems.Add("not scene authority after the host left");
            if (LobbyManager.Instance == null || !LobbyManager.Instance.HasStateAuthority) problems.Add("no LobbyManager of our own after the host left");

            if (inDive)
            {
                yield return Shot("jh1_dive_host_gone");
                EndScreen.DevShow(true);
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot("jh2_end_new_host");
                if (!EndScreen.RegroupShown) problems.Add("no BACK TO CREW ROOM on the end screen");
                LobbyManager.ReturnCrew(runner);
                yield return Until(() => MainMenuView.Instance != null && MainMenuView.Instance.Current == MainMenuView.State.Room && !LoadingScreen.Visible, 60f);
                yield return new WaitForSecondsRealtime(3f);
                menu = MainMenuView.Instance;
                if (menu == null || menu.Current != MainMenuView.State.Room) problems.Add("didn't get back to the room");
                yield return Shot("jh3_back_in_room");
                if (LobbyManager.Instance != null && !LobbyManager.Instance.IsReady(LobbyManager.Instance.Runner.LocalPlayer))
                {
                    menu?.ToggleReady();
                }
            }
            else
            {
                yield return Shot("jh1_room_host_gone");
                bool stillReady = LobbyManager.Instance != null && LobbyManager.Instance.IsReady(LobbyManager.Instance.Runner.LocalPlayer);
                if (!stillReady) problems.Add("ready light lost in the handover");
                menu.ToggleReady(); // stand down...
                yield return new WaitForSecondsRealtime(1.2f);
                if (LobbyManager.Instance != null && LobbyManager.Instance.IsReady(LobbyManager.Instance.Runner.LocalPlayer)) problems.Add("couldn't stand down");
                menu.ToggleReady(); // ...and back up
            }

            yield return Until(() => LobbyManager.Instance != null && LobbyManager.Instance.CanStartDive, 15f);
            yield return Shot("jh4_ready_to_dive");
            Debug.Log($"[MenuShots] menu ui: {MainMenuView.Instance?.DebugUi()}");
            if (LobbyManager.Instance == null || !LobbyManager.Instance.CanStartDive)
            {
                problems.Add("can't start a dive");
            }
            else
            {
                MainMenuView.Instance.StartDive();
                yield return Until(() => LoadingScreen.Visible, 20f);
                yield return Until(() => !LoadingScreen.Visible, 90f);
                yield return Until(() => HullBreach.Player.PlayerController.Local != null, 30f);
                yield return new WaitForSecondsRealtime(4f);
                yield return Shot("jh5_solo_dive");
                if (HullBreach.Player.PlayerController.Local == null) problems.Add("no avatar in the new dive");
                Debug.Log($"[MenuShots] solo dive: drones {HullBreach.AI.RepoDrone.All.Count(d => d != null && d.Object != null && d.Object.IsValid)}, " +
                    $"pickups {Object.FindObjectsByType<HullBreach.Player.ItemPickup>(FindObjectsSortMode.None).Length}");
            }

            Debug.Log(problems.Count == 0
                ? $"[MenuShots] HOST QUIT ({(inDive ? "dive" : "room")}) PASS: took the crew over, readied and started a dive alone"
                : $"[MenuShots] HOST QUIT ({(inDive ? "dive" : "room")}) FAIL: {string.Join("; ", problems)}");
            Application.Quit();
        }

        private IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
            Debug.Log($"[MenuShots] {name}");
        }

        private static IEnumerator Until(System.Func<bool> done, float timeout)
        {
            float t = 0f;
            while (!done() && t < timeout)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!done())
            {
                Debug.LogWarning("[MenuShots] timed out waiting");
            }
        }
    }
}
