using HullBreach.Comms;
using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 3.2/3.6/3.7 verification. ClarityCalculator is
    /// pure math with no engine dependencies beyond Vector3, so this
    /// doesn't need Play Mode/a scene at all -- just run it and read
    /// the result.
    ///
    /// (Originally attempted as a proper Unity Test Runner EditMode
    /// suite instead of this -- reverted: making a test asmdef see
    /// Assets/Scripts/ types requires wrapping the whole runtime script
    /// folder in its own assembly definition too, which would also
    /// require redoing every Assets/Editor/ scaffolder/smoke-test's
    /// references to match. Too much structural risk to the 4 already-
    /// working smoke tests for the sake of one pure-math class. This
    /// plain batchmode check gets the same correctness confidence using
    /// the pattern already proven safe everywhere else in this repo.)
    /// </summary>
    public static class ClarityCalculatorVerifier
    {
        private const float ClearR = 8f;
        private const float SilentR = 20f;
        private const float ZonePenalty = 0.3f;

        [MenuItem("Tools/Hull Breach/Verify ClarityCalculator")]
        public static void Verify()
        {
            int failures = 0;

            failures += Check("Within clear radius -> full clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(5f, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                1f);

            failures += Check("Exactly at clear radius -> full clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(ClearR, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                1f);

            failures += Check("Beyond silent radius -> zero clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(SilentR + 10f, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0f);

            failures += Check("Exactly at silent radius -> zero clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(SilentR, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0f);

            float midpoint = ClearR + (SilentR - ClearR) / 2f;
            failures += Check("Midway between radii -> half clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(midpoint, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0.5f);

            failures += Check("1/4 of the way -> 0.75 clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(11f, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0.75f);

            failures += Check("3/4 of the way -> 0.25 clarity",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(17f, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0.25f);

            failures += Check("One interference zone at clear range -> 1 - penalty",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(1f, 0f, 0f), 1, false, ClearR, SilentR, ZonePenalty),
                1f - ZonePenalty);

            failures += Check("Two interference zones stack additively",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(1f, 0f, 0f), 2, false, ClearR, SilentR, ZonePenalty),
                1f - 2 * ZonePenalty);

            failures += Check("Interference penalty never goes below zero (4 zones)",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(1f, 0f, 0f), 4, false, ClearR, SilentR, ZonePenalty),
                0f);

            failures += Check("Zone penalty applies on top of distance falloff, not instead of",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(midpoint, 0f, 0f), 1, false, ClearR, SilentR, ZonePenalty),
                0.5f - ZonePenalty);

            Vector3 samePos = new(3f, 1f, -2f);
            failures += Check("Speaker and listener at same position -> full clarity",
                ClarityCalculator.GetClarity(samePos, samePos, 0, false, ClearR, SilentR, ZonePenalty),
                1f);

            failures += Check("Distance computed in full 3D, not just horizontal plane",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(0f, SilentR + 5f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0f);

            // Phase 3.6 (relay beacon override) cases.
            failures += Check("Override forces full clarity even far beyond silent radius",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(SilentR + 50f, 0f, 0f), 0, true, ClearR, SilentR, ZonePenalty),
                1f);

            failures += Check("Override wins even with interference zones also active",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(SilentR + 50f, 0f, 0f), 4, true, ClearR, SilentR, ZonePenalty),
                1f);

            failures += Check("No override + no zones at silent range stays zero (sanity against the override cases above)",
                ClarityCalculator.GetClarity(Vector3.zero, new Vector3(SilentR + 50f, 0f, 0f), 0, false, ClearR, SilentR, ZonePenalty),
                0f);

            failures += CheckExact("Default clear radius matches Phase 3.1 design doc (8)",
                ClarityCalculator.DefaultClearRadius, 8f);
            failures += CheckExact("Default silent radius matches Phase 3.1 design doc (20)",
                ClarityCalculator.DefaultSilentRadius, 20f);
            failures += CheckExact("Default zone penalty matches Phase 3.1 design doc (0.3)",
                ClarityCalculator.DefaultZonePenalty, 0.3f);

            if (failures == 0)
            {
                Debug.Log("[CLARITY CALCULATOR VERIFY] PASS -- all 18 checks passed.");
            }
            else
            {
                Debug.LogError($"[CLARITY CALCULATOR VERIFY] FAIL -- {failures} check(s) failed, see above.");
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(failures == 0 ? 0 : 1);
            }
        }

        private static int Check(string label, float actual, float expected, float tolerance = 1e-4f)
        {
            if (Mathf.Abs(actual - expected) > tolerance)
            {
                Debug.LogError($"[CLARITY CALCULATOR VERIFY] FAIL: {label} -- expected {expected}, got {actual}");
                return 1;
            }

            Debug.Log($"[CLARITY CALCULATOR VERIFY] ok: {label}");
            return 0;
        }

        private static int CheckExact(string label, float actual, float expected) => Check(label, actual, expected, 1e-6f);
    }
}
