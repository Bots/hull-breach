using UnityEngine;

namespace HullBreach.SkillTree
{
    /// <summary>
    /// Every node in the tree, loaded from Resources so runtime code doesn't
    /// need a scene reference to it. Built by Editor/SkillTreeScaffolder.cs.
    /// </summary>
    public class SkillTreeCatalog : ScriptableObject
    {
        public const string ResourcePath = "SkillTree/SkillTreeCatalog";

        public SkillNode[] Nodes = new SkillNode[0];

        private static SkillTreeCatalog _instance;

        public static SkillTreeCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<SkillTreeCatalog>(ResourcePath);
                    if (_instance == null)
                    {
                        Debug.LogError($"[SkillTree] No catalog at Resources/{ResourcePath}. Run Tools/Hull Breach/Build Skill Tree.");
                        _instance = CreateInstance<SkillTreeCatalog>();
                    }
                }
                return _instance;
            }
        }

        public SkillNode Find(string id)
        {
            foreach (SkillNode node in Nodes)
            {
                if (node != null && node.Id == id)
                {
                    return node;
                }
            }
            return null;
        }
    }
}
