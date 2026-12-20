using System.Linq;
using Fusion;
using HullBreach.AI;
using HullBreach.Gameplay;
using HullBreach.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// How a dive ends: everyone made it to extraction, or the whole crew is down. Watches both
    /// from the networked state every peer already has (ExtractionZone, each player's
    /// PlayerHealth), so it needs no network object of its own. Replaces ExtractionZone's old
    /// OnGUI box. Shows what the run cost and what it paid in salvage for the skill tree. The host
    /// calls the whole crew back to the room for the next dive (same session, same crew code);
    /// anyone can leave the crew for the title instead.
    /// </summary>
    public class EndScreen : MonoBehaviour
    {
        private const float FailAfter = 2.5f; // a moment to see it coming, in case a revive is already under way

        private static EndScreen _instance;
        public static bool IsOpen => _instance != null && _instance._shown;

        /// <summary>For test failure messages.</summary>
        public static string DebugState => _instance == null ? "no instance" : $"built {_instance._root != null}, shown {_instance._shown}";

        private UIDocument _doc;
        private VisualElement _root;
        private Label _kicker, _title, _body, _stats;
        private VisualElement _ledger;
        private Button _regroup;
        private Label _waiting;
        private bool _shown;
        private float _allDown, _check;

        public static void Ensure()
        {
            if (_instance == null)
            {
                var go = new GameObject("EndScreen");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<EndScreen>();
            }
        }

        private void Start()
        {
            _doc = UiAssets.Document("EndScreen", 450, out _root, transform);
            _root.AddToClassList("overlay");
            _root.AddToClassList("pause");
            _root.AddToClassList("end");
            var column = UiAssets.Box("pause-column");
            _root.Add(column);
            _kicker = UiAssets.Text("", "kicker", "pause-kicker");
            _title = UiAssets.Text("", "pause-title", "display", "end-title");
            _body = UiAssets.Text("", "end-body");
            _stats = UiAssets.Text("", "caption", "end-stats");
            column.Add(_kicker);
            column.Add(_title);
            column.Add(_body);
            column.Add(_stats);
            _ledger = UiAssets.Box("end-ledger");
            column.Add(_ledger);
            var row = UiAssets.Box("btn-row");
            _regroup = MainMenuView.Btn("BACK TO CREW ROOM", Regroup, "primary");
            row.Add(_regroup);
            row.Add(MainMenuView.Btn("LEAVE CREW", PauseMenu.LeaveToMenu));
            column.Add(row);
            _waiting = UiAssets.Text("WAITING ON THE HOST TO CALL THE CREW BACK", "caption", "end-waiting");
            column.Add(_waiting);
            _root.style.display = DisplayStyle.None;
        }

        private void Update()
        {
            if (_root == null) return;
            PlayerController local = PlayerController.Local;
            if (local == null || local.Object == null)
            {
                if (_shown) Hide();
                _allDown = 0f;
                return;
            }

            if ((_check -= Time.unscaledDeltaTime) > 0f) return;
            _check = 0.25f;
            NetworkRunner runner = local.Runner;
            if (_shown)
            {
                // the host can quit while this is up; whoever takes over gets the button
                ShowHostControls(runner);
                return;
            }

            var zone = FindAnyObjectByType<ExtractionZone>();
            if (zone != null && zone.DiveComplete)
            {
                Show(true, runner);
                return;
            }

            var crew = PlayerHealth.All.Where(h => h != null && h.Object != null && h.Runner == runner).ToList();
            bool wiped = crew.Count > 0 && crew.All(h => h.Downed);
            _allDown = wiped ? _allDown + 0.25f : 0f;
            if (_allDown >= FailAfter) Show(false, runner);
        }

        private void Show(bool won, NetworkRunner runner)
        {
            _shown = true;
            int drones = RepoDrone.All.Count(d => d != null && d.Object != null && d.Runner == runner);
            int downed = RepoDrone.All.Count(d => d != null && d.Object != null && d.Runner == runner && d.Dead);
            int crew = PlayerHealth.All.Count(h => h != null && h.Object != null && h.Runner == runner);

            _kicker.text = won ? "HULL BN-0471   //   SALVAGE LOGGED" : "HULL BN-0471   //   CONTACT LOST";
            _title.text = won ? "DIVE COMPLETE" : "DIVE FAILED";
            _title.EnableInClassList("failed", !won);
            int leftBehind = won && FindAnyObjectByType<ExtractionZone>() is { } z ? z.LeftBehind : 0;
            _body.text = !won
                ? "The whole crew is down. The recovery drones log your gear as company property and the hull goes quiet again."
                : leftBehind == 0
                    ? "The whole crew made extraction. Botsone Industries will never know it was gone."
                    : $"You made extraction, but {(leftBehind == 1 ? "one of the crew was" : leftBehind + " of the crew were")} still down when the shuttle sealed. The shuttle pulled them in on the tether.";
            _stats.text = $"CREW  {crew}      DRONES DOWNED  {downed} / {drones}";
            FillLedger(won ? FindAnyObjectByType<ExtractionZone>() : null);
            _regroup.SetEnabled(true);
            ShowHostControls(runner);

            _root.style.display = DisplayStyle.Flex;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private void ShowHostControls(NetworkRunner runner)
        {
            bool host = HullBreach.Networking.LobbyManager.CanReturnCrew(runner);
            _regroup.style.display = host ? DisplayStyle.Flex : DisplayStyle.None;
            _waiting.style.display = host ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>For tests: is BACK TO CREW ROOM showing right now.</summary>
        public static bool RegroupShown => IsOpen && _instance._regroup.style.display.value == DisplayStyle.Flex;

        private void Regroup()
        {
            _regroup.SetEnabled(false); // one press is plenty, the load takes a moment
            HullBreach.Networking.LobbyManager.ReturnCrew(PlayerController.Local != null ? PlayerController.Local.Runner : null);
        }

        private void FillLedger(ExtractionZone zone)
        {
            _ledger.Clear();
            if (zone == null || !zone.PaidOut)
            {
                _ledger.style.display = DisplayStyle.None;
                return;
            }

            _ledger.style.display = DisplayStyle.Flex;
            void Row(string label, string value, params string[] classes)
            {
                var row = UiAssets.Box("ledger-row");
                foreach (string c in classes) row.AddToClassList(c);
                row.Add(UiAssets.Text(label, "ledger-label"));
                row.Add(UiAssets.Text(value, "ledger-value", "mono"));
                _ledger.Add(row);
            }

            bool sweep = zone.PuzzleCount > 0 && zone.PuzzlesSolved >= zone.PuzzleCount;
            Row("EXTRACTION FEE", HullBreach.SkillTree.SalvageAward.Base.ToString());
            Row($"PUZZLES SOLVED  {zone.PuzzlesSolved} / {zone.PuzzleCount}", (HullBreach.SkillTree.SalvageAward.PerPuzzle * zone.PuzzlesSolved).ToString());
            if (sweep) Row("CLEAN SWEEP", HullBreach.SkillTree.SalvageAward.AllSolvedBonus.ToString());
            Row("SALVAGE EARNED", "+" + zone.SalvageEarned, "total");
            Row("CREW SALVAGE NOW", HullBreach.SkillTree.SaveData.Current.Salvage.ToString(), "bank");
            _ledger.Add(UiAssets.Text("Spend it on the skill tree from the main menu.", "caption", "ledger-hint"));
        }

        private void Hide()
        {
            _shown = false;
            _root.style.display = DisplayStyle.None;
        }

        /// <summary>Dev hook for scripted screenshots.</summary>
        public static void DevShow(bool won)
        {
            Ensure();
            if (_instance._root == null || PlayerController.Local == null) return;
            _instance.Show(won, PlayerController.Local.Runner);
        }

        public static void DevHide()
        {
            if (_instance != null && _instance._root != null) _instance.Hide();
        }
    }
}
