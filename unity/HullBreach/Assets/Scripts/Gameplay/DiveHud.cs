using HullBreach.Comms;
using UnityEngine;
using UnityEngine.UI;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 8.4. Minimal corner HUD: two icons, not a full
    /// UI pass. Deliberately leaves the third generated icon
    /// (icon_pressure_plate) unused -- DeadMansSwitchPuzzle already has
    /// its own proximity OnGUI readout (state, plates held, release
    /// sync window) when a player is near it, and a HUD icon duplicating
    /// that exact info would be redundant, not an improvement.
    ///
    /// KNOWN GAP, stated plainly: the alarm icon flash is driven by
    /// AlarmBus.Alerted, which only fires on the state-authority peer
    /// (see AlarmSfxListener's own doc comment for the same gap on the
    /// audio side -- OnFail() that raises it is authority-gated). So
    /// today this icon only flashes for whichever client happens to be
    /// state authority, not every client. Same fix needed for both:
    /// re-plumb through a Render()-diffed networked value instead of
    /// the raw event, not done here to keep this pass scoped to "get
    /// icons on screen using the signal that already exists."
    /// </summary>
    public class DiveHud : MonoBehaviour
    {
        [SerializeField] private RawImage _alarmIcon;
        [SerializeField] private RawImage _commsIcon;
        [SerializeField] private float _alarmFlashSeconds = 1.5f;

        private float _alarmFlashTimer;

        private void OnEnable()
        {
            AlarmBus.Alerted += HandleAlert;
        }

        private void OnDisable()
        {
            AlarmBus.Alerted -= HandleAlert;
        }

        private void HandleAlert(float severity, Vector3 position)
        {
            _alarmFlashTimer = _alarmFlashSeconds;
        }

        private void Update()
        {
            if (_alarmIcon != null)
            {
                _alarmFlashTimer = Mathf.Max(0f, _alarmFlashTimer - Time.deltaTime);
                // Fast pulse while flashing, fully transparent at rest -- an idle alarm icon
                // sitting at constant low alpha reads as "always slightly wrong," not "off."
                float alpha = _alarmFlashTimer > 0f
                    ? 0.5f + 0.5f * Mathf.Sin(Time.time * 18f)
                    : 0f;
                SetAlpha(_alarmIcon, alpha);
            }

            if (_commsIcon != null)
            {
                float worstClarity = VoiceClarityDriver.GetWorstClarity();
                SetAlpha(_commsIcon, 1f - worstClarity); // fully invisible at perfect clarity, fully opaque at zero clarity.
            }
        }

        private static void SetAlpha(RawImage image, float alpha)
        {
            Color c = image.color;
            c.a = alpha;
            image.color = c;
        }
    }
}
