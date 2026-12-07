using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.2. One of 3 levers under a ConfluxVentsPuzzle.
    /// Deliberately a plain MonoBehaviour, not a NetworkBehaviour --
    /// it has no state of its own worth replicating (the puzzle already
    /// tracks which levers have been correctly pulled), it just forwards
    /// "this lever was interacted with" up to the puzzle, which is the
    /// actual networked authority.
    /// </summary>
    public class VentLever : MonoBehaviour, IInteractable
    {
        [SerializeField] private int _leverIndex;
        [SerializeField] private Renderer _renderer;
        [SerializeField] private Color _idleColor = Color.gray;
        [SerializeField] private Color _pulledColor = Color.green;
        [SerializeField] private AudioClip _pullClip;

        private ConfluxVentsPuzzle _puzzle;

        private void Awake()
        {
            _puzzle = GetComponentInParent<ConfluxVentsPuzzle>();
        }

        private void Update()
        {
            if (_renderer == null || _puzzle == null)
            {
                return;
            }

            _renderer.material.color = _puzzle.IsLeverVisuallyPulled(_leverIndex) ? _pulledColor : _idleColor;
        }

        public string GetInteractPrompt() => $"Pull Lever {_leverIndex + 1}";

        public bool CanInteract() => _puzzle != null && _puzzle.State != PuzzleState.Solved;

        public void Interact(PlayerInteractor interactor)
        {
            // Local-feedback-only sound: only the interacting client's
            // own click/raycast triggers this, so only they hear it --
            // fine for immediate "my input registered" feedback, unlike
            // the puzzle's own solve/fail cues which must reach every
            // client (see ConfluxVentsPuzzle.Render).
            HullBreach.Audio.SfxPlayer.PlayOneShot(_pullClip, transform.position);
            _puzzle?.RequestPull(_leverIndex);
        }
    }
}
