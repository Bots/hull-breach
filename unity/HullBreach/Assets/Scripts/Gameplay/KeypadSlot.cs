using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.3. One digit of the CipherLockPuzzle keypad.
    /// Plain MonoBehaviour, same reasoning as VentLever: no state of
    /// its own worth replicating, just forwards "cycle this slot" up
    /// to the puzzle. Each interact cycles the slot's value by 1 (mod
    /// GlyphValueCount) rather than opening a sub-menu -- keeps this a
    /// single "E to interact" prop like everything else in the MVP.
    /// </summary>
    public class KeypadSlot : MonoBehaviour, IInteractable
    {
        [SerializeField] private int _slotIndex;
        [SerializeField] private TextMesh _label;
        [SerializeField] private AudioClip _cycleClip;

        private CipherLockPuzzle _puzzle;
        private int _lastRenderedValue = -1;

        private void Awake()
        {
            _puzzle = GetComponentInParent<CipherLockPuzzle>();
        }

        private void Update()
        {
            if (_puzzle == null)
            {
                return;
            }

            int value = _puzzle.GetAttemptSlot(_slotIndex);
            if (value != _lastRenderedValue)
            {
                _lastRenderedValue = value;
                if (_label != null)
                {
                    _label.text = value.ToString();
                }
            }
        }

        public string GetInteractPrompt() => $"Cycle Glyph {_slotIndex + 1}";

        public bool CanInteract() => _puzzle != null && _puzzle.State != PuzzleState.Solved;

        public void Interact(PlayerInteractor interactor)
        {
            if (_puzzle == null)
            {
                return;
            }

            HullBreach.Audio.SfxPlayer.PlayOneShot(_cycleClip, transform.position);
            int next = (_puzzle.GetAttemptSlot(_slotIndex) + 1) % CipherLockPuzzle.GlyphValueCount;
            _puzzle.RequestSetSlot(_slotIndex, next);
        }
    }
}
