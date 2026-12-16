using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    internal static class BuildReportWriter
    {
        [Serializable]
        internal struct Metadata
        {
            public string key, value;
        }

        [Serializable]
        private sealed class Report
        {
            public int schemaVersion = 1;
            public string toolVersion = AdvancedProjectBuilderSettings.Version;
            public string unityVersion = Application.unityVersion;
            public string completedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            public string configuration, target, configType, productName, bundleId, version, buildNumber;
            public string options, outputPath, archivePath;
            public int subtarget, warningCount;
            public long totalBytes;
            public double durationSeconds;
            public string[] defines, scenes, warnings;
            public Metadata[] metadata;
        }

        internal static Metadata[] ParseMetadata(string raw)
        {
            if (raw == null) return Array.Empty<Metadata>();
            var entries = raw.Split(';').Select(pair =>
            {
                int index = pair.IndexOf('=');
                if (index < 1 || string.IsNullOrWhiteSpace(pair.Substring(0, index))
                    || string.IsNullOrWhiteSpace(pair.Substring(index + 1)))
                    throw new ArgumentException("BUILD_REPORT_METADATA requires key=value pairs separated by semicolons.");
                string key = pair.Substring(0, index).Trim();
                if (AdvancedProjectBuilderCommandLine.IsSensitiveParameter(key))
                    throw new ArgumentException("Do not include secrets in build metadata.");
                return new Metadata { key = key, value = pair.Substring(index + 1).Trim() };
            }).ToArray();
            if (entries.Select(entry => entry.key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
                throw new ArgumentException("Duplicate build metadata key.");
            return entries;
        }

        internal static string Write(AdvancedProjectBuilderConfig config, BuildPlayerOptions options,
            BuildReport report, string artifact, string buildNumber)
        {
            var summary = report.summary;
            string path = artifact.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string archive = config.CreateZip ? ArchiveUtility.GetArchivePath(path, Directory.Exists(path)) : "";
            var data = new Report
            {
                configuration = config.name,
                target = summary.platform.ToString(),
                subtarget = options.subtarget,
                configType = config.BuildConfigType.ToString(),
                productName = PlayerSettings.productName,
                bundleId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.FromBuildTargetGroup(summary.platformGroup)),
                version = PlayerSettings.bundleVersion,
                buildNumber = buildNumber,
                options = options.options.ToString(),
                defines = options.extraScriptingDefines,
                scenes = options.scenes,
                outputPath = summary.outputPath,
                archivePath = archive,
                totalBytes = checked((long)summary.totalSize),
                durationSeconds = summary.totalTime.TotalSeconds,
                warningCount = summary.totalWarnings,
                warnings = report.steps.SelectMany(step => step.messages)
                    .Where(message => message.type == LogType.Warning).Select(message => message.content).ToArray(),
                metadata = config.ReportMetadata ?? Array.Empty<Metadata>()
            };
            string destination = (config.CreateZip ? archive : path) + ".buildreport.json";
            File.WriteAllText(destination, JsonUtility.ToJson(data, true));
            AdvancedProjectBuilder.LogMessage($"Build report: {destination}");
            return destination;
        }
    }
}
