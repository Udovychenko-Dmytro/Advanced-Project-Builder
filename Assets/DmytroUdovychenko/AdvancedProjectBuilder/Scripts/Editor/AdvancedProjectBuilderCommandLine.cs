// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// Author: Dmytro Udovychenko
// Contact: https://www.linkedin.com/in/dmytro-udovychenko/
// License: MIT
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// Command-line interface for the Advanced Project Builder Tool.
    /// Handles parsing and processing of build configuration from command-line arguments.
    /// </summary>
    public static class AdvancedProjectBuilderCommandLine
    {
        #region Constants

        private const string ArgumentStartSign = "-";
        private const string ArgumentEqualSign = "=";
        private const string ArgumentSplitSign = ";";

        // Build Configuration Parameters
        private const string BuildConfigName    = "BUILD_CONFIGURATION_NAME";
        private const string BuildPath          = "BUILD_PATH";
        private const string BuildPlatformParam = "BUILD_PLATFORM";
        private const string BuildOptionsParam  = "BUILD_OPTION";
        private const string BuildDefines       = "BUILD_DEFINES";
        private const string CreateZip          = "CREATE_ZIP";

        // Version Parameters
        private const string BundleId            = "BUNDLE_ID";
        private const string BuildVersion        = "BUILD_VERSION";
        private const string BundleVersionNumber = "BUILD_VERSION_NUMBER";
        private const string ProductName         = "BUILD_PRODUCT_NAME";

        // Unity Service Parameters
        private const string OverrideUnityServiceId     = "UNITY_SERVICE_ID_OVERRIDE";
        private const string UnityProjectId             = "UNITY_SERVICE_PROJECT_ID";
        private const string UnityProjectOrganizationId = "UNITY_SERVICE_ORGANIZATION_ID";

        // Android Parameters
        private const string AndroidBuildAppBundle = "ANDROID_APP_BUNDLE";
        private const string AndroidSplitAppBinary = "ANDROID_SPLIT_BINARY";
        private const string AndroidUseKeystore    = "ANDROID_USE_KEYSTORE";
        private const string AndroidKeystorePath   = "ANDROID_KEYSTORE_PATH";
        private const string AndroidKeystorePass   = "ANDROID_KEYSTORE_PASS";
        private const string AndroidKeyaliasName   = "ANDROID_KEYALIAS_NAME";
        private const string AndroidKeyaliasPass   = "ANDROID_KEYALIAS_PASS";

        // Apple Parameters
        private const string AppleDeveloperTeamID = "APPLE_DEVELOPER_TEAM_ID";
        private const string AppleBuildCocoaPods  = "APPLE_BUILD_COCOA_PODS";

        #endregion

        internal static IReadOnlyDictionary<string, string> _commandLineArguments;

        /// <summary>
        /// Main entry point for command-line build execution.
        /// </summary>
        public static void Build()
        {
            try
            {
                _commandLineArguments = GetCommandlineArguments();
                string buildConfiguration = GetParamValue(BuildConfigName);

                AdvancedProjectBuilderConfig buildConfig = GetOrCreateBuildConfig(buildConfiguration);

                AdvancedProjectBuilder.LogMessage($"BuildConfig: {buildConfig.name}. Updating build configuration from command line arguments.");

                UpdateBuildConfig(buildConfig);

                AdvancedProjectBuilder.LogMessage("Starting build process...");
                AdvancedProjectBuilder.Build(buildConfig);
            }
            catch (Exception ex)
            {
                AdvancedProjectBuilder.LogError($"Build failed with exception: {ex.Message}\n{ex.StackTrace}");
                EditorApplication.Exit(1);
            }
        }

        #region Configuration Management

        /// <summary>
        /// Gets an existing build configuration by name, or creates a transient one when
        /// no name was passed. A named config that cannot be found is a hard error:
        /// silently building with default settings would let CI ship a wrong build as green.
        /// </summary>
        internal static AdvancedProjectBuilderConfig GetOrCreateBuildConfig(string buildConfiguration)
        {
            if (TryGetBuildConfigByName(buildConfiguration, out AdvancedProjectBuilderConfig buildConfig))
            {
                AdvancedProjectBuilder.LogMessage($"Config '{buildConfiguration}' found");
                return buildConfig;
            }

            if (!string.IsNullOrEmpty(buildConfiguration))
            {
                // TryGetBuildConfigByName has already listed the folder, so naming the available
                // configurations costs no extra I/O and turns a dead-end CI failure into an
                // actionable one (same shape as the "Available targets: ..." message).
                List<AdvancedProjectBuilderConfig> available = AdvancedProjectBuilderSettings.FindAllBuildToolSettings();
                string availableNames = available == null || available.Count == 0
                    ? "(none)"
                    : string.Join(", ", available.Select(config => config.name).OrderBy(name => name, StringComparer.Ordinal));

                throw new Exception(
                    $"Build config '{buildConfiguration}' was not found in '{AdvancedProjectBuilderSettings.GetConfigFolder()}'. "
                    + $"Available configurations: {availableNames}");
            }

            buildConfig = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            buildConfig.name = "Custom";
            AdvancedProjectBuilder.LogMessage($"Created new build config: '{buildConfig.name}'");

            return buildConfig;
        }

        /// <summary>
        /// Attempts to find a build configuration by name. An ambiguous name is a hard error:
        /// configs may live in sub-folders of Configs/, so two of them can share a name and
        /// picking one arbitrarily would let CI build the wrong configuration silently.
        /// </summary>
        internal static bool TryGetBuildConfigByName(string targetConfigName, out AdvancedProjectBuilderConfig targetBuilderConfig)
        {
            targetBuilderConfig = null;

            if (string.IsNullOrEmpty(targetConfigName))
            {
                return false;
            }

            List<AdvancedProjectBuilderConfig> configList = AdvancedProjectBuilderSettings.FindAllBuildToolSettings();
            List<AdvancedProjectBuilderConfig> matches = configList == null
                ? new List<AdvancedProjectBuilderConfig>()
                : configList.Where(config => config.name == targetConfigName).ToList();

            if (matches.Count > 1)
            {
                string paths = string.Join("\n - ", matches
                    .Select(AssetDatabase.GetAssetPath)
                    .OrderBy(path => path, StringComparer.Ordinal));

                throw new Exception(
                    $"Build config name '{targetConfigName}' is ambiguous — {matches.Count} configurations share it:\n - "
                    + paths
                    + "\nRename them so the name is unique.");
            }

            targetBuilderConfig = matches.FirstOrDefault();

            return targetBuilderConfig != null;
        }

        #endregion

        #region Command-Line Parsing

        /// <summary>
        /// Parses command-line arguments into a dictionary.
        /// </summary>
        private static IReadOnlyDictionary<string, string> GetCommandlineArguments()
        {
            string[]                   commandLineRawArguments = Environment.GetCommandLineArgs();
            Dictionary<string, string> arguments               = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string argument in commandLineRawArguments)
            {
                if (!IsValidArgument(argument))
                {
                    continue;
                }

                (string key, string value) = ParseArgument(argument);

                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                arguments[key] = value;
                LogArgument(key, value);
            }

            return arguments;
        }

        /// <summary>
        /// Checks if an argument has valid format.
        /// </summary>
        internal static bool IsValidArgument(string argument)
        {
            return argument.StartsWith(ArgumentStartSign) && argument.Contains(ArgumentEqualSign);
        }

        /// <summary>
        /// Parses a single argument into key-value pair.
        /// </summary>
        internal static (string key, string value) ParseArgument(string argument)
        {
            string noDashArgument = argument.Substring(ArgumentStartSign.Length);
            int separatorIndex = noDashArgument.IndexOf(ArgumentEqualSign, StringComparison.Ordinal);

            if (separatorIndex == -1)
            {
                return (null, null);
            }

            string key = noDashArgument.Substring(0, separatorIndex);
            string value = noDashArgument.Substring(separatorIndex + ArgumentEqualSign.Length);

            return (key, value);
        }

        /// <summary>
        /// Logs an argument, masking sensitive data.
        /// </summary>
        private static void LogArgument(string key, string value)
        {
            string displayValue = IsSensitiveParameter(key) ? "***" : value;
            AdvancedProjectBuilder.LogMessage($"CommandLine Argument: {key}={displayValue}");
        }

        /// <summary>
        /// Checks if a parameter contains sensitive data.
        ///
        /// Only passwords are masked. "KEY" used to be masked as well, which hid
        /// ANDROID_KEYSTORE_PATH, ANDROID_KEYALIAS_NAME and ANDROID_USE_KEYSTORE — none of them
        /// secret, and a wrong keystore path is one of the most common CI build failures. Hiding
        /// it made those logs unusable for diagnosis.
        /// </summary>
        internal static bool IsSensitiveParameter(string key)
        {
            return key.Contains("PASS", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Gets a parameter value from command-line arguments.
        /// </summary>
        internal static string GetParamValue(string argumentName)
        {
            return _commandLineArguments.TryGetValue(argumentName, out var value) ? value : null;
        }

        #endregion

        #region Build Configuration Update

        /// <summary>
        /// Updates build configuration with command-line parameters.
        /// </summary>
        private static void UpdateBuildConfig(AdvancedProjectBuilderConfig buildConfig)
        {
            buildConfig.IsCommandLineBuild = true;

            // Core build settings
            SetBuildPath(buildConfig);
            SetBuildTarget(buildConfig);
            SetBuildOptions(buildConfig);
            SetDefines(buildConfig);
            SetCreateZip(buildConfig);

            // Project settings
            SetProductName(buildConfig);
            SetBundleId(buildConfig);
            SetBuildVersion(buildConfig);
            SetUnityServiceId(buildConfig);

            // Platform-specific settings
            UpdateAndroidBuildConfig(buildConfig);
            UpdateIosBuildConfig(buildConfig);
        }

        internal static void SetBuildPath(AdvancedProjectBuilderConfig buildConfig)
        {
            string buildPath = GetParamValue(BuildPath);

            if (!string.IsNullOrEmpty(buildPath))
            {
                buildConfig.BuildPath = buildPath;
                AdvancedProjectBuilder.LogMessage($"BuildPath: '{buildPath}'");
            }
        }

        internal static void SetBuildTarget(AdvancedProjectBuilderConfig buildConfig)
        {
            string buildTargetRaw = GetParamValue(BuildPlatformParam);

            if (string.IsNullOrEmpty(buildTargetRaw))
            {
                return;
            }

            AdvancedProjectBuilder.LogMessage($"BuildPlatform: '{buildTargetRaw}'");

            // Enum.IsDefined rejects out-of-range numeric strings (e.g. "999") that
            // Enum.TryParse would otherwise accept as a bogus target.
            if (Enum.TryParse<BuildTarget>(buildTargetRaw, true, out BuildTarget parsedTarget)
                && Enum.IsDefined(typeof(BuildTarget), parsedTarget))
            {
                buildConfig.BuildTarget = parsedTarget;
                AdvancedProjectBuilder.LogMessage($"BuildPlatform SET successfully: '{parsedTarget}'");
            }
            else
            {
                // An explicitly passed but invalid platform must fail the CLI build — otherwise
                // a typo (e.g. "Andriod") silently builds the config's platform and CI goes green.
                throw new Exception($"Invalid BuildTarget: '{buildTargetRaw}'. Available targets: {string.Join(", ", Enum.GetNames(typeof(BuildTarget)))}");
            }
        }

        internal static void SetDefines(AdvancedProjectBuilderConfig buildConfig)
        {
            string buildDefinesRaw = GetParamValue(BuildDefines);

            if (string.IsNullOrEmpty(buildDefinesRaw))
            {
                return;
            }

            string[] definesList = SplitParameter(buildDefinesRaw);

            // Assign to the config so PrepareBuild passes them to this player's
            // BuildPlayerOptions.extraScriptingDefines without mutating Player Settings.
            buildConfig.DefineSymbols = definesList;
            AdvancedProjectBuilder.LogMessage($"Defines: '{string.Join(ArgumentSplitSign, definesList)}'");
        }

        private static void SetCreateZip(AdvancedProjectBuilderConfig buildConfig)
        {
            if (TryGetBoolParam(CreateZip, out var createZip))
            {
                buildConfig.CreateZip = createZip;
                AdvancedProjectBuilder.LogMessage($"CreateZip: '{createZip}'");
            }
        }

        internal static void SetProductName(AdvancedProjectBuilderConfig buildConfig)
        {
            string productName = GetParamValue(ProductName);

            if (string.IsNullOrEmpty(productName))
            {
                return;
            }

            buildConfig.OverrideProductName = true;
            buildConfig.ProductName = productName;
            AdvancedProjectBuilder.LogMessage($"Product Name: '{productName}'");
        }

        internal static void SetBundleId(AdvancedProjectBuilderConfig buildConfig)
        {
            string bundleId = GetParamValue(BundleId);

            if (string.IsNullOrEmpty(bundleId))
            {
                return;
            }

            buildConfig.OverrideBundleId = true;
            buildConfig.BundleId = bundleId;
            AdvancedProjectBuilder.LogMessage($"Bundle ID: '{bundleId}'");
        }

        private static void SetBuildVersion(AdvancedProjectBuilderConfig buildConfig)
        {
            string buildVersion = GetParamValue(BuildVersion);
            string bundleVersionNumber = GetParamValue(BundleVersionNumber);

            if (!string.IsNullOrEmpty(buildVersion))
            {
                buildConfig.BuildVersion = buildVersion;
                AdvancedProjectBuilder.LogMessage($"BuildVersion: '{buildVersion}'");
            }

            if (!string.IsNullOrEmpty(bundleVersionNumber))
            {
                buildConfig.BundleVersionNumber = bundleVersionNumber;
                AdvancedProjectBuilder.LogMessage($"BundleVersionNumber: '{bundleVersionNumber}'");
            }
        }

        internal static void SetUnityServiceId(AdvancedProjectBuilderConfig buildConfig)
        {
            // Parse the flag FIRST: TryGetBoolParam throws on a present-but-invalid value, and
            // strict CLI validation must not depend on whether the other two parameters happen
            // to be set. Checking the IDs first would silently swallow a typo'd flag.
            bool hasOverrideFlag = TryGetBoolParam(OverrideUnityServiceId, out var overrideUnityService);

            string unityProjectId = GetParamValue(UnityProjectId);
            string unityProjectOrganizationId = GetParamValue(UnityProjectOrganizationId);

            bool hasProjectId      = !string.IsNullOrEmpty(unityProjectId);
            bool hasOrganizationId = !string.IsNullOrEmpty(unityProjectOrganizationId);

            // An explicit "false" disables the override; the IDs are then irrelevant and passing
            // them is not an error. This is documented behaviour, so it stays.
            if (hasOverrideFlag && !overrideUnityService)
            {
                if (hasProjectId || hasOrganizationId)
                {
                    AdvancedProjectBuilder.LogWarning(
                        $"Unity Services IDs are ignored because '{OverrideUnityServiceId}' is false.");
                }

                return;
            }

            // Nothing at all was passed — the override is simply not requested.
            if (!hasOverrideFlag && !hasProjectId && !hasOrganizationId)
            {
                return;
            }

            // Part of the set was passed: silently skipping here would hide a mistyped CI
            // variable name and ship a build pointing at the wrong Unity project.
            if (!hasOverrideFlag || !hasProjectId || !hasOrganizationId)
            {
                List<string> missing = new List<string>();
                if (!hasOverrideFlag) { missing.Add(OverrideUnityServiceId); }
                if (!hasProjectId) { missing.Add(UnityProjectId); }
                if (!hasOrganizationId) { missing.Add(UnityProjectOrganizationId); }

                throw new Exception(
                    $"Incomplete Unity Services override: missing {string.Join(", ", missing)}. "
                    + $"Pass all of {OverrideUnityServiceId}, {UnityProjectId} and {UnityProjectOrganizationId}, "
                    + $"or none of them (or set {OverrideUnityServiceId}=false to disable the override).");
            }

            buildConfig.OverrideUnityServiceId = overrideUnityService;
            buildConfig.UnityProjectId = unityProjectId;
            buildConfig.UnityProjectOrganizationId = unityProjectOrganizationId;

            AdvancedProjectBuilder.LogMessage($"Unity Service Id: enabled={overrideUnityService}, ProjectId='{unityProjectId}', OrgId='{unityProjectOrganizationId}'");
        }

        internal static void SetBuildOptions(AdvancedProjectBuilderConfig buildConfig)
        {
            string buildOptionsRaw = GetParamValue(BuildOptionsParam);

            if (string.IsNullOrEmpty(buildOptionsRaw))
            {
                return;
            }

            string[] optionsParts = SplitParameter(buildOptionsRaw);
            BuildOptions finalOptions = BuildOptions.None;

            foreach (var part in optionsParts)
            {
                var trimmed = part.Trim();

                if (Enum.TryParse<BuildOptions>(trimmed, true, out BuildOptions parsedOption)
                    && Enum.IsDefined(typeof(BuildOptions), parsedOption))
                {
                    finalOptions |= parsedOption;
                }
                else
                {
                    // A typo'd option must fail the CLI build rather than being silently dropped.
                    throw new Exception($"Unknown build option: '{trimmed}'. Available options: {string.Join(", ", Enum.GetNames(typeof(BuildOptions)))}");
                }
            }

            buildConfig.BuildOptions = finalOptions;
            AdvancedProjectBuilder.LogMessage($"BuildOptions: '{finalOptions}'");
        }

        #endregion

        #region Platform-Specific Configuration

        /// <summary>
        /// Updates Android-specific build configuration.
        /// </summary>
        private static void UpdateAndroidBuildConfig(AdvancedProjectBuilderConfig buildConfig)
        {
            if (TryGetBoolParam(AndroidBuildAppBundle, out var useAppBundle))
            {
                buildConfig.UseAppBundle = useAppBundle;
                AdvancedProjectBuilder.LogMessage($"UseAppBundle: '{useAppBundle}'");
            }

            if (TryGetBoolParam(AndroidSplitAppBinary, out var splitBinary))
            {
                buildConfig.SplitApplicationBinary = splitBinary;
                AdvancedProjectBuilder.LogMessage($"SplitApplicationBinary: '{splitBinary}'");
            }

            ConfigureAndroidKeystore(buildConfig);
        }

        /// <summary>
        /// Configures Android keystore settings.
        /// </summary>
        internal static void ConfigureAndroidKeystore(AdvancedProjectBuilderConfig buildConfig)
        {
            bool hasUseKeystoreOverride = TryGetBoolParam(AndroidUseKeystore, out var useKeystore);
            if (hasUseKeystoreOverride)
            {
                buildConfig.UseKeystore = useKeystore;
                AdvancedProjectBuilder.LogMessage($"UseKeystore: '{useKeystore}'");

                if (!useKeystore)
                {
                    return;
                }
            }

            string keystorePath = GetParamValue(AndroidKeystorePath);
            string keystorePass = GetParamValue(AndroidKeystorePass);
            string keyaliasName = GetParamValue(AndroidKeyaliasName);
            string keyaliasPass = GetParamValue(AndroidKeyaliasPass);

            // Each value is applied individually: passwords may come from the
            // ANDROID_KEYSTORE_PASS / ANDROID_KEYALIAS_PASS environment variables instead
            // (resolved at build time), so requiring all four CLI arguments together is wrong.
            if (!string.IsNullOrEmpty(keystorePath)) { buildConfig.AndroidKeystorePath = keystorePath; }
            if (!string.IsNullOrEmpty(keystorePass)) { buildConfig.AndroidKeystorePass = keystorePass; }
            if (!string.IsNullOrEmpty(keyaliasName)) { buildConfig.AndroidKeyaliasName = keyaliasName; }
            if (!string.IsNullOrEmpty(keyaliasPass)) { buildConfig.AndroidKeyaliasPass = keyaliasPass; }

            if (!string.IsNullOrEmpty(keystorePath) || !string.IsNullOrEmpty(keystorePass)
                || !string.IsNullOrEmpty(keyaliasName) || !string.IsNullOrEmpty(keyaliasPass))
            {
                AdvancedProjectBuilder.LogMessage("Android keystore configuration applied from command line.");
            }
        }

        /// <summary>
        /// Updates iOS-specific build configuration.
        /// </summary>
        private static void UpdateIosBuildConfig(AdvancedProjectBuilderConfig buildConfig)
        {
            var appleDeveloperTeamId = GetParamValue(AppleDeveloperTeamID);

            if (!string.IsNullOrEmpty(appleDeveloperTeamId))
            {
                buildConfig.EnableAutomaticSigning = true;
                buildConfig.AppleDeveloperTeamID = appleDeveloperTeamId;
                AdvancedProjectBuilder.LogMessage($"EnableAutomaticSigning: TeamID='{appleDeveloperTeamId}'");
            }

            if (TryGetBoolParam(AppleBuildCocoaPods, out var buildCocoaPods))
            {
                buildConfig.BuildCocoaPods = buildCocoaPods;
                AdvancedProjectBuilder.LogMessage($"BuildCocoaPods: '{buildCocoaPods}'");
            }
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Attempts to parse a boolean parameter.
        /// </summary>
        internal static bool TryGetBoolParam(string paramName, out bool result)
        {
            string paramValue = GetParamValue(paramName);

            if (string.IsNullOrEmpty(paramValue))
            {
                result = false;
                return false;
            }

            if (bool.TryParse(paramValue, out result))
            {
                return true;
            }

            // Present-but-unparseable is a CI mistake, not "unset": fail rather than silently
            // ignoring the flag. (A missing parameter still returns false above without throwing.)
            throw new Exception($"Invalid boolean value for '{paramName}': '{paramValue}'. Expected 'true' or 'false'.");
        }

        /// <summary>
        /// Splits a parameter string using the configured separator.
        /// </summary>
        internal static string[] SplitParameter(string parameter)
        {
            if (string.IsNullOrEmpty(parameter))
            {
                return Array.Empty<string>();
            }

            return parameter
                  .Split(new[] { ArgumentSplitSign }, StringSplitOptions.RemoveEmptyEntries)
                  .Select(s => s.Trim())
                  .Where(s => !string.IsNullOrEmpty(s))
                  .ToArray();
        }

        #endregion
    }
}
