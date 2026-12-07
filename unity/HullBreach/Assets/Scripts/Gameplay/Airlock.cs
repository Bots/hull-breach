using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 2.3. Networked door state between two ship
    /// sections. Exposes <see cref="Unlock"/> for later puzzle/switch
    /// logic (Phase 4) to call; implements <see cref="IInteractable"/>
    /// itself for now so Phase 2 is testable standalone before any
    /// puzzle gates it ("wire it to a plain button" per the plan --
    /// this IS that plain button, for the moment). Once puzzles land,
    /// a puzzle can still call Unlock() directly; whether the direct
    /// walk-up-and-press-E path should keep working alongside a gate is
    /// a Phase 4 design call, not this one.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class Airlock : NetworkBehaviour, IInteractable
    {
        [SerializeField] private Transform _doorPanel;
        [SerializeField] private Collider _blockingCollider;
        [SerializeField] private Vector3 _openLocalPosition = new(0f, 3f, 0f);
        [SerializeField] private bool _allowDirectInteract = true;
        [SerializeField] private AudioClip _openClip;
        [SerializeField] private AudioClip _closeClip;

        public enum State
        {
            Locked,
            Unlocked,
        }

        [Networked] public State DoorState { get; private set; } = State.Locked;

        /// <summary>Whether this instance can be opened directly by walking up and pressing interact, vs. only via Unlock() being called by puzzle/switch logic. Exposed publicly so test/debug code can tell two Airlock instances apart without relying on GameObject naming (which Instantiate/clone naming can't be relied on for).</summary>
        public bool AllowDirectInteract => _allowDirectInteract;

        private Vector3 _closedLocalPosition;
        private State _lastRendered = State.Locked;

        private void Awake()
        {
            if (_doorPanel != null)
            {
                _closedLocalPosition = _doorPanel.localPosition;
            }
        }

        public override void Spawned()
        {
            ApplyVisual(playAudio: false);
        }

        public override void Render()
        {
            if (DoorState != _lastRendered)
            {
                ApplyVisual(playAudio: true);
            }
        }

        private void ApplyVisual(bool playAudio)
        {
            _lastRendered = DoorState;
            bool unlocked = DoorState == State.Unlocked;

            if (_doorPanel != null)
            {
                _doorPanel.localPosition = unlocked ? _openLocalPosition : _closedLocalPosition;
            }

            if (_blockingCollider != null)
            {
                _blockingCollider.enabled = !unlocked;
            }

            // Runs inside Render(), which every peer calls (not just
            // state authority) -- unlike OnSolve/RPC methods, this is
            // the right place for "everyone should hear this" audio.
            // Gated by playAudio=false on the initial Spawned() call so
            // establishing the starting Locked state doesn't play a
            // phantom close sound.
            if (playAudio)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(unlocked ? _openClip : _closeClip, transform.position);
            }
        }

        /// <summary>Called by puzzle/switch logic (Phase 4) or, for now, directly via interact.</summary>
        public void Unlock()
        {
            RPC_Unlock();
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_Unlock()
        {
            DoorState = State.Unlocked;
        }

        public string GetInteractPrompt() => (_allowDirectInteract && DoorState == State.Locked) ? "Open Airlock" : null;

        public bool CanInteract() => _allowDirectInteract && DoorState == State.Locked;

        public void Interact(PlayerInteractor interactor)
        {
            Unlock();
        }
    }
}
