using UnityEngine;

namespace HullBreach.Comms
{
    /// <summary>
    /// MVP_PLAN Phase 3.3. Drives audible comms degradation from a
    /// 0-1 Clarity score: at Clarity=1 audio passes through untouched;
    /// as Clarity drops, it bitcrushes (reduces effective bit depth,
    /// a harsh digital "radio static" quantization) and injects noise,
    /// both scaling with (1 - Clarity). Chosen over driving an
    /// AudioMixerSnapshot blend (the plan's other option) because it
    /// needs no AudioMixer asset at all -- this is pure, fully-public
    /// Unity scripting API (OnAudioFilterRead), so the whole transform
    /// is unit-testable with synthetic sample data and no audio
    /// hardware, unlike anything that depends on a live AudioMixer.
    ///
    /// Lives on the same GameObject as Photon Voice's Speaker/AudioSource
    /// for a given remote player (Unity calls OnAudioFilterRead on every
    /// MonoBehaviour on the AudioSource's GameObject, not just Speaker
    /// itself) -- see VoiceClarityDriver for what actually sets Clarity
    /// frame to frame.
    /// </summary>
    public class VoiceDistortionFilter : MonoBehaviour
    {
        [SerializeField] private int _bitDepthAtZeroClarity = 4;
        [SerializeField] private float _noiseAmountAtZeroClarity = 0.35f;

        private System.Random _noiseRng = new();

        /// <summary>Current clarity, 0 (silent/garbled) to 1 (perfectly clear). Set every frame by VoiceClarityDriver.</summary>
        public float Clarity { get; set; } = 1f;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            Process(data, Clarity, _bitDepthAtZeroClarity, _noiseAmountAtZeroClarity, _noiseRng);
        }

        /// <summary>
        /// The actual DSP transform, pulled out of OnAudioFilterRead so
        /// it can be driven directly with synthetic data in a headless
        /// batchmode check -- Unity never calls OnAudioFilterRead
        /// outside a live audio pipeline, so this is the only way to
        /// verify the math without real audio hardware.
        /// </summary>
        public static void Process(float[] data, float clarity, int bitDepthAtZeroClarity, float noiseAmountAtZeroClarity, System.Random rng)
        {
            clarity = Mathf.Clamp01(clarity);

            if (clarity >= 1f)
            {
                return; // pass-through, byte-for-byte -- no distortion at full clarity.
            }

            float distortionAmount = 1f - clarity;

            // Bitcrush: interpolate the step size from "no quantization"
            // (clarity=1, already returned above) down to
            // _bitDepthAtZeroClarity steps at clarity=0.
            float bitDepth = Mathf.Lerp(32f, bitDepthAtZeroClarity, distortionAmount);
            float levels = Mathf.Pow(2f, bitDepth);
            float step = 2f / levels;

            float noiseAmount = noiseAmountAtZeroClarity * distortionAmount;

            for (int i = 0; i < data.Length; i++)
            {
                float sample = data[i];
                sample = Mathf.Round(sample / step) * step;
                sample += ((float)rng.NextDouble() * 2f - 1f) * noiseAmount;
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
        }
    }
}
