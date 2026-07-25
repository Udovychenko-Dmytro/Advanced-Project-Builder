#if UNITY_EDITOR

using UnityEditor.Build.Reporting;
using UnityEngine;
using System;
using System.IO;
using System.IO.Compression;
using CompressionLevel = System.IO.Compression.CompressionLevel;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public static class ArchiveUtility
    {
        private const string ArchiveExtension = ".zip";
        private const string ToolName         = "[ArchivePostBuild]";

        public static void CreateArchive(BuildReport buildReport)
        {
            CreateArchive(buildReport.summary.outputPath);
        }

        public static void CreateArchive(string path)
        {
            bool isFile      = File.Exists(path);
            bool isDirectory = Directory.Exists(path);

            if (!isFile && !isDirectory)
            {
                throw new Exception($"{ToolName} `path` not found: {path}");
            }

            string directoryPath  = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory;
            string trimmedPath    = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool isAppBundle      = isDirectory
                                    && string.Equals(Path.GetExtension(trimmedPath), ".app",
                                                     StringComparison.OrdinalIgnoreCase);
            string targetBaseName = isFile
                ? Path.GetFileName(path)
                : isAppBundle
                    ? Path.GetFileNameWithoutExtension(trimmedPath)
                    : Path.GetFileName(trimmedPath);
            string zipFileName    = $"{targetBaseName}{ArchiveExtension}";
            string zipPath        = Path.Combine(directoryPath, zipFileName);

            if (File.Exists(zipPath))
            {
                Debug.Log($"{ToolName}  ✔ ZIP file Exist. Removing: {zipPath}");
                File.Delete(zipPath);
            }

            if (isFile)
            {
                // *.apk for example
                CreateZipFromFile(path, zipPath);
            }
            else if (isDirectory)
            {
                // windows build for example
                CreateZipFromDirectory(path, zipPath);
            }

            Debug.Log($"{ToolName}  ✔ ZIP file Created: {zipPath}");
        }

        private static void CreateZipFromFile(string filePath, string zipPath)
        {
            using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            string entryName     = Path.GetFileName(filePath);
            zip.CreateEntryFromFile(filePath, entryName, CompressionLevel.Optimal);
        }

        private static void CreateZipFromDirectory(string directoryPath, string zipPath)
        {
            string trimmedPath = directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // Bundle-style directories (e.g. macOS *.app) must keep their root folder inside
            // the archive — a zip with a bare Contents folder unpacks into a broken app.
            bool keepParent = string.Equals(Path.GetExtension(trimmedPath), ".app", StringComparison.OrdinalIgnoreCase);

            // System.IO.Compression drops Unix exec permissions and symlinks, so an .app
            // archived with it will not launch after extraction — on macOS use `ditto`.
            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                CreateZipWithDitto(trimmedPath, zipPath, keepParent);
                return;
            }

            using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

            string entryPrefix = keepParent ? Path.GetFileName(trimmedPath) + "/" : string.Empty;
            int baseLen = trimmedPath.Length + 1;

            foreach (string file in Directory.EnumerateFiles(trimmedPath, "*", SearchOption.AllDirectories))
            {
                string entryName = entryPrefix + file.Substring(baseLen).Replace('\\', '/'); // Unix-style
                zip.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
            }
        }

        private static void CreateZipWithDitto(string directoryPath, string zipPath, bool keepParent)
        {
            string keepParentFlag  = keepParent ? "--keepParent " : string.Empty;
            string command         = $"ditto -c -k --sequesterRsrc {keepParentFlag}" +
                                     $"{ShellRunner.QuoteShellArgument(directoryPath)} {ShellRunner.QuoteShellArgument(zipPath)}";
            string workingDirectory = Path.GetDirectoryName(directoryPath) ?? Environment.CurrentDirectory;

            if (ShellRunner.Run(workingDirectory, command) != 0)
            {
                throw new Exception($"{ToolName} ditto failed to create archive: {zipPath}");
            }
        }
    }
}
#endif
