using HullBreach.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Fixes Bootstrap.unity: removes Photon Fusion's own FusionBootstrap
    /// + FusionBootstrapDebugGUI demo components (left over from Phase 0.7
    /// connectivity testing -- they auto-connect two local test peers to
    /// a hardcoded room and shut down a few seconds later, with nothing
    /// ever loading after that, which is why a built Player launched into
    /// a blank screen and did nothing), and wires GameBootstrap in their
    /// place so the scene actually leads somewhere (Lobby). Safe to
    /// re-run.
    /// </summary>
    public static class BootstrapSceneFixer
    {
        [MenuItem("Tools/Hull Breach/Fix Bootstrap Scene")]
        public static void FixBootstrapScene()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Bootstrap.unity");

            int removed = 0;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                var fusionBootstrap = go.GetComponent("FusionBootstrap");
                var fusionBootstrapGui = go.GetComponent("FusionBootstrapDebugGUI");
                if (fusionBootstrapGui != null)
                {
                    Object.DestroyImmediate(fusionBootstrapGui);
                    removed++;
                }
                if (fusionBootstrap != null)
                {
                    Object.DestroyImmediate(fusionBootstrap);
                    removed++;
                }
            }

            GameObject existing = GameObject.Find("GameBootstrap");
            if (existing == null)
            {
                existing = new GameObject("GameBootstrap");
            }
            if (existing.GetComponent<GameBootstrap>() == null)
            {
                existing.AddComponent<GameBootstrap>();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"BootstrapSceneFixer: removed {removed} Photon demo component(s), " +
                "wired GameBootstrap -> Lobby.");
        }
    }
}
