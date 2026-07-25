#if UNITY_EDITOR

using UnityEditor;
using UnityEditor.Build;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// Captures the global Player/Project settings the builder mutates and restores them
    /// after the build, so a build does not permanently change the project state.
    /// The active build target is intentionally NOT restored — switching back is expensive.
    /// </summary>
    public sealed class ProjectSettingsSnapshot
    {
        // Null when the captured target group has no NamedBuildTarget (Unknown / obsolete
        // platforms). In that case the application identifier is neither captured nor restored,
        // because there is no group-scoped value to read or write.
        private NamedBuildTarget? m_namedBuildTarget;

        private string m_productName;
        private string m_applicationIdentifier;
        private string m_bundleVersion;

        private string m_cloudProjectId;
        private string m_cloudOrganizationId;
        private string m_cloudProjectName;

        private int    m_androidBundleVersionCode;
        private bool   m_androidBuildAppBundle;
        private bool   m_androidExportProject;
        private bool   m_androidUseApkExpansionFiles;
        private bool   m_androidUseCustomKeystore;
        private string m_androidKeystoreName;
        private string m_androidKeystorePass;
        private string m_androidKeyaliasName;
        private string m_androidKeyaliasPass;

        private string m_iosBuildNumber;
        private bool   m_appleAutomaticSigning;
        private string m_appleDeveloperTeamId;

        private string m_macosBuildNumber;
        private bool?  m_macosCreateXcodeProject;

        private ProjectSettingsSnapshot()
        {
        }

        public static ProjectSettingsSnapshot Capture(BuildTarget buildTarget)
        {
            ProjectSettingsSnapshot snapshot = new ProjectSettingsSnapshot();

            BuildTargetGroup targetGroup = BuildPipeline.GetBuildTargetGroup(buildTarget);

            snapshot.m_productName = PlayerSettings.productName;

            if (AdvancedProjectBuilderUtility.TryGetNamedBuildTarget(targetGroup, out NamedBuildTarget namedBuildTarget))
            {
                snapshot.m_namedBuildTarget      = namedBuildTarget;
                snapshot.m_applicationIdentifier = PlayerSettings.GetApplicationIdentifier(namedBuildTarget);
            }

            snapshot.m_bundleVersion = PlayerSettings.bundleVersion;

            SerializedObject projectSettings = LoadProjectSettings();
            snapshot.m_cloudProjectId      = projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudProjectIDProperty).stringValue;
            snapshot.m_cloudOrganizationId = projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudOrganizationIDProperty).stringValue;
            snapshot.m_cloudProjectName    = projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudProjectNameProperty).stringValue;

            snapshot.m_androidBundleVersionCode    = PlayerSettings.Android.bundleVersionCode;
            snapshot.m_androidBuildAppBundle       = EditorUserBuildSettings.buildAppBundle;
            snapshot.m_androidExportProject        = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            snapshot.m_androidUseApkExpansionFiles = PlayerSettings.Android.useAPKExpansionFiles;
            snapshot.m_androidUseCustomKeystore    = PlayerSettings.Android.useCustomKeystore;
            snapshot.m_androidKeystoreName         = PlayerSettings.Android.keystoreName;
            snapshot.m_androidKeystorePass         = PlayerSettings.Android.keystorePass;
            snapshot.m_androidKeyaliasName         = PlayerSettings.Android.keyaliasName;
            snapshot.m_androidKeyaliasPass         = PlayerSettings.Android.keyaliasPass;

            snapshot.m_iosBuildNumber        = PlayerSettings.iOS.buildNumber;
            snapshot.m_appleAutomaticSigning = PlayerSettings.iOS.appleEnableAutomaticSigning;
            snapshot.m_appleDeveloperTeamId  = PlayerSettings.iOS.appleDeveloperTeamID;

            snapshot.m_macosBuildNumber        = PlayerSettings.macOS.buildNumber;
            snapshot.m_macosCreateXcodeProject = StandaloneOSXExtension.GetCreateXcodeProject();

            return snapshot;
        }

        public void Restore()
        {
            PlayerSettings.productName = m_productName;

            if (m_namedBuildTarget.HasValue)
            {
                PlayerSettings.SetApplicationIdentifier(
                    m_namedBuildTarget.Value, m_applicationIdentifier);
            }

            PlayerSettings.bundleVersion = m_bundleVersion;

            SerializedObject projectSettings = LoadProjectSettings();
            projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudProjectIDProperty).stringValue      = m_cloudProjectId;
            projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudOrganizationIDProperty).stringValue = m_cloudOrganizationId;
            projectSettings.FindProperty(AdvancedProjectBuilderSettings.CloudProjectNameProperty).stringValue    = m_cloudProjectName;
            projectSettings.ApplyModifiedProperties();

            PlayerSettings.Android.bundleVersionCode    = m_androidBundleVersionCode;
            EditorUserBuildSettings.buildAppBundle      = m_androidBuildAppBundle;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = m_androidExportProject;
            PlayerSettings.Android.useAPKExpansionFiles = m_androidUseApkExpansionFiles;
            PlayerSettings.Android.useCustomKeystore    = m_androidUseCustomKeystore;
            PlayerSettings.Android.keystoreName         = m_androidKeystoreName;
            PlayerSettings.Android.keystorePass         = m_androidKeystorePass;
            PlayerSettings.Android.keyaliasName         = m_androidKeyaliasName;
            PlayerSettings.Android.keyaliasPass         = m_androidKeyaliasPass;

            PlayerSettings.iOS.buildNumber                 = m_iosBuildNumber;
            PlayerSettings.iOS.appleEnableAutomaticSigning = m_appleAutomaticSigning;
            PlayerSettings.iOS.appleDeveloperTeamID        = m_appleDeveloperTeamId;

            PlayerSettings.macOS.buildNumber = m_macosBuildNumber;

            if (m_macosCreateXcodeProject.HasValue)
            {
                StandaloneOSXExtension.SetCreateXcodeProject(m_macosCreateXcodeProject.Value);
            }

            AdvancedProjectBuilder.LogMessage("Restored Player Settings to their pre-build values.");
        }

        private static SerializedObject LoadProjectSettings()
        {
            return new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(AdvancedProjectBuilderSettings.ProjectSettingsPath)[0]);
        }
    }
}

#endif
