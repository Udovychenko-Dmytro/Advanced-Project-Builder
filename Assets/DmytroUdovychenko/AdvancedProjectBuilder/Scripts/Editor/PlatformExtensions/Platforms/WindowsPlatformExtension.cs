using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using System.IO;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public class WindowsExtension : IPlatformSpecifics, IArchivePathProvider
    {
        public void ReadPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
        }

        public void DrawPlatformSpecifics(SerializedObject serializedObject, Object target)
        {
        }

        public void SetPlatformSpecifics(AdvancedProjectBuilderConfig config)
        {
        }

        public void OnPostprocessBuild(BuildPlayerOptions buildPlayerOptions, BuildReport report, AdvancedProjectBuilderConfig config)
        {
        }

        /// <summary>
        /// Windows standalone builds output a folder (executable + dependencies), so the archive
        /// must target the parent build folder rather than the .exe file itself.
        /// </summary>
        public string PrepareArchivePath(string originalPath, BuildReport report)
        {
            if (report.summary.platform == BuildTarget.StandaloneWindows
                || report.summary.platform == BuildTarget.StandaloneWindows64)
            {
                DirectoryInfo directory = Directory.GetParent(originalPath);
                if (directory != null)
                {
                    return directory.FullName;
                }
            }

            return originalPath;
        }
    }
}
