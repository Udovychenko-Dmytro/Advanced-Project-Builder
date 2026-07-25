using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using Object = UnityEngine.Object;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public partial class AdvancedProjectBuilderConfig
    {
        public bool CreateXcodeProject;
    }

    public class StandaloneOSXExtension : IPlatformSpecifics, IArchivePathProvider
    {
        private SerializedProperty m_createXcodeProject;
        private SerializedProperty m_enableAutomaticSigning;
        private SerializedProperty m_appleDeveloperTeamID;

        public void ReadPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
            m_createXcodeProject     = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.CreateXcodeProject));
            m_enableAutomaticSigning = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.EnableAutomaticSigning));
            m_appleDeveloperTeamID   = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.AppleDeveloperTeamID));
        }

        public void DrawPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
            EditorGUILayout.LabelField("StandaloneOSX Settings", EditorStyles.boldLabel);

            EditorGUILayout.PropertyField(m_createXcodeProject, new GUIContent("Create Xcode Project"));
            EditorGUILayout.PropertyField(m_enableAutomaticSigning, new GUIContent("Enable Automatic Signing"));

            if (m_enableAutomaticSigning.boolValue)
            {
                EditorGUILayout.PropertyField(m_appleDeveloperTeamID, new GUIContent("Apple Developer Team ID"));
            }
        }

        public void SetPlatformSpecifics(AdvancedProjectBuilderConfig config)
        {
            SetCreateXcodeProject(config.CreateXcodeProject);
            AdvancedProjectBuilder.LogMessage($"Set createXcodeProject: {config.CreateXcodeProject}");

            // The generated macOS Xcode project reads the signing team from the same
            // appleDeveloperTeamID Player Setting that iOS uses.
            PlayerSettings.iOS.appleEnableAutomaticSigning = config.EnableAutomaticSigning;

            AdvancedProjectBuilder.LogMessage($"Set appleEnableAutomaticSigning: {config.EnableAutomaticSigning}");

            if (config.EnableAutomaticSigning)
            {
                PlayerSettings.iOS.appleDeveloperTeamID = config.AppleDeveloperTeamID;
                AdvancedProjectBuilder.LogMessage($"Set appleDeveloperTeamID: {config.AppleDeveloperTeamID}");
            }
        }
        public void OnPostprocessBuild(BuildPlayerOptions buildPlayerOptions, BuildReport report, AdvancedProjectBuilderConfig config)
        {

        }

        public string PrepareArchivePath(string originalPath, BuildReport report)
        {
            // For macOS, the original path is typically fine as it's usually a .app bundle
            return originalPath;
        }

        // UnityEditor.OSXStandalone.UserBuildSettings ships with the Mac build support
        // module, so it can't be referenced at compile time — resolve it via reflection.
        private static PropertyInfo CreateXcodeProjectProperty =>
            AppDomain.CurrentDomain.GetAssemblies()
                     .Select(assembly => assembly.GetType("UnityEditor.OSXStandalone.UserBuildSettings"))
                     .FirstOrDefault(type => type != null)
                     ?.GetProperty("createXcodeProject", BindingFlags.Public | BindingFlags.Static);

        /// <summary>
        /// Returns the current createXcodeProject value, or null when the Mac build
        /// support module is not installed.
        /// </summary>
        public static bool? GetCreateXcodeProject()
        {
            return (bool?)CreateXcodeProjectProperty?.GetValue(null);
        }

        public static void SetCreateXcodeProject(bool value)
        {
            PropertyInfo property = CreateXcodeProjectProperty;

            if (property != null)
            {
                property.SetValue(null, value);
            }
            else if (value)
            {
                AdvancedProjectBuilder.LogWarning("Mac build support module is not installed — 'Create Xcode Project' is ignored.");
            }
        }
    }
}
