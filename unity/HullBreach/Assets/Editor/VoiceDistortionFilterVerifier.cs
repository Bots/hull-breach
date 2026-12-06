using HullBreach.Comms;
using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 3.3. VoiceDistortionFilter.Process is pure
    /// float-buffer math pulled out of OnAudioFilterRead specifically so
    /// it can be driven with synthetic sample data here -- Unity never
    /// invokes OnAudioFilterRead outside a live audio pipeline, so this
    /// is the only way to verify the DSP transform without a real
    /// microphone/speakers. It does NOT prove the effect sounds good or
    /// legible to a human ear -- that's still Phase 3.7's checkpoint.
    /// </summary>
    public static class VoiceDistortionFilterVerifier
    {
        [MenuItem("Tools/Hull Breach/Verify VoiceDistortionFilter")]
        public static void Verify()
        {
            int failures = 0;

            failures += CheckPassThrough();
            failures += CheckClampedToValidRange();
            failures += CheckDistortionIncreasesAsClarityDrops();
            failures += CheckZeroClarityActuallyChangesSignal();
            failures += CheckDeterministicGivenSameSeed();

            if (failures == 0)
            {
                Debug.Log("[VOICE DISTORTION FILTER VERIFY] PASS -- all 5 checks passed.");
            }
            else
            {
                Debug.LogError($"[VOICE DISTORTION FILTER VERIFY] FAIL -- {failures} check(s) failed, see above.");
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(failures == 0 ? 0 : 1);
            }
        }

        private static float[] MakeTestSignal()
        {
            // A simple sine-ish ramp covering the full [-1, 1] range,
            // not just near zero -- distortion/clamping bugs often only
            // show up near the extremes.
            float[] data = new float[256];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Sin(i * 0.1f);
            }
            return data;
        }

        private static int CheckPassThrough()
        {
            float[] data = MakeTestSignal();
            float[] original = (float[])data.Clone();

            VoiceDistortionFilter.Process(data, 1f, 4, 0.35f, new System.Random(1));

            for (int i = 0; i < data.Length; i++)
            {
                if (!Mathf.Approximately(data[i], original[i]))
                {
                    Debug.LogError($"[VOICE DISTORTION FILTER VERIFY] FAIL: Clarity=1 should pass audio through unchanged, sample {i} changed from {original[i]} to {data[i]}");
                    return 1;
                }
            }

            Debug.Log("[VOICE DISTORTION FILTER VERIFY] ok: Clarity=1 is a byte-for-byte pass-through");
            return 0;
        }

        private static int CheckClampedToValidRange()
        {
            float[] data = new float[64];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = 1f; // worst case for clamping: already at the ceiling before noise is added.
            }

            VoiceDistortionFilter.Process(data, 0f, 4, 0.9f, new System.Random(2)); // deliberately extreme noise amount

            foreach (float sample in data)
            {
                if (sample < -1f || sample > 1f)
                {
                    Debug.LogError($"[VOICE DISTORTION FILTER VERIFY] FAIL: sample {sample} escaped the valid [-1, 1] audio range");
                    return 1;
                }
            }

            Debug.Log("[VOICE DISTORTION FILTER VERIFY] ok: output always clamped to [-1, 1] even at extreme settings");
            return 0;
        }

        private static int CheckDistortionIncreasesAsClarityDrops()
        {
            float[] highClarity = MakeTestSignal();
            float[] lowClarity = MakeTestSignal();
            float[] original = MakeTestSignal();

            VoiceDistortionFilter.Process(highClarity, 0.9f, 4, 0.35f, new System.Random(3));
            VoiceDistortionFilter.Process(lowClarity, 0.1f, 4, 0.35f, new System.Random(3));

            float highClarityError = MeanAbsoluteDifference(highClarity, original);
            float lowClarityError = MeanAbsoluteDifference(lowClarity, original);

            if (lowClarityError <= highClarityError)
            {
                Debug.LogError($"[VOICE DISTORTION FILTER VERIFY] FAIL: low clarity (0.1) should distort MORE than high clarity (0.9) -- got {lowClarityError} vs {highClarityError}");
                return 1;
            }

            Debug.Log($"[VOICE DISTORTION FILTER VERIFY] ok: distortion scales with (1 - clarity) ({highClarityError:F4} at 0.9 clarity < {lowClarityError:F4} at 0.1 clarity)");
            return 0;
        }

        private static int CheckZeroClarityActuallyChangesSignal()
        {
            float[] data = MakeTestSignal();
            float[] original = (float[])data.Clone();

            VoiceDistortionFilter.Process(data, 0f, 4, 0.35f, new System.Random(4));

            if (MeanAbsoluteDifference(data, original) < 1e-4f)
            {
                Debug.LogError("[VOICE DISTORTION FILTER VERIFY] FAIL: Clarity=0 produced a signal indistinguishable from the original -- the whole point of this component is that silence/garbling is audible");
                return 1;
            }

            Debug.Log("[VOICE DISTORTION FILTER VERIFY] ok: Clarity=0 measurably changes the signal");
            return 0;
        }

        private static int CheckDeterministicGivenSameSeed()
        {
            float[] a = MakeTestSignal();
            float[] b = MakeTestSignal();

            VoiceDistortionFilter.Process(a, 0.5f, 4, 0.35f, new System.Random(42));
            VoiceDistortionFilter.Process(b, 0.5f, 4, 0.35f, new System.Random(42));

            for (int i = 0; i < a.Length; i++)
            {
                if (!Mathf.Approximately(a[i], b[i]))
                {
                    Debug.LogError($"[VOICE DISTORTION FILTER VERIFY] FAIL: same seed should give identical output, sample {i} differed ({a[i]} vs {b[i]})");
                    return 1;
                }
            }

            Debug.Log("[VOICE DISTORTION FILTER VERIFY] ok: deterministic given the same RNG seed (this check's confidence, not a game requirement -- the real component uses one persistent RNG, not a reseeded one per call)");
            return 0;
        }

        private static float MeanAbsoluteDifference(float[] a, float[] b)
        {
            float sum = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                sum += Mathf.Abs(a[i] - b[i]);
            }
            return sum / a.Length;
        }
    }
}
