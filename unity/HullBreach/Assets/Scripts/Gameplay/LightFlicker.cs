using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// MVP_PLAN Phase 8.4 art pass. Makes a Light's intensity wobble
    /// using layered Perlin noise instead of a flat value -- the
    /// cheapest possible way to sell "failing emergency power on a
    /// derelict ship" instead of "clean, fully-functional lighting
    /// rig." Each instance gets its own noise offset (seeded from
    /// instance ID) so multiple flickering lights in the same room
    /// don't pulse in lockstep, which would read as a deliberate
    /// effect instead of failing hardware.
    ///
    /// Deliberately a plain MonoBehaviour, not NetworkBehaviour --
    /// this is pure local visual flavor with no gameplay effect, so
    /// there's no reason to spend Networked state or replication on
    /// it. Every client runs its own flicker independently; nobody
    /// needs to see the same exact flicker pattern as anyone else.
    /// </summary>
    public class LightFlicker : MonoBehaviour
    {
        [SerializeField] private Light _light;
        [SerializeField] private float _baseIntensity = 1.2f;
        [SerializeField] private float _flickerAmount = 0.5f;
        [SerializeField] private float _flickerSpeed = 2.5f;
        [Tooltip("Chance per second of a sharper dropout flicker, on top of the smooth wobble -- sells 'failing', not just 'ambient shimmer'.")]
        [SerializeField] private float _dropoutChancePerSecond = 0.15f;
        [SerializeField] private float _dropoutDurationSeconds = 0.08f;
        [Tooltip("Optional second light that dims with this one, e.g. the haze under a ceiling lamp.")]
        [SerializeField] private Light _follower;

        private float _followerBase;

        private float _noiseOffset;
        private float _dropoutTimer;

        private void Reset()
        {
            _light = GetComponent<Light>();
        }

        private void Awake()
        {
            if (_light == null)
            {
                _light = GetComponent<Light>();
            }

            _noiseOffset = GetInstanceID() * 0.137f; // arbitrary irrational-ish multiplier so adjacent instance IDs don't alias into similar phases.
            _baseIntensity = _light != null ? _light.intensity : _baseIntensity;
            _followerBase = _follower != null ? _follower.intensity : 0f;
        }

        private void Update()
        {
            if (_light == null)
            {
                return;
            }

            if (_dropoutTimer > 0f)
            {
                _dropoutTimer -= Time.deltaTime;
                Set(_baseIntensity * 0.1f);
                return;
            }

            if (Random.value < _dropoutChancePerSecond * Time.deltaTime)
            {
                _dropoutTimer = _dropoutDurationSeconds;
                return;
            }

            float noise = Mathf.PerlinNoise(_noiseOffset, Time.time * _flickerSpeed);
            Set(_baseIntensity + (noise - 0.5f) * 2f * _flickerAmount);
        }

        private void Set(float intensity)
        {
            _light.intensity = intensity;
            if (_follower != null && _baseIntensity > 0f)
            {
                _follower.intensity = _followerBase * intensity / _baseIntensity;
            }
        }
    }
}
