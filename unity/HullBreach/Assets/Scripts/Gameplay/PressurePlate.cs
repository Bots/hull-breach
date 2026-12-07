using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 4.4. One of the DeadMansSwitchPuzzle's plates.
    /// Plain MonoBehaviour trigger volume, same "forwards to the
    /// networked puzzle authority" pattern as VentLever/KeypadSlot --
    /// filters on PlayerController so non-player colliders (props,
    /// other triggers) can't arm/release the switch.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PressurePlate : MonoBehaviour
    {
        [SerializeField] private int _plateIndex;
        [SerializeField] private AudioClip _stepClip;

        private DeadMansSwitchPuzzle _puzzle;

        private void Awake()
        {
            _puzzle = GetComponentInParent<DeadMansSwitchPuzzle>();
        }

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_puzzle != null && other.GetComponentInParent<HullBreach.Player.PlayerController>() != null)
            {
                HullBreach.Audio.SfxPlayer.PlayOneShot(_stepClip, transform.position);
                _puzzle.RequestSetPlateOccupied(_plateIndex, true);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (_puzzle != null && other.GetComponentInParent<HullBreach.Player.PlayerController>() != null)
            {
                _puzzle.RequestSetPlateOccupied(_plateIndex, false);
            }
        }
    }
}
