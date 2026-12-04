using UnityEditor;
using UnityEditor.SceneManagement;

namespace HullBreach.Editor
{
    /// <summary>
    /// One-shot scaffolding utility (MVP_PLAN Phase 0.6): creates the four
    /// base scenes if they don't already exist. Run via the Editor menu
    /// (Tools &gt; Hull Breach &gt; Create Base Scenes) or headlessly with:
    ///   Unity -batchmode -nographics -quit -projectPath &lt;path&gt;
    ///         -executeMethod HullBreach.Editor.SceneScaffolder.CreateBaseScenes
    /// Safe to re-run: skips any scene file that already exists rather
    /// than overwriting it.
    /// </summary>
    public static class SceneScaffolder
    {
        private static readonly string[] SceneNames =
        {
            "Bootstrap",
            "MainMenu",
            "Lobby",
            "Dive"
        };

        [MenuItem("Tools/Hull Breach/Create Base Scenes")]
        public static void CreateBaseScenes()
        {
            foreach (string sceneName in SceneNames)
            {
                string path = $"Assets/Scenes/{sceneName}.unity";

                if (System.IO.File.Exists(path))
                {
                    UnityEngine.Debug.Log($"SceneScaffolder: {path} already exists, skipping.");
                    continue;
                }

                var scene = EditorSceneManager.NewScene(
                    NewSceneSetup.DefaultGameObjects,
                    NewSceneMode.Single);

                EditorSceneManager.SaveScene(scene, path);
                UnityEngine.Debug.Log($"SceneScaffolder: created {path}.");
            }

            AssetDatabase.Refresh();
        }
    }
}
