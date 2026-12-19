using System.Collections.Generic;
using HullBreach.Player;
using HullBreach.SkillTree;
using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 6 content: writes the skill node assets and the catalog into
    /// Resources/SkillTree, and adds PlayerSkills (with its sounds) to the player
    /// prefab. The node table below is the source of truth for names, costs and
    /// numbers. Re-running updates the existing assets in place, so GUIDs stay
    /// stable and saves keep working (saves store node ids, not asset refs).
    ///
    /// Batch: -executeMethod HullBreach.Editor.SkillTreeScaffolder.Run
    /// </summary>
    public static class SkillTreeScaffolder
    {
        private const string Root = "Assets/Resources/SkillTree";
        private const string NodeDir = Root + "/Nodes";
        private const string PlayerPrefabPath = "Assets/Prefabs/NetworkPlayer.prefab";
        private const string SfxRoot = "Assets/Audio/SFX";

        private struct Spec
        {
            public string Id, Name, Desc;
            public SkillBranch Branch;
            public int Cost, Row;
            public SkillEffect Effect;
            public float Magnitude;
            public string[] Requires;
        }

        // A full clean dive pays 40 + 3x30 + 30 = 160, so a tier-1 node is one
        // good dive and the whole tree is five or six.
        private static readonly Spec[] Specs =
        {
            new() { Id = "sig_carrier", Name = "Boosted Carrier", Branch = SkillBranch.Signal, Row = 0, Cost = 100,
                Effect = SkillEffect.ClarityRange, Magnitude = 0.3f, Requires = new string[0],
                Desc = "Your headset hears crew clearly 30% further away before the signal starts breaking up." },
            new() { Id = "sig_shielding", Name = "Shielded Headset", Branch = SkillBranch.Signal, Row = 1, Cost = 100,
                Effect = SkillEffect.InterferenceResist, Magnitude = 0.5f, Requires = new string[0],
                Desc = "Interference near reactors and wiring costs you half as much clarity." },
            new() { Id = "sig_ghost_call", Name = "Ghost Call", Branch = SkillBranch.Signal, Row = 2, Cost = 150,
                Effect = SkillEffect.GhostCall, Magnitude = 6f, Requires = new[] { "sig_carrier" },
                Desc = "[G] once per dive: for 6s everyone hears you perfectly, wherever they are." },
            new() { Id = "sig_beacon_rack", Name = "Beacon Rack", Branch = SkillBranch.Signal, Row = 3, Cost = 150,
                Effect = SkillEffect.BeaconSlot, Magnitude = 1f, Requires = new[] { "sig_shielding" },
                Desc = "Board with a second relay beacon." },
            new() { Id = "scan_pattern", Name = "Pattern Read", Branch = SkillBranch.Scan, Row = 0, Cost = 100,
                Effect = SkillEffect.PatternRead, Magnitude = 1f, Requires = new string[0],
                Desc = "Your visor shows the first step of every unsolved sequence puzzle, from anywhere." },
            new() { Id = "scan_ping", Name = "Threat Ping", Branch = SkillBranch.Scan, Row = 1, Cost = 100,
                Effect = SkillEffect.ThreatPing, Magnitude = 3f, Requires = new string[0],
                Desc = "[F] every 30s: mark every live repo drone on your visor for 3s, through bulkheads." },
            new() { Id = "scan_wall_sight", Name = "Wall Sight", Branch = SkillBranch.Scan, Row = 2, Cost = 150,
                Effect = SkillEffect.WallSight, Magnitude = 3f, Requires = new[] { "scan_ping" },
                Desc = "[X] every 45s: see the crew and the drones through walls for 3s." },
        };

        [MenuItem("Tools/Hull Breach/Build Skill Tree")]
        public static void Run()
        {
            BuildNodes();
            AddPlayerSkills();
            AssetDatabase.SaveAssets();
            Debug.Log("SkillTreeScaffolder: done.");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        private static void BuildNodes()
        {
            System.IO.Directory.CreateDirectory(NodeDir);
            var byId = new Dictionary<string, SkillNode>();

            foreach (Spec spec in Specs)
            {
                string path = $"{NodeDir}/{spec.Id}.asset";
                SkillNode node = AssetDatabase.LoadAssetAtPath<SkillNode>(path);
                if (node == null)
                {
                    node = ScriptableObject.CreateInstance<SkillNode>();
                    AssetDatabase.CreateAsset(node, path);
                }
                node.Id = spec.Id;
                node.DisplayName = spec.Name;
                node.Description = spec.Desc;
                node.Branch = spec.Branch;
                node.Cost = spec.Cost;
                node.Row = spec.Row;
                node.Effect = spec.Effect;
                node.Magnitude = spec.Magnitude;
                byId[spec.Id] = node;
            }

            foreach (Spec spec in Specs)
            {
                SkillNode node = byId[spec.Id];
                node.Prerequisites = System.Array.ConvertAll(spec.Requires, id => byId[id]);
                EditorUtility.SetDirty(node);
            }

            string catalogPath = $"{Root}/SkillTreeCatalog.asset";
            SkillTreeCatalog catalog = AssetDatabase.LoadAssetAtPath<SkillTreeCatalog>(catalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<SkillTreeCatalog>();
                AssetDatabase.CreateAsset(catalog, catalogPath);
            }
            catalog.Nodes = System.Array.ConvertAll(Specs, s => byId[s.Id]);
            EditorUtility.SetDirty(catalog);
            Debug.Log($"SkillTreeScaffolder: {Specs.Length} nodes in {catalogPath}.");
        }

        private static void AddPlayerSkills()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                PlayerSkills skills = contents.GetComponent<PlayerSkills>();
                if (skills == null)
                {
                    skills = contents.AddComponent<PlayerSkills>();
                }
                ConfigurePlayerSkills(skills);
                PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
            Debug.Log("SkillTreeScaffolder: NetworkPlayer has PlayerSkills.");
        }

        public static void ConfigurePlayerSkills(PlayerSkills skills)
        {
            var so = new SerializedObject(skills);
            so.FindProperty("_ghostCallClip").objectReferenceValue = Clip("skill_ghost_call");
            so.FindProperty("_pingClip").objectReferenceValue = Clip("skill_scan_ping");
            so.FindProperty("_wallSightClip").objectReferenceValue = Clip("skill_wall_sight");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static AudioClip Clip(string name)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxRoot}/{name}.ogg");
            if (clip == null)
            {
                Debug.LogWarning($"SkillTreeScaffolder: {name}.ogg missing, run tools/generate_audio.py --skills.");
            }
            return clip;
        }
    }
}
