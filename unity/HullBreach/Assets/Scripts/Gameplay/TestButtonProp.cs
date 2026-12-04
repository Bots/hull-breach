using Fusion;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 1.6 checkpoint prop. A trivial networked
    /// interactable -- not a real puzzle (those are Phase 4) -- whose
    /// only job is proving the full interact -> RPC -> networked state
    /// -> replicated-to-everyone loop actually works end to end during
    /// the human playtest, not just that players can see each other walk
    /// around.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class TestButtonProp : NetworkBehaviour, IInteractable
    {
        [SerializeField] private Renderer _renderer;
        [SerializeField] private Color _offColor = Color.red;
        [SerializeField] private Color _onColor = Color.green;

        [Networked] private int PressCount { get; set; }

        private int _lastRenderedCount = -1;

        public override void Spawned()
        {
            ApplyVisual();
        }

        public override void Render()
        {
            if (PressCount != _lastRenderedCount)
            {
                ApplyVisual();
            }
        }

        private void ApplyVisual()
        {
            _lastRenderedCount = PressCount;
            if (_renderer != null)
            {
                _renderer.material.color = IsOn ? _onColor : _offColor;
            }
        }

        private bool IsOn => PressCount % 2 == 1;

        public string GetInteractPrompt() => IsOn ? "Press Test Button (currently ON)" : "Press Test Button (currently OFF)";

        public bool CanInteract() => true;

        public void Interact(PlayerInteractor interactor)
        {
            RPC_Press();
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_Press()
        {
            PressCount++;
        }
    }
}
