using HullBreach.Audio;
using UnityEngine;

namespace HullBreach.Player
{
    /// <summary>
    /// Footsteps for every player, on every client. Driven by how far
    /// the player's transform actually moved each frame rather than by
    /// input: proxies have no input on remote clients, but their
    /// NetworkTransform still moves them, so everyone hears everyone.
    /// Faster movement means longer strides and louder steps;
    /// crouch-walking is close to silent, sprinting carries. Local only
    /// (no networking) -- the movement is already replicated.
    /// </summary>
    public class PlayerFootsteps : MonoBehaviour
    {
        [SerializeField] private AudioClip[] _clips;
        [SerializeField] private float _crouchSpeed = 1.75f;
        [SerializeField] private float _sprintSpeed = 6f;
        [SerializeField] private float _crouchStride = 0.55f;
        [SerializeField] private float _sprintStride = 1.1f;
        [SerializeField] private float _crouchVolume = 0.15f;
        [SerializeField] private float _sprintVolume = 0.9f;
        [Tooltip("Above this many metres in one frame it's a teleport or respawn, not walking.")]
        [SerializeField] private float _teleportThreshold = 2f;

        private Vector3 _lastPosition;
        private float _distanceSinceStep;
        private int _lastClip = -1;

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _distanceSinceStep = 0f;
        }

        private void Update()
        {
            Vector3 position = transform.position;
            Vector3 delta = position - _lastPosition;
            _lastPosition = position;

            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            if (horizontal > _teleportThreshold || Time.deltaTime <= 0f || _clips == null || _clips.Length == 0)
            {
                _distanceSinceStep = 0f;
                return;
            }

            float speed = horizontal / Time.deltaTime;
            if (speed < 0.3f)
            {
                _distanceSinceStep = 0f; // standing still: the next step starts a fresh stride.
                return;
            }

            float t = Mathf.InverseLerp(_crouchSpeed, _sprintSpeed, speed);
            float stride = Mathf.Lerp(_crouchStride, _sprintStride, t);
            _distanceSinceStep += horizontal;
            if (_distanceSinceStep < stride)
            {
                return;
            }

            _distanceSinceStep -= stride;
            SfxPlayer.PlayOneShot(PickClip(), position, Mathf.Lerp(_crouchVolume, _sprintVolume, t),
                AudioCategory.Footsteps, pitchJitter: 0.07f, minDistance: 1f, maxDistance: Mathf.Lerp(6f, 18f, t));
        }

        /// <summary>A random clip, never the same one twice in a row.</summary>
        private AudioClip PickClip()
        {
            int index = Random.Range(0, _clips.Length);
            if (_clips.Length > 1 && index == _lastClip)
            {
                index = (index + 1) % _clips.Length;
            }

            _lastClip = index;
            return _clips[index];
        }
    }
}
