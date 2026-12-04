using UnityEngine.SceneManagement;

namespace HullBreach.Networking
{
    /// <summary>
    /// Resolves a scene's build index by name rather than trusting
    /// <see cref="SceneManager.GetActiveScene"/> -- in Fusion's
    /// multi-peer mode (several NetworkRunners in one process, used for
    /// local testing) each runner gets its own sandboxed scene, so
    /// "the active scene" can transiently be one of those synthetic
    /// per-peer roots (build index -1) rather than the scene this code
    /// actually meant. Resolving by name sidesteps that ambiguity
    /// entirely and works identically in a real single-runner-per-process
    /// deployment.
    /// </summary>
    public static class NetworkSceneLookup
    {
        public static int GetBuildIndexByName(string sceneName)
        {
            int buildIndex = SceneUtility.GetBuildIndexByScenePath(sceneName);
            if (buildIndex >= 0)
            {
                return buildIndex;
            }

            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (path.EndsWith($"/{sceneName}.unity"))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
