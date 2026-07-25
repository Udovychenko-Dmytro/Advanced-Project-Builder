// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// EditMode round-trip test for ProjectSettingsSnapshot.
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    /// <summary>
    /// Round-trip test for <c>ProjectSettingsSnapshot</c>: capture the current Player/Project
    /// settings, mutate every tracked field, restore, and assert each field returned to its
    /// original value. This is the most fragile part of the tool — a build that fails to restore
    /// permanently corrupts the user's project settings — and adding a config field without
    /// wiring it into Capture/Restore is an easy mistake this test is designed to catch.
    ///
    /// The test mutates the REAL project settings, so every original value is restored in a
    /// finally block, guaranteeing the project is left untouched even if an assertion fails.
    /// </summary>
    public class ProjectSettingsSnapshotTests
    {
        private const BuildTarget TestTarget = BuildTarget.Android;

        private static NamedBuildTarget TestNamedTarget =>
            NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(TestTarget));

        // ---- Cloud IDs live in ProjectSettings.asset and are read/written via SerializedObject. ----

        private readonly struct CloudIds
        {
            public readonly string ProjectId;
            public readonly string OrganizationId;
            public readonly string ProjectName;

            public CloudIds(string projectId, string organizationId, string projectName)
            {
                ProjectId      = projectId;
                OrganizationId = organizationId;
                ProjectName    = projectName;
            }
        }

        private static SerializedObject LoadProjectSettings()
        {
            return new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(AdvancedProjectBuilderSettings.ProjectSettingsPath)[0]);
        }

        private static CloudIds ReadCloudIds()
        {
            SerializedObject so = LoadProjectSettings();
            return new CloudIds(
                so.FindProperty(AdvancedProjectBuilderSettings.CloudProjectIDProperty).stringValue,
                so.FindProperty(AdvancedProjectBuilderSettings.CloudOrganizationIDProperty).stringValue,
                so.FindProperty(AdvancedProjectBuilderSettings.CloudProjectNameProperty).stringValue);
        }

        private static void WriteCloudIds(CloudIds ids)
        {
            SerializedObject so = LoadProjectSettings();
            so.FindProperty(AdvancedProjectBuilderSettings.CloudProjectIDProperty).stringValue      = ids.ProjectId;
            so.FindProperty(AdvancedProjectBuilderSettings.CloudOrganizationIDProperty).stringValue = ids.OrganizationId;
            so.FindProperty(AdvancedProjectBuilderSettings.CloudProjectNameProperty).stringValue    = ids.ProjectName;
            so.ApplyModifiedProperties();
        }

        // ---- Full tracked-field state (excluding module-dependent macOS createXcodeProject). ----

        private sealed class State
        {
            public string   ProductName;
            public string   AppIdentifier;
            public string   BundleVersion;
            public CloudIds Cloud;
            public int      AndroidBundleVersionCode;
            public bool     AndroidBuildAppBundle;
            public bool     AndroidExportProject;
            public bool     AndroidUseApkExpansionFiles;
            public bool     AndroidUseCustomKeystore;
            public string   AndroidKeystoreName;
            public string   AndroidKeystorePass;
            public string   AndroidKeyaliasName;
            public string   AndroidKeyaliasPass;
            public string   IosBuildNumber;
            public bool     AppleAutomaticSigning;
            public string   AppleDeveloperTeamId;
            public string   MacosBuildNumber;
        }

        private static State ReadState()
        {
            return new State
            {
                ProductName                 = PlayerSettings.productName,
                AppIdentifier               = PlayerSettings.GetApplicationIdentifier(TestNamedTarget),
                BundleVersion               = PlayerSettings.bundleVersion,
                Cloud                       = ReadCloudIds(),
                AndroidBundleVersionCode    = PlayerSettings.Android.bundleVersionCode,
                AndroidBuildAppBundle       = EditorUserBuildSettings.buildAppBundle,
                AndroidExportProject        = EditorUserBuildSettings.exportAsGoogleAndroidProject,
                AndroidUseApkExpansionFiles = PlayerSettings.Android.useAPKExpansionFiles,
                AndroidUseCustomKeystore    = PlayerSettings.Android.useCustomKeystore,
                AndroidKeystoreName         = PlayerSettings.Android.keystoreName,
                AndroidKeystorePass         = PlayerSettings.Android.keystorePass,
                AndroidKeyaliasName         = PlayerSettings.Android.keyaliasName,
                AndroidKeyaliasPass         = PlayerSettings.Android.keyaliasPass,
                IosBuildNumber              = PlayerSettings.iOS.buildNumber,
                AppleAutomaticSigning       = PlayerSettings.iOS.appleEnableAutomaticSigning,
                AppleDeveloperTeamId        = PlayerSettings.iOS.appleDeveloperTeamID,
                MacosBuildNumber            = PlayerSettings.macOS.buildNumber,
            };
        }

        private static void WriteState(State s)
        {
            PlayerSettings.productName           = s.ProductName;
            PlayerSettings.SetApplicationIdentifier(TestNamedTarget, s.AppIdentifier);
            PlayerSettings.bundleVersion         = s.BundleVersion;
            WriteCloudIds(s.Cloud);
            PlayerSettings.Android.bundleVersionCode    = s.AndroidBundleVersionCode;
            EditorUserBuildSettings.buildAppBundle      = s.AndroidBuildAppBundle;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = s.AndroidExportProject;
            PlayerSettings.Android.useAPKExpansionFiles = s.AndroidUseApkExpansionFiles;
            PlayerSettings.Android.useCustomKeystore    = s.AndroidUseCustomKeystore;
            PlayerSettings.Android.keystoreName         = s.AndroidKeystoreName;
            PlayerSettings.Android.keystorePass         = s.AndroidKeystorePass;
            PlayerSettings.Android.keyaliasName         = s.AndroidKeyaliasName;
            PlayerSettings.Android.keyaliasPass         = s.AndroidKeyaliasPass;
            PlayerSettings.iOS.buildNumber                 = s.IosBuildNumber;
            PlayerSettings.iOS.appleEnableAutomaticSigning = s.AppleAutomaticSigning;
            PlayerSettings.iOS.appleDeveloperTeamID        = s.AppleDeveloperTeamId;
            PlayerSettings.macOS.buildNumber = s.MacosBuildNumber;
        }

        private static void AssertStatesEqual(State expected, State actual)
        {
            Assert.AreEqual(expected.ProductName,                 actual.ProductName,                 "productName");
            Assert.AreEqual(expected.AppIdentifier,               actual.AppIdentifier,               "applicationIdentifier");
            Assert.AreEqual(expected.BundleVersion,               actual.BundleVersion,               "bundleVersion");
            Assert.AreEqual(expected.Cloud.ProjectId,             actual.Cloud.ProjectId,             "cloudProjectId");
            Assert.AreEqual(expected.Cloud.OrganizationId,        actual.Cloud.OrganizationId,        "organizationId");
            Assert.AreEqual(expected.Cloud.ProjectName,           actual.Cloud.ProjectName,           "projectName");
            Assert.AreEqual(expected.AndroidBundleVersionCode,    actual.AndroidBundleVersionCode,    "android.bundleVersionCode");
            Assert.AreEqual(expected.AndroidBuildAppBundle,       actual.AndroidBuildAppBundle,       "buildAppBundle");
            Assert.AreEqual(expected.AndroidExportProject,        actual.AndroidExportProject,        "exportAsGoogleAndroidProject");
            Assert.AreEqual(expected.AndroidUseApkExpansionFiles, actual.AndroidUseApkExpansionFiles, "android.useAPKExpansionFiles");
            Assert.AreEqual(expected.AndroidUseCustomKeystore,    actual.AndroidUseCustomKeystore,    "android.useCustomKeystore");
            Assert.AreEqual(expected.AndroidKeystoreName,         actual.AndroidKeystoreName,         "android.keystoreName");
            Assert.AreEqual(expected.AndroidKeystorePass,         actual.AndroidKeystorePass,         "android.keystorePass");
            Assert.AreEqual(expected.AndroidKeyaliasName,         actual.AndroidKeyaliasName,         "android.keyaliasName");
            Assert.AreEqual(expected.AndroidKeyaliasPass,         actual.AndroidKeyaliasPass,         "android.keyaliasPass");
            Assert.AreEqual(expected.IosBuildNumber,              actual.IosBuildNumber,              "ios.buildNumber");
            Assert.AreEqual(expected.AppleAutomaticSigning,       actual.AppleAutomaticSigning,       "ios.appleEnableAutomaticSigning");
            Assert.AreEqual(expected.AppleDeveloperTeamId,        actual.AppleDeveloperTeamId,        "ios.appleDeveloperTeamID");
            Assert.AreEqual(expected.MacosBuildNumber,            actual.MacosBuildNumber,            "macOS.buildNumber");
        }

        private static State Mutate(State s)
        {
            return new State
            {
                ProductName                 = s.ProductName + "_apbTest",
                AppIdentifier               = "com.apbtest.snapshot.mutated",
                BundleVersion               = "9.9.9-apbtest",
                Cloud                       = new CloudIds("apb-test-proj", "apb-test-org", "apb-test-name"),
                AndroidBundleVersionCode    = s.AndroidBundleVersionCode + 424242,
                AndroidBuildAppBundle       = !s.AndroidBuildAppBundle,
                AndroidExportProject        = !s.AndroidExportProject,
                AndroidUseApkExpansionFiles = !s.AndroidUseApkExpansionFiles,
                AndroidUseCustomKeystore    = !s.AndroidUseCustomKeystore,
                AndroidKeystoreName         = "apb-test-keystore.keystore",
                AndroidKeystorePass         = "apb-test-keystore-pass",
                AndroidKeyaliasName         = "apb-test-alias",
                AndroidKeyaliasPass         = "apb-test-alias-pass",
                IosBuildNumber              = "4242",
                AppleAutomaticSigning       = !s.AppleAutomaticSigning,
                AppleDeveloperTeamId        = "APBTEST42",
                MacosBuildNumber            = "4242",
            };
        }

        [Test]
        public void Snapshot_CaptureMutateRestore_RoundTripsEveryTrackedField()
        {
            State original = ReadState();

            try
            {
                ProjectSettingsSnapshot snapshot = ProjectSettingsSnapshot.Capture(TestTarget);

                State mutated = Mutate(original);
                WriteState(mutated);

                // Sanity: confirm the mutation actually took, so the round-trip below is meaningful.
                State afterMutation = ReadState();
                Assert.AreNotEqual(original.AppIdentifier, afterMutation.AppIdentifier, "mutation of applicationIdentifier did not take");

                snapshot.Restore();

                State afterRestore = ReadState();
                AssertStatesEqual(original, afterRestore);
            }
            finally
            {
                // Defensive: guarantee the real project is left exactly as we found it,
                // even if Capture/Restore is broken or an assertion above threw.
                WriteState(original);
            }
        }
    }
}
