// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// EditMode tests for the command-line argument parser.
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    /// <summary>
    /// EditMode tests for <c>AdvancedProjectBuilderCommandLine</c> argument parsing.
    /// The parsing helpers are <c>internal</c> and this assembly is a friend of
    /// <c>AdvancedProjectBuilder.Editor</c>, so they are called directly — renaming one
    /// breaks compilation instead of failing at run time.
    /// </summary>
    public class AdvancedProjectBuilderCommandLineTests
    {
        [TearDown]
        public void ClearCommandLineArguments()
        {
            // The argument dictionary is a static field on the tool. Resetting it keeps state
            // from leaking into tests that expect a parameter to be unset.
            AdvancedProjectBuilderCommandLine._commandLineArguments = null;
        }

        private static void SetCommandLineArguments(IReadOnlyDictionary<string, string> arguments)
        {
            AdvancedProjectBuilderCommandLine._commandLineArguments = arguments;
        }

        private static AdvancedProjectBuilderConfig CreateConfig()
        {
            return ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
        }

        // ---------- SplitParameter ----------

        [Test]
        public void SplitParameter_TrimsTokensAndDropsEmpties()
        {
            string[] result = AdvancedProjectBuilderCommandLine.SplitParameter("DEBUG; ENABLE_LOGS ;; FOO ; ");
            CollectionAssert.AreEqual(new[] { "DEBUG", "ENABLE_LOGS", "FOO" }, result);
        }

        [Test]
        public void SplitParameter_NullOrEmpty_ReturnsEmptyArray()
        {
            Assert.IsEmpty(AdvancedProjectBuilderCommandLine.SplitParameter(null));
            Assert.IsEmpty(AdvancedProjectBuilderCommandLine.SplitParameter(string.Empty));
        }

        // ---------- IsValidArgument ----------

        [Test]
        public void IsValidArgument_RequiresLeadingDashAndEquals()
        {
            Assert.IsTrue(AdvancedProjectBuilderCommandLine.IsValidArgument("-BUILD_PATH=/tmp/out.app"));
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsValidArgument("BUILD_PATH=/tmp/out.app"), "missing leading dash");
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsValidArgument("-BUILD_PATH"), "missing equals");
        }

        // ---------- ParseArgument ----------

        [Test]
        public void ParseArgument_SplitsOnFirstEquals_PreservingEqualsInValue()
        {
            var result = AdvancedProjectBuilderCommandLine.ParseArgument("-BUILD_DEFINES=A=B;C");
            Assert.AreEqual("BUILD_DEFINES", result.key);
            Assert.AreEqual("A=B;C", result.value);
        }

        [Test]
        public void ParseArgument_NoEquals_ReturnsNulls()
        {
            var result = AdvancedProjectBuilderCommandLine.ParseArgument("-BUILD_PATH");
            Assert.IsNull(result.key);
            Assert.IsNull(result.value);
        }

        // ---------- IsSensitiveParameter ----------

        [Test]
        public void IsSensitiveParameter_RejectsPasswordKeysButAllowsKeystorePathAndAlias()
        {
            Assert.IsTrue(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("ANDROID_KEYSTORE_PASS"));
            Assert.IsTrue(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("ANDROID_KEYALIAS_PASS"));

            // Not secrets, and a wrong keystore path is a common CI failure: masking these made
            // the build log useless for diagnosing it.
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("ANDROID_KEYSTORE_PATH"));
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("ANDROID_KEYALIAS_NAME"));
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("ANDROID_USE_KEYSTORE"));
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.IsSensitiveParameter("BUILD_PATH"));
        }

        // ---------- GetOrCreateBuildConfig ----------

        [Test]
        public void GetOrCreateBuildConfig_UnknownName_Throws()
        {
            var ex = Assert.Throws<Exception>(
                () => AdvancedProjectBuilderCommandLine.GetOrCreateBuildConfig("NoSuchConfig_ThisNameMustNotExist"));
            StringAssert.Contains("was not found", ex.Message);

            // A CI job that mistypes the name must be told what it could have passed instead.
            StringAssert.Contains("Available configurations:", ex.Message);
            foreach (AdvancedProjectBuilderConfig config in AdvancedProjectBuilderSettings.FindAllBuildToolSettings())
            {
                StringAssert.Contains(config.name, ex.Message);
            }
        }

        [Test]
        public void GetOrCreateBuildConfig_NoName_CreatesTransientCustomConfig()
        {
            AdvancedProjectBuilderConfig config = AdvancedProjectBuilderCommandLine.GetOrCreateBuildConfig(null);
            Assert.IsNotNull(config);
            Assert.AreEqual("Custom", config.name);
        }

        [Test]
        public void TryGetBuildConfigByName_DuplicateNames_Throws()
        {
            // Configs may live in sub-folders of Configs/, so two of them can legitimately end up
            // with the same asset name. Picking one arbitrarily would let CI build the wrong
            // configuration and still report success.
            const string sharedName = "__ApbDuplicateNameTest";
            string configFolder = AdvancedProjectBuilderSettings.GetConfigFolder();
            string firstFolder = $"{configFolder}/__apb_dup_a";
            string secondFolder = $"{configFolder}/__apb_dup_b";

            try
            {
                Assert.IsTrue(AdvancedProjectBuilderUtility.EnsureFoldersExist(firstFolder));
                Assert.IsTrue(AdvancedProjectBuilderUtility.EnsureFoldersExist(secondFolder));

                AssetDatabase.CreateAsset(CreateConfig(), $"{firstFolder}/{sharedName}.asset");
                AssetDatabase.CreateAsset(CreateConfig(), $"{secondFolder}/{sharedName}.asset");
                AssetDatabase.SaveAssets();

                var ex = Assert.Throws<Exception>(
                    () => AdvancedProjectBuilderCommandLine.TryGetBuildConfigByName(sharedName, out _));

                StringAssert.Contains("ambiguous", ex.Message);
                StringAssert.Contains(firstFolder, ex.Message);
                StringAssert.Contains(secondFolder, ex.Message);
            }
            finally
            {
                AssetDatabase.DeleteAsset(firstFolder);
                AssetDatabase.DeleteAsset(secondFolder);
                AssetDatabase.Refresh();
            }
        }

        [Test]
        public void TryGetBuildConfigByName_UniqueName_ResolvesTheConfig()
        {
            AdvancedProjectBuilderConfig expected =
                AdvancedProjectBuilderSettings.FindAllBuildToolSettings().FirstOrDefault();
            Assume.That(expected, Is.Not.Null, "The repository ships configuration presets to resolve.");

            Assert.IsTrue(AdvancedProjectBuilderCommandLine.TryGetBuildConfigByName(
                expected.name, out AdvancedProjectBuilderConfig resolved));
            Assert.AreSame(expected, resolved);
        }

        // ---------- GetParamValue / TryGetBoolParam (use the static args dictionary) ----------

        [Test]
        public void GetParamValue_ReturnsValueOrNull()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PATH", "/tmp/out.app" } });
            Assert.AreEqual("/tmp/out.app", AdvancedProjectBuilderCommandLine.GetParamValue("BUILD_PATH"));
            Assert.IsNull(AdvancedProjectBuilderCommandLine.GetParamValue("MISSING"));
        }

        [Test]
        public void TryGetBoolParam_ParsesBoolAndDefaultsToFalseWhenMissing()
        {
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "CREATE_ZIP", "true" },
                { "USE_BUNDLE", "false" },
            });

            Assert.IsTrue(AdvancedProjectBuilderCommandLine.TryGetBoolParam("CREATE_ZIP", out bool zip));
            Assert.IsTrue(zip);

            Assert.IsTrue(AdvancedProjectBuilderCommandLine.TryGetBoolParam("USE_BUNDLE", out bool bundle));
            Assert.IsFalse(bundle);

            // missing -> false (no error logged)
            Assert.IsFalse(AdvancedProjectBuilderCommandLine.TryGetBoolParam("MISSING", out _));
        }

        // ---------- Config-mutating setters (exercise the CLI -> config mapping) ----------

        [Test]
        public void SetBuildTarget_ValidPlatform_SetsTargetOnConfig()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PLATFORM", "Android" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetBuildTarget(config);

            Assert.AreEqual(BuildTarget.Android, config.BuildTarget);
        }

        [Test]
        public void SetBuildOptions_CombinesKnownFlags()
        {
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "BUILD_OPTION", "Development;ConnectWithProfiler" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetBuildOptions(config);

            Assert.AreEqual(BuildOptions.Development | BuildOptions.ConnectWithProfiler, config.BuildOptions);
        }

        [Test]
        public void SetDefines_AssignsSplitArrayToConfig()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_DEFINES", "DEBUG; ENABLE_LOGS ;;FOO" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetDefines(config);

            CollectionAssert.AreEqual(new[] { "DEBUG", "ENABLE_LOGS", "FOO" }, config.DefineSymbols);
        }

        [Test]
        public void SetProductName_SetsOverrideFlagAndValue()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PRODUCT_NAME", "MyGame" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetProductName(config);

            Assert.IsTrue(config.OverrideProductName);
            Assert.AreEqual("MyGame", config.ProductName);
        }

        [Test]
        public void SetBundleId_SetsOverrideFlagAndValue()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUNDLE_ID", "com.company.app" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetBundleId(config);

            Assert.IsTrue(config.OverrideBundleId);
            Assert.AreEqual("com.company.app", config.BundleId);
        }

        [Test]
        public void SetUnityServiceId_AllThreeProvided_AppliesOverride()
        {
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "UNITY_SERVICE_ID_OVERRIDE", "true" },
                { "UNITY_SERVICE_PROJECT_ID", "proj-123" },
                { "UNITY_SERVICE_ORGANIZATION_ID", "org-456" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetUnityServiceId(config);

            Assert.IsTrue(config.OverrideUnityServiceId);
            Assert.AreEqual("proj-123", config.UnityProjectId);
            Assert.AreEqual("org-456", config.UnityProjectOrganizationId);
        }

        [Test]
        public void SetUnityServiceId_IncompleteSet_Throws()
        {
            // Missing organization id. Skipping silently (the pre-1.3 behaviour) would hide a
            // mistyped CI variable name and ship a build pointing at the wrong Unity project.
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "UNITY_SERVICE_ID_OVERRIDE", "true" },
                { "UNITY_SERVICE_PROJECT_ID", "proj-123" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            var ex = Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetUnityServiceId(config));

            StringAssert.Contains("Incomplete Unity Services override", ex.Message);
            StringAssert.Contains("UNITY_SERVICE_ORGANIZATION_ID", ex.Message);
            Assert.IsFalse(config.OverrideUnityServiceId);
        }

        [Test]
        public void SetUnityServiceId_MissingOverrideFlag_Throws()
        {
            // The IDs were passed, so the override was clearly intended — a missing flag is the
            // same mistake as a missing ID.
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "UNITY_SERVICE_PROJECT_ID", "proj-123" },
                { "UNITY_SERVICE_ORGANIZATION_ID", "org-456" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            var ex = Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetUnityServiceId(config));

            StringAssert.Contains("UNITY_SERVICE_ID_OVERRIDE", ex.Message);
            Assert.IsFalse(config.OverrideUnityServiceId);
        }

        [Test]
        public void SetUnityServiceId_NothingProvided_IsSkipped()
        {
            // Not passing any of the three is not a mistake — the override is simply not wanted.
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PATH", "/tmp/out.apk" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            Assert.DoesNotThrow(() => AdvancedProjectBuilderCommandLine.SetUnityServiceId(config));

            Assert.IsFalse(config.OverrideUnityServiceId);
        }

        [Test]
        public void SetUnityServiceId_ExplicitlyDisabled_IsSkippedWithoutIds()
        {
            // Documented behaviour: passing the flag as "false" disables the override, and the
            // IDs are then irrelevant. Requiring them here would break existing pipelines.
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "UNITY_SERVICE_ID_OVERRIDE", "false" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            Assert.DoesNotThrow(() => AdvancedProjectBuilderCommandLine.SetUnityServiceId(config));

            Assert.IsFalse(config.OverrideUnityServiceId);
        }

        [Test]
        public void SetUnityServiceId_InvalidOverrideFlag_ThrowsEvenWhenIdsAreMissing()
        {
            // Strict validation must not depend on whether the other two parameters are set:
            // the flag is parsed before the completeness check, so a typo always fails the build.
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "UNITY_SERVICE_ID_OVERRIDE", "yes" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            var ex = Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetUnityServiceId(config));

            StringAssert.Contains("Invalid boolean value", ex.Message);
        }

        [Test]
        public void SetBuildPath_AssignsPathToConfig()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PATH", "/tmp/out.apk" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            AdvancedProjectBuilderCommandLine.SetBuildPath(config);

            Assert.AreEqual("/tmp/out.apk", config.BuildPath);
        }

        [Test]
        public void ConfigureAndroidKeystore_OverridesFieldsWithoutBooleanFlag()
        {
            SetCommandLineArguments(new Dictionary<string, string>
            {
                { "ANDROID_KEYSTORE_PATH", "/tmp/release.keystore" },
                { "ANDROID_KEYSTORE_PASS", "store-secret" },
                { "ANDROID_KEYALIAS_NAME", "release" },
                { "ANDROID_KEYALIAS_PASS", "alias-secret" },
            });

            AdvancedProjectBuilderConfig config = CreateConfig();
            config.UseKeystore = true;

            AdvancedProjectBuilderCommandLine.ConfigureAndroidKeystore(config);

            Assert.IsTrue(config.UseKeystore);
            Assert.AreEqual("/tmp/release.keystore", config.AndroidKeystorePath);
            Assert.AreEqual("store-secret", config.AndroidKeystorePass);
            Assert.AreEqual("release", config.AndroidKeyaliasName);
            Assert.AreEqual("alias-secret", config.AndroidKeyaliasPass);
        }

        // ---------- Strict CLI: explicitly invalid values must fail the build ----------

        [Test]
        public void SetBuildTarget_InvalidPlatform_Throws()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PLATFORM", "Andriod" } }); // typo

            AdvancedProjectBuilderConfig config = CreateConfig();
            var ex = Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetBuildTarget(config));
            StringAssert.Contains("Invalid BuildTarget", ex.Message);
        }

        [Test]
        public void SetBuildTarget_OutOfRangeNumeric_Throws()
        {
            // Enum.TryParse would accept "999" as a bogus target; Enum.IsDefined must reject it.
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_PLATFORM", "999" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetBuildTarget(config));
        }

        [Test]
        public void SetBuildOptions_UnknownToken_Throws()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "BUILD_OPTION", "Development;Nonsense" } });

            AdvancedProjectBuilderConfig config = CreateConfig();
            var ex = Assert.Throws<Exception>(() => AdvancedProjectBuilderCommandLine.SetBuildOptions(config));
            StringAssert.Contains("Unknown build option", ex.Message);
        }

        [Test]
        public void TryGetBoolParam_InvalidValue_Throws()
        {
            SetCommandLineArguments(new Dictionary<string, string> { { "CREATE_ZIP", "yes-please" } });

            var ex = Assert.Throws<Exception>(
                () => AdvancedProjectBuilderCommandLine.TryGetBoolParam("CREATE_ZIP", out _));
            StringAssert.Contains("Invalid boolean value", ex.Message);
        }
    }

    /// <summary>
    /// Tests for Android secret resolution. CLI uses explicit values → environment and must not
    /// read GUI state. GUI can use project-scoped EditorPrefs for asset-backed configurations.
    /// </summary>
    public class AndroidExtensionSecretTests
    {
        private const string TestEnvVar = "APB_TEST_SECRET_ENV";

        private static string ResolveSecret(string configValue, AdvancedProjectBuilderConfig config, string envVar)
        {
            return AndroidExtension.ResolveSecret(configValue, config, "TestSuffix", envVar);
        }

        [TearDown]
        public void ClearEnvVar()
        {
            Environment.SetEnvironmentVariable(TestEnvVar, null);
        }

        [Test]
        public void ResolveSecret_ConfigValueWinsOverEnvironment()
        {
            var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            Environment.SetEnvironmentVariable(TestEnvVar, "env-value");

            Assert.AreEqual("cli-value", ResolveSecret("cli-value", config, TestEnvVar));
        }

        [Test]
        public void ResolveSecret_FallsBackToEnvironmentVariable()
        {
            // A transient (non-asset) config has no EditorPrefs entry, so the env var wins.
            var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            Environment.SetEnvironmentVariable(TestEnvVar, "env-value");

            Assert.AreEqual("env-value", ResolveSecret(null, config, TestEnvVar));
        }

        [Test]
        public void ResolveSecret_CommandLine_IgnoresStaleEditorPrefs()
        {
            var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            config.IsCommandLineBuild = true;

            string assetPath = "Assets/__APB_SecretTest_" + Guid.NewGuid().ToString("N") + ".asset";
            AssetDatabase.CreateAsset(config, assetPath);

            string prefsKey = AndroidExtension.GetPrefsKey(config, "TestSuffix");

            try
            {
                EditorPrefs.SetString(prefsKey, "stale-gui-value");
                Environment.SetEnvironmentVariable(TestEnvVar, "ci-value");

                Assert.AreEqual("ci-value", ResolveSecret(null, config, TestEnvVar),
                    "Machine-local GUI state must never override a CI environment secret.");
            }
            finally
            {
                EditorPrefs.DeleteKey(prefsKey);
                AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void ResolveSecret_NothingProvided_ReturnsEmpty()
        {
            var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();

            Assert.AreEqual(string.Empty, ResolveSecret(null, config, TestEnvVar));
        }

        [Test]
        public void SetPlatformSpecifics_DisablesGradleProjectExport()
        {
            bool originalAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool originalExportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            bool originalExpansionFiles = AndroidExtension.SplitApplicationBinary;
            bool originalCustomKeystore = PlayerSettings.Android.useCustomKeystore;

            try
            {
                EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
                var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();

                new AndroidExtension().SetPlatformSpecifics(config);

                Assert.IsFalse(
                    EditorUserBuildSettings.exportAsGoogleAndroidProject,
                    "APK/AAB builds must not inherit the global Export Project toggle.");
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = originalAppBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = originalExportProject;
                AndroidExtension.SplitApplicationBinary = originalExpansionFiles;
                PlayerSettings.Android.useCustomKeystore = originalCustomKeystore;
            }
        }
    }
}
