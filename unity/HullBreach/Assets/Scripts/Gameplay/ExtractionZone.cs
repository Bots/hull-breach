using System.Collections.Generic;
using System.Linq;
using Fusion;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 7.2, deliberately simplified for this MVP pass:
    /// reaching this trigger with every connected player present for a
    /// short hold time ends the dive. The real plan calls for a
    /// Dead Man's Switch-reuse "unseal gate" and a full
    /// Lobby/Boarding/MidDive/Extraction/Debrief state machine --
    /// skipped here on purpose. Returning players all the way back to
    /// the Lobby scene would exercise LobbyConnector.StartSession() a
    /// SECOND time on a scene that already has a running Fusion
    /// session, which it was never written to handle (it creates a
    /// brand new NetworkRunner unconditionally) -- untested and risky
    /// to ship blind. So this stops at a clean "DIVE COMPLETE" local (drawn by UI.EndScreen)
    /// overlay instead of actually reloading Lobby, which is enough to
    /// prove the full playable loop without gambling on an unverified
    /// code path. Fixing LobbyConnector for real re-entry is a known,
    /// explicitly flagged follow-up, not done here.
    ///
    /// Plain MonoBehaviour, not networked -- every client independently
    /// detects "are all players physically standing in this trigger
    /// right now" from its own local collider events, same as every
    /// other zone component in this project (InterferenceZone,
    /// ClarityOverrideZone, CommsZone).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ExtractionZone : MonoBehaviour
    {
        [SerializeField] private float _holdSeconds = 3f;

        private readonly HashSet<GameObject> _playersInside = new();
        private float _holdTimer;

        public bool DiveComplete { get; private set; }

        /// <summary>Debug-only exposure for the MVP loop smoke test's timeout diagnostics.</summary>
        public int DebugPlayersInsideCount => _playersInside.Count;

        /// <summary>
        /// Test-only hook that directly exercises the same logic
        /// OnTriggerEnter/Exit would, without needing a real physics
        /// collision. Added after discovering that physically walking
        /// a Fusion-networked CharacterController through a test
        /// harness (no real per-frame deltaTime, collision sliding
        /// near walls) is its own unreliable rabbit hole, unrelated to
        /// what's actually being verified here (the hold-timer/
        /// all-players-present state machine, not collision physics,
        /// which the Phase 1.6 manual playtest already covers).
        /// </summary>
        public void DebugSetPlayerPresent(GameObject player, bool present)
        {
            if (present)
            {
                _playersInside.Add(player);
            }
            else
            {
                _playersInside.Remove(player);
            }
        }

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            // the player object itself, not transform.root: Fusion parents scene content under its own roots
            var player = other.GetComponentInParent<HullBreach.Player.PlayerController>();
            if (player != null)
            {
                _playersInside.Add(player.gameObject);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            var player = other.GetComponentInParent<HullBreach.Player.PlayerController>();
            if (player != null)
            {
                _playersInside.Remove(player.gameObject);
            }
        }

        private void Update()
        {
            if (DiveComplete)
            {
                return;
            }

            // Phase 7.2: every LIVING player has to be on the pad. A downed crewmate nobody can reach
            // doesn't hold the shuttle hostage; if everyone's down the dive is lost anyway (EndScreen).
            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            int living = 0, livingInside = 0, withHealth = 0;
            foreach (HullBreach.Player.PlayerHealth h in HullBreach.Player.PlayerHealth.All)
            {
                if (h == null || h.Object == null || !h.Object.IsValid || h.Runner != runner)
                {
                    continue;
                }

                withHealth++;
                if (h.Downed)
                {
                    continue;
                }

                living++;
                if (_playersInside.Contains(h.gameObject))
                {
                    livingInside++;
                }
            }

            if (withHealth == 0 && runner != null)
            {
                // no health on the players (old test rigs): fall back to everyone connected
                living = runner.ActivePlayers.Count();
                livingInside = _playersInside.Count;
            }

            bool allPresent = living > 0 && livingInside >= living;

            _holdTimer = allPresent ? _holdTimer + Time.deltaTime : 0f;

            if (_holdTimer >= _holdSeconds)
            {
                DiveComplete = true;
                PayOut();
            }
        }

        /// <summary>Phase 6.6: what this dive paid, for the end screen.</summary>
        public int PuzzlesSolved { get; private set; }
        public int PuzzleCount { get; private set; }
        public int SalvageEarned { get; private set; }
        public bool PaidOut { get; private set; }

        /// <summary>How many of the crew were down when the shuttle left, for the end screen.</summary>
        public int LeftBehind { get; private set; }

        private void PayOut()
        {
            // Every client runs this zone locally, so every player gets paid into their own save.
            // Counted from the puzzles' replicated state, so all clients agree on the number.
            PuzzleCount = 0;
            PuzzlesSolved = 0;
            foreach (MonoBehaviour b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (b is IPuzzleRoom room && b.gameObject.scene == gameObject.scene)
                {
                    PuzzleCount++;
                    if (room.State == PuzzleState.Solved)
                    {
                        PuzzlesSolved++;
                    }
                }
            }

            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            LeftBehind = HullBreach.Player.PlayerHealth.All.Count(h => h != null && h.Object != null && h.Object.IsValid && h.Runner == runner && h.Downed);
            SalvageEarned = HullBreach.SkillTree.SalvageAward.Grant(PuzzlesSolved, PuzzleCount);
            PaidOut = true;
            Debug.Log($"[ExtractionZone] Dive complete: {PuzzlesSolved}/{PuzzleCount} puzzles, +{SalvageEarned} salvage " +
                $"(total {HullBreach.SkillTree.SaveData.Current.Salvage}, saved to {HullBreach.SkillTree.SaveData.FilePath}).");
        }

        /// <summary>Dev screenshot hook: the end screen's numbers without paying anything.</summary>
        public void DebugSetPayout(int solved, int count, int earned)
        {
            PuzzlesSolved = solved;
            PuzzleCount = count;
            SalvageEarned = earned;
            PaidOut = true;
        }
    }
}
