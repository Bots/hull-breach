using System.Collections.Generic;
using System.Linq;
using Fusion;
using HullBreach.UI;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// Swaps the ship's morale posters for picks from Resources/Posters (tools/generate_branding.py
    /// --posters) when a scene loads, so every dive has a different set. Seeded by the crew code so
    /// the whole crew sees the same posters and can argue about them.
    /// </summary>
    public static class PosterShuffle
    {
        private const string Prefix = "Decal_decal_botsone_poster";
        private static readonly Dictionary<Texture2D, Material> Made = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode) => Shuffle(scene);

        public static void Shuffle(Scene scene)
        {
            List<DecalProjector> posters = scene.GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<DecalProjector>(true))
                .Where(p => p.name.StartsWith(Prefix) && p.material != null)
                .OrderBy(p => p.transform.position.z).ThenBy(p => p.transform.position.x)
                .ToList();
            if (posters.Count == 0)
            {
                return;
            }

            Texture2D[] pool = Resources.LoadAll<Texture2D>("Posters").OrderBy(t => t.name).ToArray();
            if (pool.Length == 0)
            {
                return;
            }

            NetworkRunner runner = NetworkRunner.GetRunnerForScene(scene);
            string session = runner != null && runner.SessionInfo != null && runner.SessionInfo.IsValid ? runner.SessionInfo.Name : "";
            var rng = new System.Random(Quips.Key(session));
            int[] order = Enumerable.Range(0, pool.Length).OrderBy(_ => rng.Next()).ToArray();
            for (int i = 0; i < posters.Count; i++)
            {
                Texture2D tex = pool[order[i % order.Length]];
                if (!Made.TryGetValue(tex, out Material m) || m == null)
                {
                    m = new Material(posters[i].material) { name = "Poster_" + tex.name };
                    m.SetTexture("_BaseColorMap", tex);
                    Made[tex] = m;
                }

                posters[i].material = m;
            }

            Debug.Log($"[PosterShuffle] {posters.Count} walls in {scene.name}: " + string.Join(", ", posters.Select(p => p.material.name)));
        }
    }
}
