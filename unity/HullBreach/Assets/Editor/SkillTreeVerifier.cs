using System.IO;
using System.Linq;
using HullBreach.SkillTree;
using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 6 verification, no Play Mode needed. Runs against a throwaway
    /// save file so a real save is never touched. Covers the catalog, unlock rules,
    /// salvage payout, persistence across a reload, a corrupt save, and the 6.7
    /// checkpoint: unlocking a Signal node measurably changes the Phase 3 clarity
    /// numbers (clarity now holds past the old 8m clear radius).
    ///
    /// Batch: -executeMethod HullBreach.Editor.SkillTreeVerifier.Verify
    /// </summary>
    public static class SkillTreeVerifier
    {
        private static int _failures;

        [MenuItem("Tools/Hull Breach/Verify Skill Tree")]
        public static void Verify()
        {
            _failures = 0;
            string dir = Path.Combine(Path.GetTempPath(), "hb_skilltree_verify");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "save.json");
            foreach (string f in Directory.GetFiles(dir)) File.Delete(f);

            SaveData.PathOverride = path;
            SaveData.Reload();
            try
            {
                Run(path);
            }
            finally
            {
                SaveData.PathOverride = null;
                SaveData.Reload();
                Directory.Delete(dir, true);
            }

            if (_failures == 0)
            {
                Debug.Log("[SKILL TREE VERIFY] PASS");
            }
            else
            {
                Debug.LogError($"[SKILL TREE VERIFY] FAIL -- {_failures} check(s) failed");
            }
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(_failures == 0 ? 0 : 1);
            }
        }

        private static void Run(string path)
        {
            SkillTreeCatalog catalog = SkillTreeCatalog.Instance;
            Check("catalog has 7 nodes", catalog.Nodes.Count(n => n != null) == 7, $"{catalog.Nodes.Length}");
            Check("node ids unique", catalog.Nodes.Select(n => n.Id).Distinct().Count() == catalog.Nodes.Length);
            Check("4 Signal + 3 Scan", catalog.Nodes.Count(n => n.Branch == SkillBranch.Signal) == 4 && catalog.Nodes.Count(n => n.Branch == SkillBranch.Scan) == 3);
            Check("prerequisites are catalog nodes", catalog.Nodes.All(n => n.Prerequisites.All(p => p != null && catalog.Nodes.Contains(p))));

            SkillNode carrier = catalog.Find("sig_carrier");
            SkillNode shielding = catalog.Find("sig_shielding");
            SkillNode ghost = catalog.Find("sig_ghost_call");
            SkillNode rack = catalog.Find("sig_beacon_rack");
            SkillNode ping = catalog.Find("scan_ping");

            SaveData save = SaveData.Current;
            Check("fresh save is empty", save.Salvage == 0 && save.Unlocked.Count == 0);
            Check("broke: carrier too expensive", SkillUnlocks.StatusOf(carrier, save) == SkillNodeStatus.TooExpensive);
            Check("ghost call needs carrier", SkillUnlocks.StatusOf(ghost, save) == SkillNodeStatus.NeedsPrerequisite);
            Check("unlock fails with no salvage", !SkillUnlocks.TryUnlock(carrier));

            // 6.6 payout: base + per puzzle + clean sweep.
            Check("payout 0/3", SalvageAward.Compute(0, 3) == 40, $"{SalvageAward.Compute(0, 3)}");
            Check("payout 2/3", SalvageAward.Compute(2, 3) == 100, $"{SalvageAward.Compute(2, 3)}");
            Check("payout 3/3", SalvageAward.Compute(3, 3) == 160, $"{SalvageAward.Compute(3, 3)}");
            int granted = SalvageAward.Grant(3, 3);
            Check("grant adds to save", granted == 160 && SaveData.Current.Salvage == 160 && SaveData.Current.DivesCompleted == 1);
            Check("grant wrote the file", File.Exists(path));

            // Persistence: forget the cached copy and read it back.
            SaveData.Reload();
            Check("salvage survives reload", SaveData.Current.Salvage == 160, $"{SaveData.Current.Salvage}");

            // 6.7 checkpoint baseline, before any Signal node.
            Vector3 speaker = Vector3.zero;
            Vector3 at9m = new(9f, 0f, 0f);
            float before9 = SkillEffects.ListenerClarity(speaker, at9m, 0, false);
            float beforeZone = SkillEffects.ListenerClarity(speaker, new Vector3(2f, 0f, 0f), 1, false);
            Check("baseline: 9m is past the clear radius", before9 < 0.999f, $"{before9:F3}");

            Check("unlock carrier", SkillUnlocks.TryUnlock(carrier));
            Check("carrier cost spent", SaveData.Current.Salvage == 60, $"{SaveData.Current.Salvage}");
            Check("ghost call now unblocked but too expensive", SkillUnlocks.StatusOf(ghost, SaveData.Current) == SkillNodeStatus.TooExpensive);
            Check("can't buy the same node twice", !SkillUnlocks.TryUnlock(carrier));

            float after9 = SkillEffects.ListenerClarity(speaker, at9m, 0, false);
            Check("6.7: Boosted Carrier holds full clarity at 9m", after9 >= 0.999f, $"before {before9:F3}, after {after9:F3}");
            float after20 = SkillEffects.ListenerClarity(speaker, new Vector3(20f, 0f, 0f), 0, false);
            Check("6.7: 20m no longer silent", after20 > 0.1f, $"{after20:F3}");

            SaveData.Reload();
            Check("unlock survives reload", SaveData.Current.IsUnlocked("sig_carrier") && SaveData.Current.Salvage == 60);

            // Shielding halves the interference penalty.
            SalvageAward.Grant(3, 3);
            Check("unlock shielding", SkillUnlocks.TryUnlock(shielding));
            float afterZone = SkillEffects.ListenerClarity(speaker, new Vector3(2f, 0f, 0f), 1, false);
            Check("shielding halves interference", Mathf.Abs(beforeZone - 0.7f) < 0.001f && Mathf.Abs(afterZone - 0.85f) < 0.001f,
                $"before {beforeZone:F3}, after {afterZone:F3}");

            Check("no extra beacons yet", SkillEffects.ExtraBeacons == 0);
            SalvageAward.Grant(3, 3);
            Check("unlock beacon rack", SkillUnlocks.TryUnlock(rack));
            Check("beacon rack adds one", SkillEffects.ExtraBeacons == 1);
            Check("ping not owned", !SkillEffects.Has(SkillEffect.ThreatPing));
            SalvageAward.Grant(3, 3);
            Check("unlock ping", SkillUnlocks.TryUnlock(ping) && SkillEffects.Has(SkillEffect.ThreatPing) && Mathf.Approximately(SkillEffects.Total(SkillEffect.ThreatPing), 3f));

            // A mangled file loads as a fresh save and is kept aside, not deleted.
            File.WriteAllText(path, "{ this is not json");
            SaveData.Reload();
            Check("corrupt save loads fresh", SaveData.Current.Salvage == 0 && SaveData.Current.Unlocked.Count == 0);
            Check("corrupt save kept as .bad", File.Exists(path + ".bad"));
        }

        private static void Check(string label, bool ok, string detail = "")
        {
            if (ok)
            {
                Debug.Log($"[SKILL TREE VERIFY] ok   {label} {detail}");
            }
            else
            {
                _failures++;
                Debug.LogError($"[SKILL TREE VERIFY] FAIL {label} {detail}");
            }
        }
    }
}
