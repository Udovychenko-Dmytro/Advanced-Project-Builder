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

            path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(Path.GetFileName(path)) || !Path.IsPathRooted(path))
                throw new ArgumentException("Cannot archive a volume root.", nameof(path));

            string directoryPath = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory;
            string zipPath = GetArchivePath(path, isDirectory);

            // Finish writing beside the destination before replacing a previous build.
            string pending = Path.Combine(directoryPath, $".apb-{Guid.NewGuid():N}.zip");
            try
            {
                if (isFile)
                    CreateZipFromFile(path, pending);
                else
                    CreateZipFromDirectory(path, pending);

                if (File.Exists(zipPath))
                    File.Replace(pending, zipPath, null);
                else
                    File.Move(pending, zipPath);
            }
            finally
            {
                if (File.Exists(pending))
                    File.Delete(pending);
            }

            Debug.Log($"{ToolName}  ✔ ZIP file Created: {zipPath}");
        }

        internal static string GetArchivePath(string path, bool directory)
        {
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return directory && string.Equals(Path.GetExtension(trimmed), ".app", StringComparison.OrdinalIgnoreCase)
                ? Path.ChangeExtension(trimmed, ArchiveExtension) : trimmed + ArchiveExtension;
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
