#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// Validates everything that can be checked without switching the active build target or
    /// mutating PlayerSettings. Returning all failures at once keeps CI feedback actionable.
    /// </summary>
    internal static class BuildPreflightValidator
    {
        private const string PortableInvalidFileNameCharacters = "<>:\"/\\|?*";
        private const int GooglePlayMaxVersionCode = 2100000000;
        private static readonly Regex AppleBuildNumberPattern =
            new Regex(
                @"^(?<major>[0-9]{1,4})"
                + @"(?:\.(?<minor>[0-9]{1,2}))?"
                + @"(?:\.(?<patch>[0-9]{1,2}))?"
                + @"(?:(?:d|a|b|fc)(?<stage>[0-9]{1,3}))?$",
                RegexOptions.CultureInvariant);
        private static readonly Regex AndroidBundleIdPattern =
            new Regex(
                @"^[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+$",
                RegexOptions.CultureInvariant);
        private static readonly Regex AppleBundleIdPattern =
            new Regex(
                @"^[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+$",
                RegexOptions.CultureInvariant);
        private static readonly Regex AppleTeamIdPattern =
            new Regex(@"^[A-Za-z0-9]{10}$", RegexOptions.CultureInvariant);
        private static readonly Regex AppleShortVersionPattern =
            new Regex(@"^[0-9]+(?:\.[0-9]+){0,2}$", RegexOptions.CultureInvariant);
        private static readonly Regex CSharpConditionalSymbolPattern =
            new Regex(
                @"^[_\p{L}\p{Nl}][_\p{L}\p{Nl}\p{Nd}\p{Mn}\p{Mc}\p{Pc}\p{Cf}]*$",
                RegexOptions.CultureInvariant);

        internal static IReadOnlyList<string> Validate(AdvancedProjectBuilderConfig config)
        {
            var errors = new List<string>();

            if (config == null)
            {
                errors.Add("Build configuration is missing.");
                return errors;
            }

            ValidateBuildPath(config, errors);
            ValidateBuildTarget(config, errors);
            ValidateScenes(config, errors);
            ValidateProductAndVersion(config, errors);
            ValidateDefineSymbols(config, errors);
            ValidateOverrides(config, errors);
            ValidatePlatformSpecificValues(config, errors);

            return errors;
        }

        private static void ValidateBuildPath(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            if (string.IsNullOrWhiteSpace(config.BuildPath))
            {
                errors.Add("Build path is empty. Please specify a valid file or directory path.");
                return;
            }

            if (!string.Equals(config.BuildPath, config.BuildPath.Trim(), StringComparison.Ordinal))
            {
                errors.Add("Build path must not start or end with whitespace.");
            }

            if (config.BuildPath.Any(char.IsControl))
            {
                errors.Add("Build path contains control characters.");
            }

            try
            {
                string fullPath = Path.GetFullPath(config.BuildPath);
                string folder = config.UsesOutputFolder
                    ? Path.Combine(fullPath, config.BuildTarget.ToString())
                    : Path.GetDirectoryName(fullPath);
                for (string parent = folder; !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                {
                    if (Directory.Exists(parent)) break;
                    if (!File.Exists(parent)) continue;
                    errors.Add($"A file blocks the output folder: {parent}.");
                    break;
                }

                // These players archive their entire containing folder, including any unrelated files.
                if (!config.UsesOutputFolder && config.CreateZip
                    && (config.BuildTarget == BuildTarget.StandaloneWindows
                        || config.BuildTarget == BuildTarget.StandaloneWindows64
                        || config.BuildTarget == BuildTarget.StandaloneLinux64))
                {
                    for (var dir = new DirectoryInfo(Application.dataPath); dir != null; dir = dir.Parent)
                    {
                        if (!string.Equals(folder, dir.FullName, StringComparison.OrdinalIgnoreCase)) continue;
                        errors.Add("Choose a dedicated player folder for ZIP. The selected folder contains project assets.");
                        break;
                    }
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                errors.Add($"Build path is invalid: {exception.Message}");
            }
        }

        private static void ValidateBuildTarget(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            if (!Enum.IsDefined(typeof(BuildTarget), config.BuildTarget)
                || config.BuildTarget == BuildTarget.NoTarget)
            {
                errors.Add($"Build target '{config.BuildTarget}' is invalid.");
                return;
            }

            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(config.BuildTarget);
            if (group == BuildTargetGroup.Unknown)
            {
                errors.Add($"Build target '{config.BuildTarget}' has no valid target group.");
                return;
            }

            if (!IsBuildTargetSupported(group, config.BuildTarget))
            {
                errors.Add(
                    $"Build support module for '{config.BuildTarget}' is not installed in this Unity editor.");
            }
        }

        private static bool IsBuildTargetSupported(BuildTargetGroup group, BuildTarget target)
        {
            try
            {
                MethodInfo method = typeof(BuildPipeline).GetMethod(
                    "IsBuildTargetSupported",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(BuildTargetGroup), typeof(BuildTarget) },
                    null);

                if (method != null)
                {
                    return (bool)method.Invoke(null, new object[] { group, target });
                }
            }
            catch
            {
                // Fall through to the playback-engine directory check.
            }

            try
            {
                string directory =
                    BuildPipeline.GetPlaybackEngineDirectory(target, BuildOptions.None);
                return !string.IsNullOrEmpty(directory) && Directory.Exists(directory);
            }
            catch
            {
                return false;
            }
        }

        private static void ValidateScenes(AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            string[] scenes = AdvancedProjectBuilder.GetScenes(config);
            if (scenes.Length == 0)
                errors.Add(config.OverrideScenes ? "No scenes selected in the configuration."
                    : "No enabled scenes are configured in Build Settings.");

            foreach (string path in scenes)
                if (string.IsNullOrWhiteSpace(path) || AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    errors.Add($"Enabled build scenes do not exist: {(string.IsNullOrWhiteSpace(path) ? "<empty>" : path)}.");

            if (config.OverrideScenes && scenes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != scenes.Length)
                errors.Add("Duplicate scenes in the configuration.");
        }

        private static void ValidateProductAndVersion(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            string productName =
                config.OverrideProductName ? config.ProductName : PlayerSettings.productName;
            if (string.IsNullOrWhiteSpace(productName))
            {
                errors.Add("Product name is empty.");
            }
            else if (config.UsesOutputFolder && !IsPortableFileNameSegment(productName))
            {
                errors.Add(
                    $"Product name '{productName}' contains characters that are unsafe in build paths.");
            }

            string buildVersion = string.IsNullOrEmpty(config.BuildVersion)
                ? PlayerSettings.bundleVersion
                : config.BuildVersion;
            if (string.IsNullOrWhiteSpace(buildVersion))
            {
                errors.Add("Build version is empty.");
            }
            else if (config.UsesOutputFolder && !IsPortableFileNameSegment(buildVersion))
            {
                errors.Add(
                    $"Build version '{buildVersion}' contains characters that are unsafe in build paths.");
            }
        }

        internal static bool IsPortableFileNameSegment(string value)
        {
            return !value.Any(character =>
                char.IsControl(character)
                || PortableInvalidFileNameCharacters.IndexOf(character) >= 0);
        }

        private static void ValidateDefineSymbols(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            if (config.DefineSymbols == null)
            {
                return;
            }

            string[] invalidSymbols = config.DefineSymbols
                .Where(symbol => !string.IsNullOrWhiteSpace(symbol))
                .Select(symbol => symbol.Trim())
                .Where(symbol =>
                    string.Equals(symbol, "true", StringComparison.Ordinal)
                    || string.Equals(symbol, "false", StringComparison.Ordinal)
                    || !CSharpConditionalSymbolPattern.IsMatch(symbol))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            if (invalidSymbols.Length > 0)
            {
                errors.Add(
                    $"Invalid C# conditional compilation symbols: "
                    + $"{string.Join(", ", invalidSymbols)}. Symbols must be valid C# "
                    + "identifiers and cannot be 'true' or 'false'.");
            }
        }

        private static void ValidateOverrides(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            if (config.OverrideBundleId
                && string.IsNullOrWhiteSpace(config.BundleId))
            {
                errors.Add("Bundle ID override is enabled but the bundle ID is empty.");
            }
            else if (config.OverrideBundleId)
            {
                ValidateBundleId(config.BuildTarget, config.BundleId, errors);
            }

            if (config.OverrideUnityServiceId)
            {
                if (string.IsNullOrWhiteSpace(config.UnityProjectId))
                {
                    errors.Add(
                        "Unity Services override is enabled but the project ID is empty.");
                }

                if (string.IsNullOrWhiteSpace(config.UnityProjectOrganizationId))
                {
                    errors.Add(
                        "Unity Services override is enabled but the organization ID is empty.");
                }
            }
        }

        private static void ValidateBundleId(
            BuildTarget target, string bundleId, ICollection<string> errors)
        {
            if (!string.Equals(bundleId, bundleId.Trim(), StringComparison.Ordinal))
            {
                errors.Add("Bundle ID must not start or end with whitespace.");
                return;
            }

            switch (target)
            {
                case BuildTarget.Android:
                    if (!AndroidBundleIdPattern.IsMatch(bundleId))
                    {
                        errors.Add(
                            $"Android bundle ID '{bundleId}' must have at least two dot-separated "
                            + "segments; every segment must start with a letter and contain only "
                            + "letters, digits, or underscores.");
                    }
                    break;
                case BuildTarget.iOS:
                case BuildTarget.StandaloneOSX:
                    if (!AppleBundleIdPattern.IsMatch(bundleId))
                    {
                        errors.Add(
                            $"{target} bundle ID '{bundleId}' must use reverse-DNS form with "
                            + "only letters, digits, hyphens, and periods.");
                    }
                    break;
            }
        }

        private static void ValidatePlatformSpecificValues(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            switch (config.BuildTarget)
            {
                case BuildTarget.Android:
                    ValidateAndroid(config, errors);
                    break;
                case BuildTarget.iOS:
                    ValidateAppleSigning(config, "iOS", errors);
                    ValidateAppleShortVersion(
                        EffectiveBuildVersion(config),
                        "iOS",
                        errors);
                    ValidateAppleBuildNumber(
                        EffectiveBuildNumber(config, PlayerSettings.iOS.buildNumber),
                        "iOS",
                        errors);
                    break;
                case BuildTarget.StandaloneOSX:
                    ValidateAppleSigning(config, "macOS", errors);
                    ValidateAppleShortVersion(
                        EffectiveBuildVersion(config),
                        "macOS",
                        errors);
                    ValidateAppleBuildNumber(
                        EffectiveBuildNumber(config, PlayerSettings.macOS.buildNumber),
                        "macOS",
                        errors);
                    ValidateCommandLineExtension(
                        config,
                        config.CreateXcodeProject ? null : ".app",
                        errors);
                    break;
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    ValidateCommandLineExtension(config, ".exe", errors);
                    break;
            }
        }

        private static void ValidateAndroid(
            AdvancedProjectBuilderConfig config, ICollection<string> errors)
        {
            if ((config.BuildOptions & BuildOptions.AcceptExternalModificationsToPlayer) != 0)
            {
                errors.Add(
                    "Android APK/AAB builds cannot use "
                    + "BuildOptions.AcceptExternalModificationsToPlayer because that option "
                    + "exports an Android Studio project directory.");
            }

            string versionNumber = string.IsNullOrEmpty(config.BundleVersionNumber)
                ? PlayerSettings.Android.bundleVersionCode.ToString(CultureInfo.InvariantCulture)
                : config.BundleVersionNumber;

            if (!int.TryParse(
                    versionNumber,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int versionCode)
                || versionCode <= 0)
            {
                errors.Add(
                    $"Android build version number '{versionNumber}' must be a positive integer.");
            }
            else if (config.UseAppBundle && versionCode > GooglePlayMaxVersionCode)
            {
                errors.Add(
                    $"Android App Bundle version code '{versionNumber}' exceeds the Google Play "
                    + $"maximum of {GooglePlayMaxVersionCode}.");
            }

            ValidateCommandLineExtension(
                config,
                config.UseAppBundle ? ".aab" : ".apk",
                errors);

            if (!config.UseKeystore)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(config.AndroidKeystorePath))
            {
                errors.Add("Android keystore is enabled but its path is empty.");
            }
            else
            {
                string resolvedPath = ResolveProjectRelativePath(config.AndroidKeystorePath);
                if (resolvedPath == null || !File.Exists(resolvedPath))
                {
                    errors.Add(
                        $"Android keystore file does not exist: {config.AndroidKeystorePath}.");
                }
            }

            if (string.IsNullOrWhiteSpace(config.AndroidKeyaliasName))
            {
                errors.Add("Android keystore is enabled but its key alias is empty.");
            }

            if (!AndroidExtension.HasResolvedKeystorePasswords(config))
            {
                errors.Add(
                    "Android keystore is enabled but the keystore and/or key alias password is missing.");
            }
        }

        private static void ValidateAppleSigning(
            AdvancedProjectBuilderConfig config,
            string platform,
            ICollection<string> errors)
        {
            if (config.EnableAutomaticSigning
                && string.IsNullOrWhiteSpace(config.AppleDeveloperTeamID))
            {
                errors.Add(
                    $"{platform} automatic signing is enabled but the Apple Developer Team ID is empty.");
            }
            else if (config.EnableAutomaticSigning
                     && !AppleTeamIdPattern.IsMatch(config.AppleDeveloperTeamID))
            {
                errors.Add(
                    $"{platform} Apple Developer Team ID must be exactly 10 alphanumeric characters.");
            }
        }

        private static string ResolveProjectRelativePath(string path)
        {
            try
            {
                if (Path.IsPathRooted(path))
                {
                    return Path.GetFullPath(path);
                }

                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
                return projectRoot == null
                    ? null
                    : Path.GetFullPath(Path.Combine(projectRoot, path));
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return null;
            }
        }

        private static string EffectiveBuildNumber(
            AdvancedProjectBuilderConfig config, string currentValue)
        {
            return string.IsNullOrEmpty(config.BundleVersionNumber)
                ? currentValue
                : config.BundleVersionNumber;
        }

        private static string EffectiveBuildVersion(AdvancedProjectBuilderConfig config)
        {
            return string.IsNullOrEmpty(config.BuildVersion)
                ? PlayerSettings.bundleVersion
                : config.BuildVersion;
        }

        private static void ValidateAppleShortVersion(
            string value, string platform, ICollection<string> errors)
        {
            // The general validation already reports an empty value.
            if (!string.IsNullOrWhiteSpace(value)
                && !AppleShortVersionPattern.IsMatch(value))
            {
                errors.Add(
                    $"{platform} build version '{value}' must contain one to three "
                    + "dot-separated numeric components.");
            }
        }

        private static void ValidateAppleBuildNumber(
            string value, string platform, ICollection<string> errors)
        {
            Match match = string.IsNullOrWhiteSpace(value)
                ? Match.Empty
                : AppleBuildNumberPattern.Match(value);
            bool valid = match.Success
                         && int.Parse(
                             match.Groups["major"].Value,
                             CultureInfo.InvariantCulture) > 0;

            if (valid && match.Groups["stage"].Success)
            {
                int stage = int.Parse(
                    match.Groups["stage"].Value,
                    CultureInfo.InvariantCulture);
                valid = stage > 0 && stage <= 255;
            }

            if (!valid)
            {
                errors.Add(
                    $"{platform} build number '{value}' must use Apple CFBundleVersion form: "
                    + "a 1-4 digit major greater than zero, optional 1-2 digit minor/patch, "
                    + "and an optional d/a/b/fc development suffix numbered 1-255.");
            }
        }

        private static void ValidateCommandLineExtension(
            AdvancedProjectBuilderConfig config,
            string expectedExtension,
            ICollection<string> errors)
        {
            if (config.UsesOutputFolder || string.IsNullOrEmpty(expectedExtension)
                                           || string.IsNullOrWhiteSpace(config.BuildPath))
            {
                return;
            }

            string actualExtension;
            try
            {
                actualExtension = Path.GetExtension(config.BuildPath);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                // The general path validation already reports the actionable error.
                return;
            }

            if (!string.Equals(
                    actualExtension,
                    expectedExtension,
                    StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(
                    $"Build path for '{config.BuildTarget}' must end with '{expectedExtension}', " +
                    $"but was '{config.BuildPath}'.");
            }
        }

    }
}

#endif
