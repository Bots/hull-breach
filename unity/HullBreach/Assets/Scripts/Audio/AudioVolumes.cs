using System;
using UnityEngine;

namespace HullBreach.Audio
{
    /// <summary>What kind of sound something is, for per-group volume.</summary>
    public enum AudioCategory
    {
        Sfx,
        Ambience,
        Footsteps,
    }

    /// <summary>
    /// Volume groups: a master level plus one level per
    /// <see cref="AudioCategory"/>, saved in PlayerPrefs. Done in code
    /// rather than with an AudioMixer asset because Unity has no public
    /// API to create or edit mixers from an Editor script, and every
    /// other piece of this project is built by scaffolders. Voice chat
    /// isn't routed through here: Photon Voice and VoiceDistortionFilter
    /// own that path. A settings menu (MVP_PLAN 8.2) only has to call
    /// <see cref="Set"/>; anything playing picks up the change through
    /// <see cref="Changed"/>.
    /// </summary>
    public static class AudioVolumes
    {
        private const string MasterKey = "audio.volume.master";

        /// <summary>Raised after any level changes.</summary>
        public static event Action Changed;

        public static float Master
        {
            get => PlayerPrefs.GetFloat(MasterKey, 1f);
            set
            {
                PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value));
                Changed?.Invoke();
            }
        }

        /// <summary>The level for one group on its own, 0-1.</summary>
        public static float GetGroup(AudioCategory category) => PlayerPrefs.GetFloat(Key(category), 1f);

        public static void Set(AudioCategory category, float volume)
        {
            PlayerPrefs.SetFloat(Key(category), Mathf.Clamp01(volume));
            Changed?.Invoke();
        }

        /// <summary>The multiplier to apply to a sound in this group: master times group.</summary>
        public static float Get(AudioCategory category) => Master * GetGroup(category);

        private static string Key(AudioCategory category) => "audio.volume." + category.ToString().ToLowerInvariant();
    }
}
