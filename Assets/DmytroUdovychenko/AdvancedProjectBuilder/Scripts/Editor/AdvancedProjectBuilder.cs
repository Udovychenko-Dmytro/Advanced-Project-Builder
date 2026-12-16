// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// Author: Dmytro Udovychenko
// Contact: https://www.linkedin.com/in/dmytro-udovychenko/
// License: MIT
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public partial class AdvancedProjectBuilder
    {
        /// <summary>
        /// How a build attempt ended. <see cref="PlatformSwitched"/> is not a failure: the
        /// active build target was changed and the interactive editor needs a domain reload
        /// before the build can start, so the caller should ask the user to press Build again.
        /// </summary>
        public enum BuildOutcome
        {
            Succeeded,
            Failed,
            PlatformSwitched,
        }

        private static IPlatformSpecifics platformBase = new BasePlatformExtension();

        /// <summary>
        /// Runs a build for the given configuration.
        /// </summary>
        /// <returns>
        /// How the attempt ended. Command-line builds let a failure escape as an exception
        /// instead, so the Unity process exits non-zero; only GUI builds see
        /// <see cref="BuildOutcome.Failed"/> returned. Callers that ignore the result keep
        /// compiling unchanged.
        /// </returns>
        public static BuildOutcome Build(AdvancedProjectBuilderConfig buildBuilderConfig) =>
            Build(buildBuilderConfig, "API");

        internal static BuildOutcome Build(AdvancedProjectBuilderConfig buildBuilderConfig, string source)
        {
            if (buildBuilderConfig == null)
            {
                LogError("Export settings are not specified or there are no assets to export.");
                return BuildOutcome.Failed;
            }

            using var lifetime = new ConfigLifetime(buildBuilderConfig);
            var record = new BuildRecord(buildBuilderConfig, source);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var outcome = BuildOutcome.Failed;
            try
            {
                outcome = PrepareBuild(buildBuilderConfig, record);
                if (outcome == BuildOutcome.Succeeded)
                {
                    record.result = "Success";
                    record.stage = "Complete";
                }
                return outcome;
            }
            catch (OperationCanceledException)
            {
                record.result = "Cancelled";
                throw;
            }
            catch (BuildFailedException) when (!buildBuilderConfig.IsCommandLineBuild)
            {
                // FailBuild already logged the actionable error. GUI builds stop cleanly
                // without leaking an exception into the interactive editor; reporting the
                // outcome lets the window surface it instead of only the Console.
                return BuildOutcome.Failed;
            }
            finally
            {
                if (outcome != BuildOutcome.PlatformSwitched)
                    record.Complete(timer.Elapsed.TotalSeconds);
            }
        }

        // BuildPlayer can unload even saved configs referenced only by the calling stack.
        // Keep assets loaded without marking them DontSave or losing their signing identity.
        internal readonly struct ConfigLifetime : IDisposable
        {
            private readonly AdvancedProjectBuilderConfig config;
            private readonly HideFlags previous;

            internal ConfigLifetime(AdvancedProjectBuilderConfig config)
            {
                previous = config.hideFlags;
                var required = EditorUtility.IsPersistent(config)
                    ? HideFlags.DontUnloadUnusedAsset : HideFlags.HideAndDontSave;
                this.config = (previous & required) == required ? null : config;
                if (this.config != null) config.hideFlags = previous | required;
            }

            public void Dispose()
            {
                if (config != null) config.hideFlags = previous;
            }
        }

        internal static string OutputFolder(AdvancedProjectBuilderConfig config, string root, bool batch)
        {
            if (string.IsNullOrWhiteSpace(root) || root != root.Trim() || File.Exists(root))
                throw new ArgumentException($"Select a valid build folder for '{config.name}'.");
            if (!batch) return root;
            if (string.IsNullOrWhiteSpace(config.name) || !BuildPreflightValidator.IsPortableFileNameSegment(config.name)
                || config.name.EndsWith(".") || config.name != config.name.Trim())
                throw new ArgumentException($"Invalid output folder name '{config.name}'.");
            return Path.Combine(root, config.name);
        }

        internal static void BuildSequence(IReadOnlyList<AdvancedProjectBuilderConfig> configs, string source = "API")
        {
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var config in configs)
            {
                try
                {
                    var errors = BuildPreflightValidator.Validate(config);
                    if (errors.Count > 0)
                        throw new BuildFailedException($"[{config.name}] " + string.Join("\n", errors));
                    if (!folders.Add(Path.GetFullPath(config.BuildPath)))
                        throw new BuildFailedException($"Duplicate output path for {config.name}.");
                }
                catch
                {
                    if (config != null) new BuildRecord(config, source).Complete(0);
                    throw;
                }
            }

            var completed = new List<string>();
            var lifetimes = new List<ConfigLifetime>(configs.Count);
            try
            {
                // Protect later items before starting the first player build.
                foreach (var config in configs) lifetimes.Add(new ConfigLifetime(config));
                foreach (var config in configs)
                {
                    LogMessage($"[{completed.Count + 1}/{configs.Count} {config.name}] Starting build");
                    if (Build(config, source) != BuildOutcome.Succeeded)
                        throw new BuildFailedException($"Build stopped at '{config.name}'.");
                    completed.Add(config.name);
                }
            }
            finally
            {
                foreach (var lifetime in lifetimes) lifetime.Dispose();
                LogMessage($"Completed {completed.Count}/{configs.Count}: {string.Join(", ", completed)}");
            }
        }

        private static BuildOutcome PrepareBuild(AdvancedProjectBuilderConfig config, BuildRecord record)
        {
            // Everything deterministic is validated before a potentially expensive platform
            // switch or any PlayerSettings mutation.
            var preflightErrors = BuildPreflightValidator.Validate(config);
            if (preflightErrors.Count > 0)
            {
                FailBuild(
                    config,
                    "Preflight validation failed:\n - "
                    + string.Join("\n - ", preflightErrors));
                return BuildOutcome.Failed;
            }

            record.stage = "Switch platform";
            if (!EnsurePlatformIsCorrect(config, out BuildOutcome platformOutcome))
            {
                return platformOutcome;
            }

            // Snapshot the global settings the build mutates (versions, bundle id,
            // cloud ids, keystore, ...) and restore them afterwards, so a build does not
            // permanently change the project. The active build target is not switched back.
            record.stage = "Project settings";
            ProjectSettingsSnapshot snapshot = ProjectSettingsSnapshot.Capture(config.BuildTarget);

            try
            {
                SetPlatformBase(config);
                SetPlatformSpecifics(config);

                record.version = PlayerSettings.bundleVersion;
                record.number = GetBuildNumber(config);
                string buildPath;
                if (config.UsesOutputFolder)
                {
                    string version       = record.version;
                    string buildNumber   = record.number;
                    string folderPath    = $"{config.BuildPath}/{config.BuildTarget.ToString()}";
                    string fileExtension = GetFileExtension(config);
                    // Windows and Linux have no store build number, so the parentheses are
                    // dropped entirely rather than left empty ("Game_v1.0.0()_Dev").
                    string buildNumberSegment = string.IsNullOrEmpty(buildNumber)
                        ? string.Empty
                        : $"({buildNumber})";
                    buildPath = $"{folderPath}/{PlayerSettings.productName}_v{version}{buildNumberSegment}_{config.BuildConfigType}{fileExtension}";
                    LogMessage($"BuildPath: {buildPath}");
                }
                else
                {
                    buildPath = config.BuildPath;
                    LogMessage($"BuildPath: {config.BuildPath}");
                }

                BuildPlayerOptions buildPlayerOptions =
                    CreateBuildPlayerOptions(config, buildPath);

                StartBuild(buildPlayerOptions, config, record);
                return BuildOutcome.Succeeded;
            }
            finally
            {
                try { snapshot.Restore(); }
                catch
                {
                    record.stage = "Restore project settings";
                    record.result = "Failed";
                    throw;
                }
            }
        }

        internal static BuildPlayerOptions CreateBuildPlayerOptions(
            AdvancedProjectBuilderConfig config, string buildPath)
        {
            // PlayerSettings define changes only take effect after a domain reload. Passing
            // config symbols as build-only extras makes them effective in this build without
            // mutating the project or triggering a recompile.
            string[] extraDefines = (config.DefineSymbols ?? Array.Empty<string>())
                .Where(symbol => !string.IsNullOrWhiteSpace(symbol))
                .Select(symbol => symbol.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            return new BuildPlayerOptions
            {
                scenes = GetScenes(config),
                target = config.BuildTarget,
                options = config.BuildOptions,
                locationPathName = buildPath,
                extraScriptingDefines = extraDefines,
            };
        }

        private static void StartBuild(BuildPlayerOptions buildPlayerOptions, AdvancedProjectBuilderConfig config, BuildRecord record)
        {
            record.stage = "Build player";
            BuildReport report   = BuildPipeline.BuildPlayer(buildPlayerOptions);
            BuildSummary summary = report.summary;

            record.warnings = summary.totalWarnings;
            record.RecordPlayerResult(summary.result);
            if (summary.result == BuildResult.Succeeded)
            {
                LogMessage($"Build time - {summary.totalTime.Hours}h:{summary.totalTime.Minutes}m:{summary.totalTime.Seconds}s");
                record.bytes = (long)summary.totalSize;
                record.stage = "Post-processing";
                TriggerPostBuildProcess(buildPlayerOptions, report, config, record);
                record.stage = "Reveal output";
                OpenBuildFolder(buildPlayerOptions.locationPathName);
            }
            else
            {
                FailBuild(config, $"Build did not succeed: {summary.result} ({summary.totalErrors} errors).");
            }
        }

        /// <summary>
        /// Makes the active build target match the configuration.
        /// </summary>
        /// <returns>True when the build may continue in this call.</returns>
        private static bool EnsurePlatformIsCorrect(AdvancedProjectBuilderConfig settings, out BuildOutcome outcome)
        {
            outcome = BuildOutcome.Succeeded;

            if (settings.BuildTarget == EditorUserBuildSettings.activeBuildTarget)
            {
                return true;
            }

            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(settings.BuildTarget);

            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, settings.BuildTarget))
            {
                FailBuild(settings, $"Failed to switch platform to {settings.BuildTarget}. Is the platform module installed?");
                outcome = BuildOutcome.Failed;
                return false;
            }

            LogMessage($"Switched platform to {settings.BuildTarget}.");

            if (!settings.IsCommandLineBuild)
            {
                // In the interactive editor SwitchActiveBuildTarget schedules a script recompile
                // and domain reload; calling BuildPlayer in the same stack frame would build
                // against the previous target's state. Batch mode is synchronous, so only the
                // GUI flow stops here and asks for a second click.
                LogMessage("Platform switch needs a domain reload — press Build again to start the build.");
                outcome = BuildOutcome.PlatformSwitched;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Logs a build error and aborts the current build flow. The public Build boundary
        /// swallows this exception for GUI builds; command-line builds let it reach the CLI
        /// entry point so the Unity process exits non-zero.
        /// </summary>
        internal static void FailBuild(AdvancedProjectBuilderConfig config, string message)
        {
            LogError(message);
            throw new BuildFailedException(message);
        }

        private static void SetPlatformBase(AdvancedProjectBuilderConfig settings)
        {
            platformBase.SetPlatformSpecifics(settings);
        }

        private static void SetPlatformSpecifics(AdvancedProjectBuilderConfig settings)
        {
            IPlatformSpecifics platformSpecifics = AdvancedProjectBuilderSettings.CreatePlatformSpecifics(settings.BuildTarget);

            if (platformSpecifics != null)
            {
                platformSpecifics.SetPlatformSpecifics(settings);
            }
        }

        private static string GetBuildNumber(AdvancedProjectBuilderConfig settings)
        {
            string buildNumber = string.Empty;
            switch (settings.BuildTarget)
            {
                case BuildTarget.Android:
                    buildNumber = PlayerSettings.Android.bundleVersionCode.ToString();
                    break;
                case BuildTarget.iOS:
                    buildNumber = PlayerSettings.iOS.buildNumber;
                    break;
                case BuildTarget.StandaloneOSX:
                    buildNumber = PlayerSettings.macOS.buildNumber;
                    break;
            }
            return buildNumber;
        }

        private static void OpenBuildFolder(string path)
        {
            if (Application.isBatchMode || string.IsNullOrEmpty(path))
            {
                return;
            }

            string folderPath = Path.GetDirectoryName(path);
            EditorUtility.RevealInFinder(folderPath);
        }

        private static void TriggerPostBuildProcess(BuildPlayerOptions buildPlayerOptions, BuildReport report, AdvancedProjectBuilderConfig config, BuildRecord record)
        {
            LogMessage("Triggering post-build process...");
            string path = report.summary.outputPath;

            record.PostprocessOutput(report.summary.outputPath, () =>
            {
                var platform = AdvancedProjectBuilderSettings.CreatePlatformSpecifics(report.summary.platform);
                if (platform is IArchivePathProvider provider)
                    path = provider.PrepareArchivePath(path, report);

                TriggerPostBuildProcessPlatformSpecifics(buildPlayerOptions, report, config);
            });
            if (config.CreateZip)
            {
                record.stage = "Create ZIP";
                ArchiveUtility.CreateArchive(path);
                record.archive = BuildRecord.Artifact.Capture(ArchiveUtility.GetArchivePath(path, Directory.Exists(path)));
            }
            if (config.WriteBuildReport)
            {
                record.stage = "Write report";
                string destination = BuildReportWriter.Write(config, buildPlayerOptions, report, path, record.number);
                record.report = BuildRecord.Artifact.Capture(destination);
            }
        }

        private static void TriggerPostBuildProcessPlatformSpecifics(BuildPlayerOptions buildPlayerOptions,
                                                                     BuildReport        report,
                                                                     AdvancedProjectBuilderConfig config)
        {
            try
            {
                IPlatformSpecifics platformSpecifics = AdvancedProjectBuilderSettings.CreatePlatformSpecifics(report.summary.platform);
                if (platformSpecifics != null)
                {
                    platformSpecifics.OnPostprocessBuild(buildPlayerOptions, report, config);
                }
                else
                {
                    LogWarning($"No platform specifics found for '{report.summary.platform}'.");
                }
            }
            catch (Exception e)
            {
                LogError($"Post-build processing failed: {e}");
                throw;
            }
        }

        internal static string[] GetScenes(AdvancedProjectBuilderConfig config)
        {
            if (config.OverrideScenes)
                return (config.Scenes ?? Array.Empty<SceneAsset>())
                    .Select(scene => scene == null ? string.Empty : AssetDatabase.GetAssetPath(scene)).ToArray();

            return EditorBuildSettings.scenes.Where(scene => scene != null && scene.enabled)
                .Select(scene => scene.path).ToArray();
        }

        internal static string GetFileExtension(AdvancedProjectBuilderConfig settings)
        {
            switch (settings.BuildTarget)
            {
                case BuildTarget.Android:
                    return EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk";
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return $"/{PlayerSettings.productName}.exe";
                case BuildTarget.StandaloneOSX:
                    // With an Xcode project the output is a folder, not a .app bundle
                    return settings.CreateXcodeProject ? "" : ".app";
                case BuildTarget.StandaloneLinux64:
                    // Like Windows, a Linux player has sibling data/library files. Put each
                    // GUI build in its own directory so archiving the parent cannot capture
                    // outputs from another build.
                    return $"/{PlayerSettings.productName}.x86_64";
                default:
                    LogWarning($"File extension not defined for platform {settings.BuildTarget}");
                    return "";
            }
        }

        public static void LogMessage(string message)
        {
            Debug.Log($"{AdvancedProjectBuilderSettings.DebugName} - {message}");
        }

        public static void LogError(string message)
        {
            Debug.LogError($"{AdvancedProjectBuilderSettings.DebugName} - {message}");
        }

        public static void LogWarning(string message)
        {
            Debug.LogWarning($"{AdvancedProjectBuilderSettings.DebugName} - {message}");
        }
    }
}
