using System.Linq;

namespace HullBreach.SkillTree
{
    public enum SkillNodeStatus
    {
        Unlocked,
        Available,
        TooExpensive,
        NeedsPrerequisite,
    }

    /// <summary>Unlock rules and spending. No Unity UI in here, so the verifier can drive it directly.</summary>
    public static class SkillUnlocks
    {
        public static SkillNodeStatus StatusOf(SkillNode node, SaveData save)
        {
            if (save.IsUnlocked(node.Id))
            {
                return SkillNodeStatus.Unlocked;
            }
            if (node.Prerequisites != null && node.Prerequisites.Any(p => p != null && !save.IsUnlocked(p.Id)))
            {
                return SkillNodeStatus.NeedsPrerequisite;
            }
            return save.Salvage >= node.Cost ? SkillNodeStatus.Available : SkillNodeStatus.TooExpensive;
        }

        /// <summary>Spends salvage and unlocks the node if it's available. Writes the save on success.</summary>
        public static bool TryUnlock(SkillNode node)
        {
            SaveData save = SaveData.Current;
            if (node == null || StatusOf(node, save) != SkillNodeStatus.Available)
            {
                return false;
            }

            save.Salvage -= node.Cost;
            save.Unlocked.Add(node.Id);
            SaveData.Save();
            return true;
        }
    }

    /// <summary>
    /// MVP_PLAN Phase 6.4/6.5. The one place gameplay code asks "what has this
    /// player unlocked". Reads the local save, so in Shared mode each player's
    /// own unlocks shape their own headset, scans and loadout.
    /// </summary>
    public static class SkillEffects
    {
        /// <summary>Sum of Magnitude over unlocked nodes with this effect (0 when none).</summary>
        public static float Total(SkillEffect effect)
        {
            SaveData save = SaveData.Current;
            float total = 0f;
            foreach (SkillNode node in SkillTreeCatalog.Instance.Nodes)
            {
                if (node != null && node.Effect == effect && save.IsUnlocked(node.Id))
                {
                    total += node.Magnitude;
                }
            }
            return total;
        }

        public static bool Has(SkillEffect effect)
        {
            SaveData save = SaveData.Current;
            foreach (SkillNode node in SkillTreeCatalog.Instance.Nodes)
            {
                if (node != null && node.Effect == effect && save.IsUnlocked(node.Id))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Scales ClarityCalculator's clear and silent radii for the local listener.</summary>
        public static float ClarityRangeMultiplier => 1f + Total(SkillEffect.ClarityRange);

        /// <summary>Scales the per-zone interference penalty for the local listener.</summary>
        public static float InterferencePenaltyMultiplier => UnityEngine.Mathf.Clamp01(1f - Total(SkillEffect.InterferenceResist));

        public static int ExtraBeacons => UnityEngine.Mathf.RoundToInt(Total(SkillEffect.BeaconSlot));

        /// <summary>
        /// Phase 3's clarity formula as heard through the local player's headset:
        /// ClarityCalculator with the Signal nodes' range and shielding applied.
        /// </summary>
        public static float ListenerClarity(UnityEngine.Vector3 speakerPos, UnityEngine.Vector3 listenerPos, int listenerZoneCount, bool listenerOverridden)
        {
            float range = ClarityRangeMultiplier;
            return HullBreach.Comms.ClarityCalculator.GetClarity(speakerPos, listenerPos, listenerZoneCount, listenerOverridden,
                HullBreach.Comms.ClarityCalculator.DefaultClearRadius * range,
                HullBreach.Comms.ClarityCalculator.DefaultSilentRadius * range,
                HullBreach.Comms.ClarityCalculator.DefaultZonePenalty * InterferencePenaltyMultiplier);
        }
    }

    /// <summary>MVP_PLAN Phase 6.6. Salvage paid out on a successful extraction, scaled by puzzles solved.</summary>
    public static class SalvageAward
    {
        public const int Base = 40;
        public const int PerPuzzle = 30;
        public const int AllSolvedBonus = 30;

        public static int Compute(int puzzlesSolved, int puzzleCount)
        {
            int award = Base + PerPuzzle * puzzlesSolved;
            if (puzzleCount > 0 && puzzlesSolved >= puzzleCount)
            {
                award += AllSolvedBonus;
            }
            return award;
        }

        /// <summary>Adds the payout to the save and writes it. Returns the amount.</summary>
        public static int Grant(int puzzlesSolved, int puzzleCount)
        {
            int award = Compute(puzzlesSolved, puzzleCount);
            SaveData save = SaveData.Current;
            save.Salvage += award;
            save.LifetimeSalvage += award;
            save.DivesCompleted++;
            SaveData.Save();
            return award;
        }
    }
}
