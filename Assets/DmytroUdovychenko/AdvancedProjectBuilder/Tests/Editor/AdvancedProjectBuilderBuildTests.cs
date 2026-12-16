// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// EditMode tests for build-entry validation (no real player build is triggered).
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.TestTools;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    /// <summary>
    /// Validates the early guard in <c>AdvancedProjectBuilder.PrepareBuild</c>: an empty build
    /// path is rejected before any build machinery runs (platform switch, settings snapshot,
    /// BuildPipeline). Command-line builds throw (so CI fails); GUI builds abort internally and
    /// suppress that exception at the public boundary after logging. No real player build is
    /// produced because the guard returns first.
    /// </summary>
    public class AdvancedProjectBuilderBuildTests
    {
        [Test]
        public void ReleaseVersion_Is130()
        {
            // Deliberately reflective, unlike every other test here: Version is a const, so a
            // direct comparison would be folded at compile time on both sides and assert nothing.
            // Reading the emitted metadata is what Tools/release/ImportSmokeVerifier.cs does.
            FieldInfo version = typeof(AdvancedProjectBuilderSettings).GetField(
                nameof(AdvancedProjectBuilderSettings.Version), BindingFlags.Public | BindingFlags.Static);

            Assert.IsNotNull(version, "Public release version constant was not found.");
            Assert.AreEqual("1.4.0", version.GetRawConstantValue());
        }

        private static AdvancedProjectBuilderConfig CreateConfig(bool isCommandLineBuild)
        {
            var config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            config.IsCommandLineBuild = isCommandLineBuild;
            // BuildPath is left null (empty) on purpose to hit the guard.
            return config;
        }

        private static string[] ValidatePreflight(AdvancedProjectBuilderConfig config)
        {
            return BuildPreflightValidator.Validate(config).ToArray();
        }

        private static AdvancedProjectBuilderConfig CreateValidConfigForCurrentTarget()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = target;

            string extension;
            switch (target)
            {
                case BuildTarget.Android:
                    extension = ".apk";
                    break;
                case BuildTarget.StandaloneOSX:
                    extension = ".app";
                    break;
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    extension = ".exe";
                    break;
                case BuildTarget.StandaloneLinux64:
                    extension = ".x86_64";
                    break;
                default:
                    extension = string.Empty;
                    break;
            }

            config.BuildPath = Path.Combine(Path.GetTempPath(), "apb-preflight", "Game" + extension);
            return config;
        }

        [Test]
        public void Build_EmptyPath_CommandLine_Throws()
        {
            // FailBuild logs the error before throwing, so the error must be expected even
            // though the build also throws — the test runner fails on any unhandled error log.
            LogAssert.Expect(LogType.Error, new Regex("Build path is empty"));

            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);

            var ex = Assert.Throws<BuildFailedException>(() => AdvancedProjectBuilder.Build(config));
            StringAssert.Contains("Build path is empty", ex.Message);
        }

        [Test]
        public void Build_EmptyPath_Gui_LogsErrorWithoutThrowing()
        {
            // GUI (non-CLI) builds must not leak the internal abort exception. Expect the error
            // so the test runner does not treat the logged error as a failure.
            LogAssert.Expect(LogType.Error, new Regex("Build path is empty"));

            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: false);

            AdvancedProjectBuilder.BuildOutcome outcome = AdvancedProjectBuilder.BuildOutcome.Succeeded;
            Assert.DoesNotThrow(() => outcome = AdvancedProjectBuilder.Build(config));

            // The window relies on this to decide whether to open a "Build failed" dialog.
            Assert.AreEqual(AdvancedProjectBuilder.BuildOutcome.Failed, outcome);
        }

        [Test]
        public void Build_NullConfig_ReportsFailureWithoutThrowing()
        {
            LogAssert.Expect(LogType.Error, new Regex("Export settings are not specified"));

            Assert.AreEqual(AdvancedProjectBuilder.BuildOutcome.Failed, AdvancedProjectBuilder.Build(null));
        }

        [Test]
        public void FailBuild_Gui_ThrowsInternalAbort()
        {
            // Platform extensions call FailBuild below the public GUI boundary. It must throw
            // there so BuildPlayer cannot continue with stale or incomplete settings.
            LogAssert.Expect(LogType.Error, new Regex("stop-before-build-player"));

            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: false);
            var ex = Assert.Throws<BuildFailedException>(
                () => AdvancedProjectBuilder.FailBuild(config, "stop-before-build-player"));
            StringAssert.Contains("stop-before-build-player", ex.Message);
        }

        /// <summary>
        /// Compile-time double for a third-party platform implementation: it implements
        /// <see cref="IPlatformSpecifics"/> and nothing else. If a member is ever added to that
        /// interface, this class stops compiling and the whole test assembly fails — exactly the
        /// breakage a third-party implementor would hit. Optional capabilities must go into
        /// separate interfaces such as <see cref="IArchivePathProvider"/> instead.
        /// </summary>
        private sealed class MinimalPlatformSpecifics : IPlatformSpecifics
        {
            // UnityEngine.Object is spelled out: `Object` alone would bind to System.Object here
            // and produce a misleading CS0535 about an unimplemented interface member.
            public void ReadPlatformSpecifics(SerializedObject serializedObject, UnityEngine.Object target) { }

            public void DrawPlatformSpecifics(SerializedObject serializedObject, UnityEngine.Object target) { }

            public void SetPlatformSpecifics(AdvancedProjectBuilderConfig config) { }

            public void OnPostprocessBuild(BuildPlayerOptions buildPlayerOptions, BuildReport report,
                AdvancedProjectBuilderConfig config) { }
        }

        [Test]
        public void PlatformInterface_ArchivePathProviderRemainsOptional()
        {
            // The double above is the real gate; this asserts the intent explicitly so a failure
            // reads as a contract break rather than a random compile error.
            Assert.IsNull(
                typeof(IPlatformSpecifics).GetMethod(nameof(IArchivePathProvider.PrepareArchivePath)),
                "Adding archive preparation to IPlatformSpecifics breaks existing third-party implementations.");
            Assert.IsNotNull(
                typeof(IArchivePathProvider).GetMethod(nameof(IArchivePathProvider.PrepareArchivePath)),
                "Archive-aware platform implementations need the optional extension point.");
            Assert.IsNotInstanceOf<IArchivePathProvider>(new MinimalPlatformSpecifics(),
                "A minimal implementation must not be forced to provide an archive path.");
        }

        [Test]
        public void Preflight_ValidConfiguration_HasNoErrors()
        {
            EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
            string originalProductName = PlayerSettings.productName;
            string originalBundleVersion = PlayerSettings.bundleVersion;
            int originalAndroidVersionCode = PlayerSettings.Android.bundleVersionCode;
            string originalIosBuildNumber = PlayerSettings.iOS.buildNumber;
            string originalMacBuildNumber = PlayerSettings.macOS.buildNumber;
            string scenePath = $"Assets/__apb_preflight_{Guid.NewGuid():N}.unity";

            try
            {
                // Copy the checked-in empty fixture instead of opening scenes. This keeps the
                // EditMode test hermetic even when Unity starts with an unsaved untitled scene.
                Assert.IsTrue(
                    AssetDatabase.CopyAsset(
                        "Assets/DmytroUdovychenko/AdvancedProjectBuilder/Examples/EmptyScene.unity",
                        scenePath),
                    "Failed to create the temporary preflight scene fixture.");

                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(scenePath, true),
                };
                PlayerSettings.productName = "ApbPreflightTest";
                PlayerSettings.bundleVersion = "1.0.0";
                PlayerSettings.Android.bundleVersionCode = 1;
                PlayerSettings.iOS.buildNumber = "1";
                PlayerSettings.macOS.buildNumber = "1";

                string[] errors = ValidatePreflight(CreateValidConfigForCurrentTarget());
                Assert.IsEmpty(errors, string.Join("\n", errors));
            }
            finally
            {
                EditorBuildSettings.scenes = originalScenes;
                PlayerSettings.productName = originalProductName;
                PlayerSettings.bundleVersion = originalBundleVersion;
                PlayerSettings.Android.bundleVersionCode = originalAndroidVersionCode;
                PlayerSettings.iOS.buildNumber = originalIosBuildNumber;
                PlayerSettings.macOS.buildNumber = originalMacBuildNumber;
                AssetDatabase.DeleteAsset(scenePath);
            }
        }

        [Test]
        public void LinuxPlatform_UsesArchiveAwareExtension()
        {
            IPlatformSpecifics platform =
                AdvancedProjectBuilderSettings.CreatePlatformSpecifics(BuildTarget.StandaloneLinux64);

            Assert.IsInstanceOf<LinuxExtension>(platform);
            Assert.IsInstanceOf<IArchivePathProvider>(platform,
                "Linux ZIPs must include the executable and its sibling data files.");
        }

        [Test]
        public void LinuxGuiBuild_UsesDedicatedPlayerDirectory()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: false);
            config.BuildTarget = BuildTarget.StandaloneLinux64;

            Assert.AreEqual(
                "/" + PlayerSettings.productName + ".x86_64",
                AdvancedProjectBuilder.GetFileExtension(config));
        }

        [Test]
        public void BuildPlayerOptions_UsesBuildOnlyExtraDefines()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            NamedBuildTarget namedTarget =
                NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target));
            string originalDefines = PlayerSettings.GetScriptingDefineSymbols(namedTarget);

            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = target;
            config.DefineSymbols = new[] { " APB_FIRST ", "", "APB_FIRST", "APB_SECOND" };

            BuildPlayerOptions options = AdvancedProjectBuilder.CreateBuildPlayerOptions(
                config, Path.Combine(Path.GetTempPath(), "player"));

            CollectionAssert.AreEqual(
                new[] { "APB_FIRST", "APB_SECOND" },
                options.extraScriptingDefines);
            Assert.AreEqual(
                originalDefines,
                PlayerSettings.GetScriptingDefineSymbols(namedTarget),
                "Preparing BuildPlayerOptions must not mutate Player Settings defines.");
        }

        [Test]
        public void Preflight_AndroidAab_RequiresAabExtension()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.UseAppBundle = true;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "wrong.apk");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("must end with '.aab'")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AndroidBuildNumber_MustBePositiveInteger()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.apk");
            config.BundleVersionNumber = "version-one";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("must be a positive integer")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AndroidApk_RejectsGradleProjectBuildOption()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.BuildOptions = BuildOptions.AcceptExternalModificationsToPlayer;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.apk");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(
                errors.Any(error => error.Contains("AcceptExternalModificationsToPlayer")),
                string.Join("\n", errors));
        }

        [TestCase("game")]
        [TestCase("game.release")]
        public void Preflight_LinuxCommandLineBuild_AllowsUnixExecutableName(string fileName)
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneLinux64;
            config.BuildPath = Path.Combine(Path.GetTempPath(), fileName);

            string[] errors = ValidatePreflight(config);
            Assert.IsFalse(errors.Any(error => error.Contains("Build path for")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_DefineSymbols_RejectsInvalidConditionalIdentifiers()
        {
            AdvancedProjectBuilderConfig config = CreateValidConfigForCurrentTarget();
            config.DefineSymbols = new[] { "GOOD_SYMBOL", "BAD SYMBOL", "1START", "true" };

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(
                errors.Any(error =>
                    error.Contains("BAD SYMBOL")
                    && error.Contains("1START")
                    && error.Contains("true")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_GuiProductAndVersion_RejectUnsafePathCharacters()
        {
            AdvancedProjectBuilderConfig config = CreateValidConfigForCurrentTarget();
            config.IsCommandLineBuild = false;
            config.OverrideProductName = true;
            config.ProductName = "Bad/Product";
            config.BuildVersion = "1:2";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.StartsWith("Product name")),
                string.Join("\n", errors));
            Assert.IsTrue(errors.Any(error => error.StartsWith("Build version")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AndroidCli_AllowsMetadataThatIsNotFilenameSafe()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.OverrideProductName = true;
            config.ProductName = "QA / Internal";
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.apk");
            config.BuildVersion = "1:2-channel";

            string[] errors = ValidatePreflight(config);
            Assert.IsFalse(errors.Any(error => error.StartsWith("Product name")),
                string.Join("\n", errors));
            Assert.IsFalse(errors.Any(error => error.StartsWith("Build version")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_WhitespaceBuildVersion_IsNotTreatedAsUnset()
        {
            AdvancedProjectBuilderConfig config = CreateValidConfigForCurrentTarget();
            config.BuildVersion = " ";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error == "Build version is empty."),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AndroidAab_RejectsVersionCodeAboveGooglePlayMaximum()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.UseAppBundle = true;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.aab");
            config.BundleVersionNumber = "2100000001";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("Google Play maximum")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AndroidBundleId_UsesApplicationIdRules()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.OverrideBundleId = true;
            config.BundleId = "com.9invalid.app";
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.apk");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.StartsWith("Android bundle ID")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AppleBundleId_UsesAllowedCharacterSet()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.OverrideBundleId = true;
            config.BundleId = "com.example_bad.app";
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.StartsWith("StandaloneOSX bundle ID")),
                string.Join("\n", errors));
        }

        [TestCase(" ABC ")]
        [TestCase("SHORT")]
        [TestCase("ABCDE1234-")]
        public void Preflight_AppleAutomaticSigning_RequiresValidTeamId(string teamId)
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.EnableAutomaticSigning = true;
            config.AppleDeveloperTeamID = teamId;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("exactly 10 alphanumeric")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_AppleBuildVersion_RejectsNonNumericMarketingVersion()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");
            config.BuildVersion = "release";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.StartsWith("macOS build version")),
                string.Join("\n", errors));
        }

        [TestCase("1")]
        [TestCase("1.2")]
        [TestCase("1.2.3")]
        public void Preflight_AppleBuildVersion_AllowsNumericComponents(string version)
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");
            config.BuildVersion = version;

            string[] errors = ValidatePreflight(config);
            Assert.IsFalse(errors.Any(error => error.StartsWith("macOS build version")),
                string.Join("\n", errors));
        }

        [TestCase("0")]
        [TestCase("10000")]
        [TestCase("1.100")]
        [TestCase("1.2.100")]
        [TestCase("1.2b0")]
        [TestCase("1.2fc256")]
        public void Preflight_AppleBuildNumber_RejectsOutOfRangeValues(string buildNumber)
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");
            config.BundleVersionNumber = buildNumber;

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.StartsWith("macOS build number")),
                string.Join("\n", errors));
        }

        [TestCase("1")]
        [TestCase("3.1.3b1")]
        [TestCase("0001.02.3fc255")]
        public void Preflight_AppleBuildNumber_AllowsDocumentedForms(string buildNumber)
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.app");
            config.BundleVersionNumber = buildNumber;

            string[] errors = ValidatePreflight(config);
            Assert.IsFalse(errors.Any(error => error.StartsWith("macOS build number")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_EnabledKeystore_RequiresExistingFileAndAlias()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = BuildTarget.Android;
            config.UseKeystore = true;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game.apk");
            config.AndroidKeystorePath =
                Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".keystore");
            config.AndroidKeyaliasName = string.Empty;

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("keystore file does not exist")),
                string.Join("\n", errors));
            Assert.IsTrue(errors.Any(error => error.Contains("key alias is empty")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_NoEnabledScenes_IsRejected()
        {
            EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
            try
            {
                EditorBuildSettings.scenes = new EditorBuildSettingsScene[0];
                string[] errors = ValidatePreflight(CreateValidConfigForCurrentTarget());

                Assert.IsTrue(errors.Any(error => error.Contains("No enabled scenes")),
                    string.Join("\n", errors));
            }
            finally
            {
                EditorBuildSettings.scenes = originalScenes;
            }
        }

        [Test]
        public void Preflight_InvalidBuildTarget_IsRejected()
        {
            AdvancedProjectBuilderConfig config = CreateConfig(isCommandLineBuild: true);
            config.BuildTarget = (BuildTarget)999;
            config.BuildPath = Path.Combine(Path.GetTempPath(), "game");

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("is invalid")),
                string.Join("\n", errors));
        }

        [Test]
        public void Preflight_BuildPath_RejectsSurroundingWhitespace()
        {
            AdvancedProjectBuilderConfig config = CreateValidConfigForCurrentTarget();
            config.BuildPath = " " + config.BuildPath + " ";

            string[] errors = ValidatePreflight(config);
            Assert.IsTrue(errors.Any(error => error.Contains("must not start or end with whitespace")),
                string.Join("\n", errors));
        }
    }
}
