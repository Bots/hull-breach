using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Builds a Linux player containing only the Dive scene, for the
    /// PerfFlythrough benchmark. Run with -batchmode -quit -executeMethod
    /// HullBreach.Editor.PerfBenchmarkBuild.Build, then launch
    /// Builds/PerfBench/HullBreachBench.x86_64 -hbbenchmark -logFile out.log.
    /// </summary>
    public static class PerfBenchmarkBuild
    {
        public static void Build()
        {
            string outDir = System.Environment.GetEnvironmentVariable("HB_BENCH_OUT") ?? "Builds/PerfBench";
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Dive.unity" },
                locationPathName = outDir + "/HullBreachBench.x86_64",
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[PerfBenchmarkBuild] {report.summary.result} in {report.summary.totalTime}, {report.summary.totalErrors} errors");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }

        /// <summary>
        /// The whole game (every enabled Build Settings scene) into $HB_GAME_OUT. Launch with
        /// -hbmenushot &lt;dir&gt; to screenshot the front end (see HullBreach.UI.MenuShots).
        /// </summary>
        public static void BuildGame()
        {
            string outDir = System.Environment.GetEnvironmentVariable("HB_GAME_OUT") ?? "Builds/Game";
            var scenes = new System.Collections.Generic.List<string>();
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            {
                if (s.enabled)
                {
                    scenes.Add(s.path);
                }
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = outDir + "/HullBreach.x86_64",
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None,
            });
            Debug.Log($"[PerfBenchmarkBuild] game {report.summary.result} in {report.summary.totalTime}, {report.summary.totalErrors} errors");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }
    }
}
