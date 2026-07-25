#if UNITY_EDITOR

using UnityEditor.Build.Reporting;
using System.IO;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public static class PodsPostBuild
    {
        private const string InitCommand    = "pod init";
        private const string InstallCommand = "pod install";
        private const string PodfileName    = "Podfile";

        public static void OnPostprocessBuild(BuildReport report)
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                return;
            }

            string outputPath = report.summary.outputPath;

            // `pod init` exits with an error when a Podfile already exists,
            // e.g. when rebuilding into the same output folder.
            if (File.Exists(Path.Combine(outputPath, PodfileName)))
            {
                AdvancedProjectBuilder.LogMessage($"[PodsPostBuild] {PodfileName} already exists, skipping '{InitCommand}'.");
            }
            else
            {
                RunPodCommand(InitCommand, outputPath);
            }

            RunPodCommand(InstallCommand, outputPath);
        }

        private static void RunPodCommand(string command, string path)
        {
            AdvancedProjectBuilder.LogMessage($"[PodsPostBuild] {command}");

            if (ShellRunner.Run(path, command) != 0)
            {
                throw new System.Exception($"{command} failed");
            }
        }
    }
}
#endif