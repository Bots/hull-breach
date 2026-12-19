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
            if (other.GetComponentInParent<HullBreach.Player.PlayerController>() != null)
            {
                _playersInside.Add(other.transform.root.gameObject);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            _playersInside.Remove(other.transform.root.gameObject);
        }

        private void Update()
        {
            if (DiveComplete)
            {
                return;
            }

            NetworkRunner runner = NetworkRunner.Instances.FirstOrDefault(r => r != null && r.IsRunning);
            int activePlayerCount = runner != null ? runner.ActivePlayers.Count() : 0;

            bool allPresent = activePlayerCount > 0 && _playersInside.Count >= activePlayerCount;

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
