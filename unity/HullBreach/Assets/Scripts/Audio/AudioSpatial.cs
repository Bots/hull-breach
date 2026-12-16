using UnityEngine;

namespace HullBreach.Audio
{
    /// <summary>
    /// One shared 3D falloff for every positional sound in the ship.
    /// Unity's Logarithmic rolloff never reaches silence (it stops
    /// attenuating at maxDistance, still audible), and Linear sounds
    /// unnatural up close, so this is a custom curve: full volume
    /// inside minDistance, a log-like drop, and true silence at
    /// maxDistance. That silence matters here -- the game is about
    /// what you can and can't hear from other sections. Doppler is off:
    /// nothing moves fast enough for it to help, and it warps
    /// footsteps.
    /// </summary>
    public static class AudioSpatial
    {
        public static void Configure(AudioSource source, float minDistance, float maxDistance)
        {
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.spread = 0f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;

            // The curve's x is distance as a fraction of maxDistance.
            float knee = Mathf.Clamp01(minDistance / maxDistance);
            var curve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(knee, 1f),
                new Keyframe(Mathf.Lerp(knee, 1f, 0.25f), 0.4f),
                new Keyframe(Mathf.Lerp(knee, 1f, 0.55f), 0.13f),
                new Keyframe(1f, 0f));
            for (int i = 1; i < curve.length - 1; i++)
            {
                curve.SmoothTangents(i, 0f);
            }

            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
        }
    }
}
