using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 8.3. AlarmBus is a static C# event with no
    /// MonoBehaviour owner of its own (see AlarmBus.cs doc comment) --
    /// this is the thing that actually subscribes and plays the alert
    /// stinger locally on whichever client has one placed in the
    /// scene. One instance lives in the scaffolded ShipLayout root.
    /// Deliberately NOT networked: every client's own AlarmBus.Alerted
    /// fires locally when ITS copy of the raising puzzle's OnFail runs
    /// Render()-side logic... actually AlarmBus.RaiseAlert is called
    /// directly from OnFail(), which is authority-gated, so today this
    /// only fires on the state-authority peer's listener. Documented
    /// here as a known gap (same honest-limitation pattern as the rest
    /// of this project) rather than silently assumed to work for
    /// everyone -- a real fix needs AlarmBus to be raised from each
    /// puzzle's Render() diff (like the solve/fail SFX above) instead
    /// of from OnFail() directly, which is a slightly bigger refactor
    /// than this pass's audio-wiring scope.
    /// </summary>
    public class AlarmSfxListener : MonoBehaviour
    {
        [SerializeField] private AudioClip _alarmClip;

        private void OnEnable()
        {
            AlarmBus.Alerted += OnAlert;
        }

        private void OnDisable()
        {
            AlarmBus.Alerted -= OnAlert;
        }

        private void OnAlert(float amount, Vector3 sourcePosition)
        {
            // A ship alarm should carry well past the room it went off in (that's the point of it),
            // so it gets a much longer range than ordinary one-shots.
            HullBreach.Audio.SfxPlayer.PlayOneShot(_alarmClip, sourcePosition, minDistance: 4f, maxDistance: 60f);
        }
    }
}
