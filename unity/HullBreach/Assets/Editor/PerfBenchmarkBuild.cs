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
    }
}
