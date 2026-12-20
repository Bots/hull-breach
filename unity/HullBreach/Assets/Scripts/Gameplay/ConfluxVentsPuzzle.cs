using System.Linq;
using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.2, collapsed to the minimum that makes an
    /// actual MVP loop playable: a console (shown via a simple OnGUI
    /// overlay when a player stands close enough -- real TMP/Canvas UI
    /// is Phase 8, not this pass) displays a 3-step lever sequence; 3
    /// VentLever siblings must be pulled in that order within a time
    /// window. Solving unlocks a gated Airlock (the plan's puzzle ->
    /// progression link); failing resets the sequence and raises
    /// AlarmBus (nothing subscribes to it yet -- that's Phase 5).
    ///
    /// Deliberately merges the plan's separate ConsoleDisplay/SymbolSet
    /// pieces into this one class for now rather than building a
    /// ScriptableObject symbol set for 3 numbers -- splitting those out
    /// properly is real Phase 4.2 scope once there's more than one
    /// puzzle room using it, not needed to prove the loop works.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class ConfluxVentsPuzzle : NetworkBehaviour, IPuzzleRoom
    {
        private const int LeverCount = 3;

        [SerializeField] private float _attemptWindowSeconds = 25f;
        [SerializeField] private float _consoleRevealRadius = 4f;
        [SerializeField] private Transform _consoleAnchor;
        [SerializeField] private Airlock _gatedAirlock;
        [SerializeField] private AudioClip _solveClip;
        [SerializeField] private AudioClip _failClip;

        /// <summary>
        /// The gated airlock is a SEPARATE NetworkObject, spawned
        /// independently at runtime (see DiveSceneBootstrap) -- it
        /// can't be wired as a prefab-time serialized reference like
        /// _consoleAnchor can, since neither instance exists until
        /// spawn time. Only the scene-authority peer (the one actually
        /// doing both spawns) needs this set correctly: OnSolve/OnFail
        /// are already gated on HasStateAuthority, so a non-authority
        /// peer's puzzle copy never reads this field at all.
        /// </summary>
        public void SetGatedAirlock(Airlock airlock)
        {
            _gatedAirlock = airlock;
            if (Object != null && Object.HasStateAuthority)
            {
                GatedAirlockNet = airlock;
            }
        }

        // The same link, networked, so whoever takes the room over when the host quits can still
        // open the door. The local field above only ever got set on the peer that spawned both.
        [Networked] private Airlock GatedAirlockNet { get; set; }

        private Airlock GatedAirlock => _gatedAirlock != null ? _gatedAirlock : GatedAirlockNet;

        [Networked, Capacity(LeverCount)]
        public NetworkArray<int> RequiredSequence => default;

        [Networked, Capacity(LeverCount)]
        private NetworkArray<NetworkBool> LeverVisualPulled => default;

        [Networked] public int NextExpectedIndex { get; private set; }
        [Networked] private PuzzleState _state { get; set; }
        [Networked] private TickTimer AttemptWindow { get; set; }
        [Networked] private int FailCount { get; set; }

        public PuzzleState State => _state;

        private PuzzleState _lastRenderedState;
        private int _lastRenderedFailCount;

        public override void Render()
        {
            // Everyone's copy of this NetworkBehaviour runs Render(),
            // unlike OnSolve/OnFail/RPC_* which are authority-gated --
            // so this is where "every client should hear this" audio
            // belongs (see Airlock.ApplyVisual for the same pattern).
            // FailCount is tracked separately from _state because
            // OnFail() resets _state straight back to Idle in the same
            // tick, so an Idle->Idle diff would never fire.
            if (_state == PuzzleState.Solved && _lastRenderedState != PuzzleState.Solved)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(_solveClip, transform.position);
            }
            if (FailCount != _lastRenderedFailCount)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(_failClip, transform.position);
            }
            _lastRenderedState = _state;
            _lastRenderedFailCount = FailCount;
        }

        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                RandomizeSequence();
                _state = PuzzleState.Idle;
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority && _state == PuzzleState.InProgress && AttemptWindow.Expired(Runner))
            {
                OnFail();
            }
        }

        /// <summary>Called by a VentLever when its owning player pulls it. Forwards to the state authority via RPC -- VentLever itself is a plain MonoBehaviour, not networked.</summary>
        public void RequestPull(int leverIndex)
        {
            RPC_RequestPull(leverIndex);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestPull(int leverIndex)
        {
            if (_state == PuzzleState.Solved)
            {
                return; // already done -- ignore further pulls rather than re-triggering Solve.
            }

            OnAttempt();

            if (leverIndex == RequiredSequence[NextExpectedIndex])
            {
                LeverVisualPulled.Set(leverIndex, true);
                NextExpectedIndex++;

                if (NextExpectedIndex >= LeverCount)
                {
                    OnSolve();
                }
            }
            else
            {
                OnFail();
            }
        }

        public void OnEnter()
        {
            // No distinct "first engaged with the console" state needed
            // for this collapsed MVP version -- OnAttempt() already
            // covers "the attempt actually started" on the first lever
            // pull, which is the only transition that matters for the
            // timer/AlarmBus. Kept as a real method (not removed from
            // the interface implementation) so IPuzzleRoom stays a
            // genuine, checkable contract.
        }

        public void OnAttempt()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            if (_state == PuzzleState.Idle)
            {
                _state = PuzzleState.InProgress;
                AttemptWindow = TickTimer.CreateFromSeconds(Runner, _attemptWindowSeconds);
            }
        }

        public void OnSolve()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            _state = PuzzleState.Solved;
            Airlock gate = GatedAirlock;
            if (gate != null)
            {
                gate.Unlock();
            }
        }

        public void OnFail()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            AlarmBus.RaiseAlert(0.5f, transform.position);
            FailCount++;
            RandomizeSequence();
            NextExpectedIndex = 0;
            _state = PuzzleState.Idle;
        }

        private void RandomizeSequence()
        {
            // Fisher-Yates over a fixed [0, LeverCount) permutation --
            // every lever appears exactly once, so "lever index <
            // NextExpectedIndex" visual tracking below never has to
            // handle a repeated index.
            int[] values = { 0, 1, 2 };
            var rng = new System.Random();
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }

            for (int i = 0; i < LeverCount; i++)
            {
                RequiredSequence.Set(i, values[i]);
                LeverVisualPulled.Set(i, false);
            }
        }

        public bool IsLeverVisuallyPulled(int leverIndex) => LeverVisualPulled[leverIndex];

        private void OnGUI()
        {
            if (PlayerController.Local == null || _consoleAnchor == null)
            {
                return;
            }

            float distance = Vector3.Distance(PlayerController.Local.transform.position, _consoleAnchor.position);
            if (distance > _consoleRevealRadius)
            {
                return;
            }

            GUI.Box(new Rect(Screen.width / 2f - 150f, 20f, 300f, 90f), "");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 25f, 280f, 20f), $"CONFLUX VENTS -- state: {_state}");

            string sequenceLabel = string.Join("  ", System.Linq.Enumerable.Range(0, LeverCount).Select(i => (RequiredSequence[i] + 1).ToString()));
            GUI.Label(new Rect(Screen.width / 2f - 140f, 50f, 280f, 20f), $"Pull order: {sequenceLabel}");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 75f, 280f, 20f), $"Progress: {NextExpectedIndex}/{LeverCount}");
        }
    }
}
