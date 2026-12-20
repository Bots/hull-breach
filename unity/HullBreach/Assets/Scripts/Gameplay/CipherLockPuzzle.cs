using System.Linq;
using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.3, collapsed the same way ConfluxVentsPuzzle was:
    /// a bulkhead display (OnGUI, real TMP/Canvas is Phase 8) shows a
    /// randomized GlyphCount-long glyph sequence out of GlyphValueCount
    /// possible glyphs; a keypad in another section (KeypadSlot per
    /// digit + KeypadConfirmButton) must be set to match it before a
    /// lockout timer expires. Deliberately 6 glyphs, not the plan's 8 --
    /// same "cheapest thing that proves the mechanic" reasoning as
    /// ConfluxVentsPuzzle's 3-lever collapse; widening the glyph set is
    /// a content pass (Milestone A), not an MVP-loop concern.
    ///
    /// Differs from Conflux Vents on purpose (the plan calls this out
    /// explicitly, "these two puzzles should feel different"): the
    /// player sets ALL slots first, then submits one shot, rather than
    /// each correct input advancing a shared pointer. A wrong submit
    /// resets the attempt and restarts the lockout clock; it does NOT
    /// re-randomize the target sequence (unlike Conflux Vents) so a
    /// team that misheard one glyph over degraded comms can retry with
    /// the same target instead of the goalpost moving on them.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class CipherLockPuzzle : NetworkBehaviour, IPuzzleRoom
    {
        public const int GlyphCount = 4;
        public const int GlyphValueCount = 6;

        [SerializeField] private float _lockoutSeconds = 30f;
        [SerializeField] private float _displayRevealRadius = 4f;
        [SerializeField] private Transform _displayAnchor;
        [SerializeField] private Airlock _gatedAirlock;
        [SerializeField] private AudioClip _solveClip;
        [SerializeField] private AudioClip _failClip;

        /// <summary>See ConfluxVentsPuzzle.SetGatedAirlock for why this is a runtime setter, not a prefab-time reference.</summary>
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

        [Networked, Capacity(GlyphCount)]
        public NetworkArray<int> TargetSequence => default;

        [Networked, Capacity(GlyphCount)]
        private NetworkArray<int> AttemptSequence => default;

        [Networked] private PuzzleState _state { get; set; }
        [Networked] private TickTimer LockoutWindow { get; set; }
        [Networked] private int FailCount { get; set; }

        public PuzzleState State => _state;

        private PuzzleState _lastRenderedState;
        private int _lastRenderedFailCount;

        public override void Render()
        {
            // See ConfluxVentsPuzzle.Render for why this (not OnSolve/
            // OnFail) is where "every client hears this" audio belongs.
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
                RandomizeTarget();
                _state = PuzzleState.Idle;
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority && _state == PuzzleState.InProgress && LockoutWindow.Expired(Runner))
            {
                OnFail();
            }
        }

        /// <summary>Called by a KeypadSlot when its owning player cycles that slot's glyph.</summary>
        public void RequestSetSlot(int slotIndex, int glyphValue) => RPC_SetSlot(slotIndex, glyphValue);

        /// <summary>Called by a KeypadConfirmButton.</summary>
        public void RequestSubmit() => RPC_Submit();

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetSlot(int slotIndex, int glyphValue)
        {
            if (_state == PuzzleState.Solved || slotIndex < 0 || slotIndex >= GlyphCount)
            {
                return;
            }

            OnAttempt();
            AttemptSequence.Set(slotIndex, ((glyphValue % GlyphValueCount) + GlyphValueCount) % GlyphValueCount);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_Submit()
        {
            if (_state == PuzzleState.Solved)
            {
                return;
            }

            OnAttempt();

            bool matches = true;
            for (int i = 0; i < GlyphCount; i++)
            {
                if (AttemptSequence[i] != TargetSequence[i])
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                OnSolve();
            }
            else
            {
                OnFail();
            }
        }

        public void OnEnter()
        {
            // No distinct "first looked at the bulkhead" state needed --
            // same reasoning as ConfluxVentsPuzzle.OnEnter.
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
                LockoutWindow = TickTimer.CreateFromSeconds(Runner, _lockoutSeconds);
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
            for (int i = 0; i < GlyphCount; i++)
            {
                AttemptSequence.Set(i, 0);
            }
            _state = PuzzleState.Idle;
        }

        private void RandomizeTarget()
        {
            var rng = new System.Random();
            for (int i = 0; i < GlyphCount; i++)
            {
                TargetSequence.Set(i, rng.Next(GlyphValueCount));
                AttemptSequence.Set(i, 0);
            }
        }

        public int GetAttemptSlot(int slotIndex) => AttemptSequence[slotIndex];

        private void OnGUI()
        {
            if (PlayerController.Local == null || _displayAnchor == null)
            {
                return;
            }

            float distance = Vector3.Distance(PlayerController.Local.transform.position, _displayAnchor.position);
            if (distance > _displayRevealRadius)
            {
                return;
            }

            GUI.Box(new Rect(Screen.width / 2f - 150f, 20f, 300f, 110f), "");
            GUI.Label(new Rect(Screen.width / 2f - 140f, 25f, 280f, 20f), $"CIPHER LOCK -- state: {_state}");

            string targetLabel = string.Join(" ", Enumerable.Range(0, GlyphCount).Select(i => TargetSequence[i].ToString()));
            GUI.Label(new Rect(Screen.width / 2f - 140f, 50f, 280f, 20f), $"Glyph order: {targetLabel}");

            string attemptLabel = string.Join(" ", Enumerable.Range(0, GlyphCount).Select(i => AttemptSequence[i].ToString()));
            GUI.Label(new Rect(Screen.width / 2f - 140f, 75f, 280f, 20f), $"Keypad set to: {attemptLabel}");
        }
    }
}
