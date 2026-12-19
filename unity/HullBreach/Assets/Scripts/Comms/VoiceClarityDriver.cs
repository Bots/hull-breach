using HullBreach.Player;
using UnityEngine;

namespace HullBreach.Comms
{
    /// <summary>
    /// MVP_PLAN Phase 3.4. Lives on the same GameObject as a remote
    /// player's Photon Voice Speaker (a child of that player's own
    /// NetworkObject, per VoiceNetworkObject.SetupSpeaker() -- it checks
    /// children for an existing Speaker before falling back to
    /// instantiating SpeakerPrefab, so this component's GameObject IS
    /// the remote player). Every frame, computes clarity between the
    /// LOCAL listener (PlayerController.Local) and this remote speaker
    /// (its own transform, i.e. the remote player's position) through
    /// ClarityCalculator, and feeds the result to the sibling
    /// VoiceDistortionFilter.
    ///
    /// Deliberately a plain MonoBehaviour, not a NetworkBehaviour --
    /// Speaker/VoiceDistortionFilter aren't networked state, they're a
    /// purely local rendering concern (every client computes its own
    /// clarity toward every remote speaker independently, exactly like
    /// Unity's own 3D audio spatialization already does under the hood).
    /// </summary>
    [RequireComponent(typeof(VoiceDistortionFilter))]
    public class VoiceClarityDriver : MonoBehaviour
    {
        private VoiceDistortionFilter _filter;
        private PlayerSkills _speakerSkills;

        // MVP_PLAN Phase 8.4: lets DiveHud show a single "comms are bad
        // right now" icon without re-deriving distance/zone math itself
        // -- it just asks "what's the worst clarity among everyone
        // currently being tracked." Plain static HashSet, same
        // local-only reasoning as the class doc comment above: every
        // client already computes its own clarity per remote speaker,
        // so this registry is naturally per-client too, no networking
        // involved.
        private static readonly System.Collections.Generic.HashSet<VoiceClarityDriver> ActiveDrivers = new();

        public static float GetWorstClarity()
        {
            float worst = 1f;
            foreach (VoiceClarityDriver driver in ActiveDrivers)
            {
                if (driver._filter != null && driver._filter.Clarity < worst)
                {
                    worst = driver._filter.Clarity;
                }
            }
            return worst;
        }

        private void Awake()
        {
            _filter = GetComponent<VoiceDistortionFilter>();
            _speakerSkills = GetComponentInParent<PlayerSkills>();
        }

        private void OnEnable()
        {
            ActiveDrivers.Add(this);
        }

        private void OnDisable()
        {
            ActiveDrivers.Remove(this);
        }

        private void Update()
        {
            if (PlayerController.Local == null)
            {
                return;
            }

            // This component's own transform IS the remote speaker's
            // position -- it lives as a child of the remote player's
            // NetworkObject, so transform.position already tracks it
            // via normal Transform parenting, no lookup needed.
            Vector3 listenerPos = PlayerController.Local.transform.position;
            Vector3 speakerPos = transform.position;

            // Phase 6.4: the speaker's ghost call punches through everything.
            // Otherwise the LISTENER's own Signal nodes stretch the range and
            // soften interference -- it's their headset doing the hearing.
            if (_speakerSkills != null && _speakerSkills.GhostCallActive)
            {
                _filter.Clarity = 1f;
                return;
            }

            GameObject listener = PlayerController.Local.gameObject;
            _filter.Clarity = HullBreach.SkillTree.SkillEffects.ListenerClarity(speakerPos, listenerPos,
                InterferenceZone.ActiveZoneCountFor(listener), ClarityOverrideZone.IsOverridden(listener));
        }
    }
}
