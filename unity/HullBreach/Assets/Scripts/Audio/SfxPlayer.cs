using System.Collections.Generic;
using UnityEngine;

namespace HullBreach.Audio
{
    /// <summary>
    /// One-shot positional SFX from a small pool of AudioSources.
    /// Replaces AudioSource.PlayClipAtPoint, which made a new
    /// GameObject per sound and used Unity's default 500m logarithmic
    /// falloff, so every click in the ship was audible from every
    /// other section. Sounds now use <see cref="AudioSpatial"/>'s
    /// curve and their group's volume from <see cref="AudioVolumes"/>.
    ///
    /// Anything that needs EVERY client to hear a sound (door open/
    /// close, puzzle solve/fail) should trigger this from a
    /// NetworkBehaviour's Render() watching Networked state, not from
    /// inside an RPC or an authority-gated method -- RPCs/OnSolve/
    /// OnFail only execute on the state-authority peer, so audio
    /// triggered there would only ever play for that one peer. Local-
    /// feedback-only sounds (interact clicks) are fine to call directly
    /// from wherever the interaction happens.
    /// </summary>
    public static class SfxPlayer
    {
        /// <summary>Default audible range for one-shots: about one room plus its doorway.</summary>
        public const float DefaultMaxDistance = 24f;

        private const int PoolSize = 24;
        private static readonly List<AudioSource> Pool = new();
        private static int _nextSteal;

        public static void PlayOneShot(AudioClip clip, Vector3 position, float volume = 1f,
            AudioCategory category = AudioCategory.Sfx, float pitchJitter = 0f,
            float minDistance = 1.5f, float maxDistance = DefaultMaxDistance)
        {
            if (clip == null)
            {
                return;
            }

            float finalVolume = volume * AudioVolumes.Get(category);
            if (!Application.isPlaying)
            {
                AudioSource.PlayClipAtPoint(clip, position, finalVolume); // edit-mode previews: no pool outside Play Mode.
                return;
            }

            AudioSource source = Acquire();
            source.transform.position = position;
            AudioSpatial.Configure(source, minDistance, maxDistance);
            source.clip = clip;
            source.volume = finalVolume;
            source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            source.Play();
        }

        private static AudioSource Acquire()
        {
            Pool.RemoveAll(s => s == null); // pool root is DontDestroyOnLoad, but survive it being destroyed anyway.

            foreach (AudioSource source in Pool)
            {
                if (!source.isPlaying)
                {
                    return source;
                }
            }

            if (Pool.Count < PoolSize)
            {
                GameObject root = Pool.Count > 0 ? Pool[0].transform.parent.gameObject : CreateRoot();
                GameObject go = new($"Sfx_{Pool.Count}");
                go.transform.SetParent(root.transform, false);
                AudioSource created = go.AddComponent<AudioSource>();
                created.playOnAwake = false;
                Pool.Add(created);
                return created;
            }

            // Every source busy: cut off the one started longest ago (round-robin approximates that).
            AudioSource stolen = Pool[_nextSteal];
            _nextSteal = (_nextSteal + 1) % Pool.Count;
            stolen.Stop();
            return stolen;
        }

        private static GameObject CreateRoot()
        {
            GameObject root = new("SfxPool");
            Object.DontDestroyOnLoad(root);
            return root;
        }
    }
}
