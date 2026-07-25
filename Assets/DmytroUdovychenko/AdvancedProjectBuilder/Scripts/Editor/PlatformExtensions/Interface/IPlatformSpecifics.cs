using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// Interface for platform-specific build configurations and processing.
    /// Each platform (Android, iOS, Windows, etc.) implements this interface to handle platform-specific logic.
    /// </summary>
    public interface IPlatformSpecifics
    {
        /// <summary>
        /// Reads platform-specific properties from the serialized object.
        /// </summary>
        /// <param name="serializedObject">The serialized object containing build configuration data.</param>
        /// <param name="target">The target object to read properties from.</param>
        void ReadPlatformSpecifics(SerializedObject serializedObject, Object target);
        
        /// <summary>
        /// Draws the platform-specific build configuration properties in the Unity editor inspector.
        /// </summary>
        /// <param name="serializedObject">The serialized object containing build configuration data.</param>
        /// <param name="target">The target object to draw properties for.</param>
        void DrawPlatformSpecifics(SerializedObject serializedObject, Object target);
        
        /// <summary>
        /// Applies platform-specific build settings before the build process.
        /// </summary>
        /// <param name="config">The build configuration to apply settings from.</param>
        void SetPlatformSpecifics(AdvancedProjectBuilderConfig config);
        
        /// <summary>
        /// Performs post-build processing specific to the platform.
        /// </summary>
        /// <param name="buildPlayerOptions">The build player options used for the build.</param>
        /// <param name="report">The build report containing information about the build result.</param>
        /// <param name="config">The build configuration used for the build.</param>
        void OnPostprocessBuild(BuildPlayerOptions buildPlayerOptions, BuildReport report, AdvancedProjectBuilderConfig config);
    }

    /// <summary>
    /// Optional extension point for platforms that need to archive a path other than the
    /// BuildReport output path. Kept separate so existing IPlatformSpecifics implementations
    /// remain source- and binary-compatible when the tool is upgraded.
    /// </summary>
    public interface IArchivePathProvider
    {
        string PrepareArchivePath(string originalPath, BuildReport report);
    }
}
