using UnityEngine;

namespace HullBreach.Audio
{
    /// <summary>
    /// A looping ambience emitter (vent hiss, server hum, the ship's
    /// background hum). Starts at a random point in its clip so two
    /// emitters of the same sound don't play in lockstep, and follows
    /// the Ambience volume group. Local only, no networking: every
    /// client hears its own copy, and nobody needs them in sync.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class AmbientLoop : MonoBehaviour
    {
        [SerializeField] private AudioSource _source;
        [SerializeField, Range(0f, 1f)] private float _baseVolume = 0.5f;

        private void Reset()
        {
            _source = GetComponent<AudioSource>();
        }

        private void Awake()
        {
            if (_source == null)
            {
                _source = GetComponent<AudioSource>();
            }

            _source.loop = true;
            _source.playOnAwake = false;
        }

        private void OnEnable()
        {
            AudioVolumes.Changed += ApplyVolume;
            ApplyVolume();
            if (_source.clip != null)
            {
                _source.time = Random.Range(0f, _source.clip.length);
                _source.Play();
            }
        }

        private void OnDisable()
        {
            AudioVolumes.Changed -= ApplyVolume;
        }

        private void ApplyVolume()
        {
            _source.volume = _baseVolume * AudioVolumes.Get(AudioCategory.Ambience);
        }
    }
}
