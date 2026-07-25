using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// A Linux standalone player consists of the executable plus sibling data and library
    /// files. Archive the dedicated output directory so the ZIP contains a runnable player.
    /// </summary>
    public class LinuxExtension : IPlatformSpecifics, IArchivePathProvider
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

        public void OnPostprocessBuild(
            BuildPlayerOptions buildPlayerOptions,
            BuildReport report,
            AdvancedProjectBuilderConfig config)
        {
        }

        public string PrepareArchivePath(string originalPath, BuildReport report)
        {
            if (report.summary.platform == BuildTarget.StandaloneLinux64)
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
