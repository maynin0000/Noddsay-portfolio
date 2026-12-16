using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Isolated development player; review code is excluded from ordinary builds.</summary>
    public static class RaceIntroReviewBuild
    {
        public static void Build()
        {
            const string output = "Builds/Camera155Review/NoddsayIntro.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
                extraScriptingDefines = new[] { "RACE_INTRO_REVIEW" }
            });
            File.WriteAllText("Artifacts/Camera155/build-result.txt", report.summary.result.ToString());
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Intro review build failed.");
        }
    }
}
