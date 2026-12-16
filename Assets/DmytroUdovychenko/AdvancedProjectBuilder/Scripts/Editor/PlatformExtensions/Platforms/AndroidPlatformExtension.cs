using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using Object = UnityEngine.Object;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public partial class AdvancedProjectBuilderConfig
    {
        public bool   UseAppBundle;
        public bool   SplitApplicationBinary;
        public bool   UseKeystore;
        public string AndroidKeystorePath;
        public string AndroidKeyaliasName;

        // Secrets are intentionally NOT serialized: config assets are committed to VCS.
        // They are set from CLI arguments, or resolved at build time from the machine-local
        // EditorPrefs (GUI flow) / environment variables (CI flow).
        [NonSerialized] public string AndroidKeystorePass;
        [NonSerialized] public string AndroidKeyaliasPass;
    }

    public class AndroidExtension : IPlatformSpecifics, IArchivePathProvider
    {
        private const string KeystorePassPrefsSuffix = "AndroidKeystorePass";
        private const string KeyaliasPassPrefsSuffix = "AndroidKeyaliasPass";
        private const string KeystorePassEnvVar      = "ANDROID_KEYSTORE_PASS";
        private const string KeyaliasPassEnvVar      = "ANDROID_KEYALIAS_PASS";

        // Keep the serialized setting and CLI flag stable across the Unity 6 API rename.
        internal static bool SplitApplicationBinary
        {
#if UNITY_6000_0_OR_NEWER
            get => PlayerSettings.Android.splitApplicationBinary;
            set => PlayerSettings.Android.splitApplicationBinary = value;
#else
            get => PlayerSettings.Android.useAPKExpansionFiles;
            set => PlayerSettings.Android.useAPKExpansionFiles = value;
#endif
        }

        private SerializedProperty m_useAppBundle;
        private SerializedProperty m_splitApplicationBinary;
        private SerializedProperty m_useKeystore;
        private SerializedProperty m_androidKeystorePath;
        private SerializedProperty m_androidKeyaliasName;

        public void ReadPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
            m_useAppBundle           = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.UseAppBundle));
            m_splitApplicationBinary = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.SplitApplicationBinary));

            m_useKeystore         = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.UseKeystore));
            m_androidKeystorePath = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.AndroidKeystorePath));
            m_androidKeyaliasName = serializedObject.FindProperty(nameof(AdvancedProjectBuilderConfig.AndroidKeyaliasName));
        }

        public void DrawPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
            EditorGUILayout.PropertyField(m_useAppBundle, new GUIContent("Build App Bundle (AAB)"));
            EditorGUILayout.PropertyField(m_splitApplicationBinary,  new GUIContent("Split Application Binary (OBB)"));
            GUILayout.Space(10);
            EditorGUILayout.PropertyField(m_useKeystore,  new GUIContent("Use Keystore"));

            if (m_useKeystore.boolValue)
            {
                EditorGUILayout.PropertyField(m_androidKeystorePath,  new GUIContent("Keystore Path"));
                EditorGUILayout.PropertyField(m_androidKeyaliasName,  new GUIContent("Keyalias Name"));
                DrawPasswordField(target, KeystorePassPrefsSuffix, "Keystore Pass");
                DrawPasswordField(target, KeyaliasPassPrefsSuffix, "Keyalias Pass");
                EditorGUILayout.HelpBox(
                    "Passwords are stored in the machine-local EditorPrefs — never in the config asset or version control. " +
                    $"In CI pass them via -{KeystorePassEnvVar} / -{KeyaliasPassEnvVar} arguments or the same-named environment variables.",
                    MessageType.Info);
            }
        }

        public void SetPlatformSpecifics(AdvancedProjectBuilderConfig config)
        {
            EditorUserBuildSettings.buildAppBundle      = config.UseAppBundle;
            // This builder's Android output contract is an APK/AAB file. Do not inherit the
            // global Build Settings "Export Project" toggle, which changes output to a Gradle
            // directory and makes both the requested extension and archive verification wrong.
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            AndroidExtension.SplitApplicationBinary = config.SplitApplicationBinary;
            PlayerSettings.Android.useCustomKeystore    = config.UseKeystore;

            AdvancedProjectBuilder.LogMessage($"Set buildAppBundle: {config.UseAppBundle}");
            AdvancedProjectBuilder.LogMessage("Set exportAsGoogleAndroidProject: false");
            AdvancedProjectBuilder.LogMessage($"Set SplitApplicationBinary: {config.SplitApplicationBinary}");
            AdvancedProjectBuilder.LogMessage($"Set useCustomKeystore: {config.UseKeystore}");

            if (config.UseKeystore)
            {
                string keystorePass = ResolveSecret(config.AndroidKeystorePass, config, KeystorePassPrefsSuffix, KeystorePassEnvVar);
                string keyaliasPass = ResolveSecret(config.AndroidKeyaliasPass, config, KeyaliasPassPrefsSuffix, KeyaliasPassEnvVar);

                if (string.IsNullOrEmpty(config.AndroidKeystorePath) || string.IsNullOrEmpty(config.AndroidKeyaliasName)
                    || string.IsNullOrEmpty(keystorePass) || string.IsNullOrEmpty(keyaliasPass))
                {
                    // Abort before BuildPlayer rather than producing a wrongly/unsigned build.
                    // The public Build boundary suppresses the exception for interactive GUI
                    // use after FailBuild has logged the actionable error.
                    AdvancedProjectBuilder.FailBuild(config,
                        "Incomplete keystore data: keystore path, keyalias name and both passwords are required. " +
                        $"CLI uses arguments or the {KeystorePassEnvVar} / {KeyaliasPassEnvVar} environment variables; GUI uses project-scoped EditorPrefs.");
                    return;
                }

                PlayerSettings.Android.keystoreName = config.AndroidKeystorePath;
                PlayerSettings.Android.keystorePass = keystorePass;
                PlayerSettings.Android.keyaliasName = config.AndroidKeyaliasName;
                PlayerSettings.Android.keyaliasPass = keyaliasPass;
                AdvancedProjectBuilder.LogMessage("Applied keystore configuration (passwords masked).");
            }
        }
        public void OnPostprocessBuild(BuildPlayerOptions buildPlayerOptions, BuildReport report, AdvancedProjectBuilderConfig config)
        {

        }

        public string PrepareArchivePath(string originalPath, BuildReport report)
        {
            // For Android, the original path is typically fine as it's usually a single file (APK or AAB)
            return originalPath;
        }

        /// <summary>
        /// Resolves a secret without allowing machine-local GUI state to override CI.
        /// CLI builds use explicit arguments → environment. GUI builds use an explicit
        /// in-memory value → project-scoped EditorPrefs → environment.
        /// </summary>
        internal static string ResolveSecret(string configValue, AdvancedProjectBuilderConfig config, string prefsSuffix, string envVar)
        {
            if (!string.IsNullOrEmpty(configValue))
            {
                return configValue;
            }

            string fromEnvironment = Environment.GetEnvironmentVariable(envVar) ?? string.Empty;
            if (config.IsCommandLineBuild)
            {
                return fromEnvironment;
            }

            if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(config)))
            {
                string fromPrefs = EditorPrefs.GetString(GetPrefsKey(config, prefsSuffix), string.Empty);
                if (!string.IsNullOrEmpty(fromPrefs))
                {
                    return fromPrefs;
                }
            }

            return fromEnvironment;
        }

        /// <summary>
        /// Lets the preflight reject incomplete signing before an active-target switch without
        /// exposing either resolved secret to logs or callers.
        /// </summary>
        internal static bool HasResolvedKeystorePasswords(AdvancedProjectBuilderConfig config)
        {
            return !string.IsNullOrEmpty(
                       ResolveSecret(
                           config.AndroidKeystorePass,
                           config,
                           KeystorePassPrefsSuffix,
                           KeystorePassEnvVar))
                   && !string.IsNullOrEmpty(
                       ResolveSecret(
                           config.AndroidKeyaliasPass,
                           config,
                           KeyaliasPassPrefsSuffix,
                           KeyaliasPassEnvVar));
        }

        private static void DrawPasswordField(Object target, string prefsSuffix, string label)
        {
            string key     = GetPrefsKey(target, prefsSuffix);
            string current = EditorPrefs.GetString(key, string.Empty);
            string updated = EditorGUILayout.PasswordField(label, current);

            if (updated != current)
            {
                EditorPrefs.SetString(key, updated);
            }
        }

        internal static string GetPrefsKey(Object target, string suffix)
        {
            string assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(target));
            string projectId = Hash128.Compute(Application.dataPath).ToString();
            return $"{AdvancedProjectBuilderSettings.Name}_{projectId}_{assetGuid}_{suffix}";
        }
    }
}
