using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.3. Submits the current keypad attempt against
    /// the CipherLockPuzzle's target. Separate prop from KeypadSlot so
    /// "set all slots, then commit" reads physically (walk to a
    /// different button to confirm), matching the plan's "set the
    /// keypad and confirm" framing.
    /// </summary>
    public class KeypadConfirmButton : MonoBehaviour, IInteractable
    {
        private CipherLockPuzzle _puzzle;

        private void Awake()
        {
            _puzzle = GetComponentInParent<CipherLockPuzzle>();
        }

        public string GetInteractPrompt() => "Confirm Keypad";

        public bool CanInteract() => _puzzle != null && _puzzle.State != PuzzleState.Solved;

        public void Interact(PlayerInteractor interactor) => _puzzle?.RequestSubmit();
    }
}
