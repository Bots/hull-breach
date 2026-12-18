using UnityEditor;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Writes the .sln and .csproj files (gitignored) so code tools outside Unity, like the Serena
    /// MCP server's C# language server, can resolve Unity and package types. Unity only writes
    /// them itself when an external IDE asks. Batch:
    /// -batchmode -quit -executeMethod HullBreach.Editor.SolutionSync.Run
    /// </summary>
    public static class SolutionSync
    {
        [MenuItem("Tools/Hull Breach/Write Solution Files")]
        public static void Run()
        {
            // The package's own Sync() needs a Visual Studio / VS Code install picked as the external
            // editor (none in batch mode), and the generator that writes SDK-style projects (what VS
            // Code and Roslyn read) is internal: make one and drive it directly.
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            System.Type baseType = typeof(Microsoft.Unity.VisualStudio.Editor.ProjectGeneration);
            System.Type sdk = baseType.Assembly.GetType("Microsoft.Unity.VisualStudio.Editor.SdkStyleProjectGeneration", true);
            var gen = (Microsoft.Unity.VisualStudio.Editor.ProjectGeneration)System.Activator.CreateInstance(sdk, true);
            baseType.GetMethod("SetupProjectSupportedExtensions", Any).Invoke(gen, null);
            gen.GenerateAndWriteSolutionAndProjects();
            Debug.Log($"[SolutionSync] wrote the .sln and .csproj files to {gen.ProjectDirectory}");
        }
    }
}
