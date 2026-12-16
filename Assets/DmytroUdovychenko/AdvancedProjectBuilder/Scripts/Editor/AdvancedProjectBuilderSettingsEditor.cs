// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// Author: Dmytro Udovychenko
// Contact: https://www.linkedin.com/in/dmytro-udovychenko/
// License: MIT
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using UnityEditor;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    [CustomEditor(typeof(AdvancedProjectBuilderConfig))]
    public class AdvancedProjectBuilderSettingsEditor : Editor
    {
        private SerializedProperty m_buildTarget;
        private bool platformOpen = true;

        private IPlatformSpecifics m_platformBase = new BasePlatformExtension();
        private IPlatformSpecifics m_platformSpecifics;
        private BuildTarget        m_lastBuildTarget = BuildTarget.NoTarget;

        private void OnEnable()
        {
            m_buildTarget = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.BuildTarget));

            m_platformBase.ReadPlatformSpecifics(serializedObject, target);

            RefreshPlatformSpecifics();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            // The Build Platform can change while the inspector is open; re-resolve the
            // platform extension so its serialized properties are never stale or null.
            RefreshPlatformSpecifics();

            m_platformBase.DrawPlatformSpecifics(serializedObject, target);
            if (m_platformSpecifics != null &&
                (m_lastBuildTarget == BuildTarget.Android || m_lastBuildTarget == BuildTarget.iOS ||
                 m_lastBuildTarget == BuildTarget.StandaloneOSX))
            {
                if (Section(ref platformOpen, AdvancedProjectBuilderWindow.TargetName(m_lastBuildTarget.ToString()) + " Settings"))
                    m_platformSpecifics.DrawPlatformSpecifics(serializedObject, target);
            }
            serializedObject.ApplyModifiedProperties();
        }

        internal static bool Section(ref bool open, string title)
        {
            GUILayout.Space(5);
            open = EditorGUILayout.BeginFoldoutHeaderGroup(open, title);
            EditorGUILayout.EndFoldoutHeaderGroup();
            return open;
        }

        private void RefreshPlatformSpecifics()
        {
            BuildTarget buildTarget = AdvancedProjectBuilderSettings.GetBuildTargetFromSerializedProperty(m_buildTarget);

            if (buildTarget == m_lastBuildTarget)
            {
                return;
            }

            m_lastBuildTarget   = buildTarget;
            m_platformSpecifics = AdvancedProjectBuilderSettings.CreatePlatformSpecifics(buildTarget);

            if (m_platformSpecifics != null)
            {
                m_platformSpecifics.ReadPlatformSpecifics(serializedObject, target);
            }
        }
    }
}