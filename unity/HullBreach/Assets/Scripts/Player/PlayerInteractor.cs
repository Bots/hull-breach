using System;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 1.3. Raycasts from the player's camera every frame
    /// looking for an <see cref="IInteractable"/>; on "E" press, calls
    /// Interact() on whatever is currently targeted.
    ///
    /// Deliberately NOT part of Fusion's tick simulation
    /// (FixedUpdateNetwork) -- target detection and the prompt UI are
    /// purely a local-client concern (every player instance decides for
    /// itself what IT is looking at), and only runs at all for the
    /// locally-owned player object (remote copies of other players on
    /// this client must not raycast or show prompts for themselves).
    /// Individual IInteractable implementations are responsible for
    /// any network-authority checks their own Interact() needs.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField]
        private Camera _eyeCamera;

        [SerializeField]
        private float _interactRange = 3f;

        [SerializeField]
        private LayerMask _interactableLayers = ~0;

        /// <summary>Raised whenever the hovered interactable (or lack thereof) changes. Null/empty string = no prompt to show.</summary>
        public event Action<string> PromptChanged;

        public IInteractable CurrentTarget { get; private set; }

        public override void Spawned()
        {
            if (!HasInputAuthority)
            {
                // Not our own player -- disable so we never raycast/prompt for someone else's view.
                enabled = false;
                return;
            }

            if (_eyeCamera == null)
            {
                _eyeCamera = GetComponentInChildren<Camera>();
            }
        }

        private void Update()
        {
            if (!HasInputAuthority || _eyeCamera == null)
            {
                return;
            }

            UpdateTarget();

            if (CurrentTarget != null && LocalInput.GameplayActive && Keyboard.current != null && Keyboard.current[Key.E].wasPressedThisFrame)
            {
                CurrentTarget.Interact(this);
            }
        }

        private void UpdateTarget()
        {
            IInteractable found = null;

            Ray ray = new(_eyeCamera.transform.position, _eyeCamera.transform.forward);
            // The scene's own physics: with several peers in one process each runner simulates its
            // own copy of the ship, and the default physics scene has none of it.
            if (gameObject.scene.GetPhysicsScene().Raycast(ray.origin, ray.direction, out RaycastHit hit, _interactRange, _interactableLayers))
            {
                if ((hit.collider.TryGetComponent<IInteractable>(out IInteractable candidate) || (candidate = hit.collider.GetComponentInParent<IInteractable>()) != null) && candidate.CanInteract())
                {
                    found = candidate;
                }
            }

            if (!ReferenceEquals(found, CurrentTarget))
            {
                CurrentTarget = found;
                PromptChanged?.Invoke(found?.GetInteractPrompt());
            }
        }
    }
}
