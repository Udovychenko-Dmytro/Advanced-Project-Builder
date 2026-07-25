// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// EditMode tests for ArchiveUtility (zip creation logic).
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    /// <summary>
    /// Exercises <c>ArchiveUtility.CreateArchive(string)</c> against real temp files/folders and
    /// inspects the produced zip. Covers the three branches: single file, plain directory
    /// (archived by content), and bundle-style directory (root folder kept inside the zip).
    /// </summary>
    public class ArchiveUtilityTests
    {
        private string m_workDir;

        [SetUp]
        public void CreateWorkDir()
        {
            m_workDir = Path.Combine(Path.GetTempPath(), "apb_archive_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_workDir);
        }

        [TearDown]
        public void DeleteWorkDir()
        {
            if (Directory.Exists(m_workDir))
            {
                Directory.Delete(m_workDir, true);
            }
        }

        private static void CreateArchive(string path)
        {
            ArchiveUtility.CreateArchive(path);
        }

        private static string[] ReadEntryNames(string zipPath)
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Select(e => e.FullName).ToArray();
        }

        [Test]
        public void CreateArchive_SingleFile_ZipsFileByItsName()
        {
            string filePath = Path.Combine(m_workDir, "game.apk");
            File.WriteAllText(filePath, "binary-payload");

            CreateArchive(filePath);

            string zipPath = Path.Combine(m_workDir, "game.apk.zip");
            Assert.IsTrue(File.Exists(zipPath), "ZIP was not created next to the source file.");

            string[] entries = ReadEntryNames(zipPath);
            CollectionAssert.AreEqual(new[] { "game.apk" }, entries);
        }

        [Test]
        public void CreateArchive_PlainDirectory_ArchivesContentsWithoutParentFolder()
        {
            // A directory without an extension (e.g. a Windows/Linux build folder) is archived
            // by content: no top-level wrapper folder inside the zip.
            string buildDir = Path.Combine(m_workDir, "WindowsBuild");
            Directory.CreateDirectory(buildDir);
            File.WriteAllText(Path.Combine(buildDir, "Game.exe"), "exe");
            Directory.CreateDirectory(Path.Combine(buildDir, "Game_Data"));
            File.WriteAllText(Path.Combine(buildDir, "Game_Data", "data.bin"), "data");

            CreateArchive(buildDir);

            string zipPath = Path.Combine(m_workDir, "WindowsBuild.zip");
            Assert.IsTrue(File.Exists(zipPath), "ZIP was not created for the directory.");

            string[] entries = ReadEntryNames(zipPath);
            // Assert presence rather than exact set: on macOS `ditto` may add metadata entries.
            Assert.IsTrue(entries.Any(e => e == "Game.exe"),
                $"Expected 'Game.exe' at the archive root. Entries: {string.Join(", ", entries)}");
            Assert.IsTrue(entries.Any(e => e == "Game_Data/data.bin"),
                $"Expected 'Game_Data/data.bin' at the archive root. Entries: {string.Join(", ", entries)}");
            Assert.IsFalse(entries.Any(e => e.StartsWith("WindowsBuild/")),
                "Plain directory must not be wrapped in its own root folder.");
        }

        [Test]
        public void CreateArchive_DottedDirectory_KeepsFullArchiveNameWithoutParentFolder()
        {
            // GUI build folders include the semantic version, so a dot alone must not make a
            // directory bundle-like or truncate the generated ZIP name.
            const string directoryName = "Game_v1.2.3(42)_Release";
            string buildDir = Path.Combine(m_workDir, directoryName);
            Directory.CreateDirectory(buildDir);
            File.WriteAllText(Path.Combine(buildDir, "Game.exe"), "exe");

            CreateArchive(buildDir);

            string zipPath = Path.Combine(m_workDir, directoryName + ".zip");
            Assert.IsTrue(File.Exists(zipPath), "The complete dotted directory name must be preserved.");

            string[] entries = ReadEntryNames(zipPath);
            Assert.IsTrue(entries.Any(e => e == "Game.exe"),
                $"Expected 'Game.exe' at the archive root. Entries: {string.Join(", ", entries)}");
            Assert.IsFalse(entries.Any(e => e.StartsWith(directoryName + "/")),
                "A normal dotted directory must not be wrapped in its own root folder.");
        }

        [Test]
        public void CreateArchive_BundleDirectory_KeepsRootFolderInsideZip()
        {
            // A macOS *.app must keep its root folder inside the archive — otherwise the bundle
            // unpacks into loose files and will not launch.
            string appDir = Path.Combine(m_workDir, "MyGame.app");
            Directory.CreateDirectory(Path.Combine(appDir, "Contents"));
            File.WriteAllText(Path.Combine(appDir, "Contents", "Info.plist"), "<plist/>");

            CreateArchive(appDir);

            string zipPath = Path.Combine(m_workDir, "MyGame.zip");
            Assert.IsTrue(File.Exists(zipPath), "ZIP was not created for the bundle directory.");

            string[] entries = ReadEntryNames(zipPath);
            Assert.IsTrue(entries.Any(e => e == "MyGame.app/Contents/Info.plist"),
                $"Bundle root folder must be preserved. Entries: {string.Join(", ", entries)}");
        }

        [Test]
        public void CreateArchive_BundlePathWithQuotes_IsHandledLiterally()
        {
            const string appName = "O'Brien \"Game\".app";
            string appDir = Path.Combine(m_workDir, appName);
            Directory.CreateDirectory(Path.Combine(appDir, "Contents"));
            File.WriteAllText(Path.Combine(appDir, "Contents", "Info.plist"), "<plist/>");

            CreateArchive(appDir);

            string zipPath = Path.Combine(m_workDir, "O'Brien \"Game\".zip");
            Assert.IsTrue(File.Exists(zipPath), "A quoted bundle path must still produce a ZIP.");

            string[] entries = ReadEntryNames(zipPath);
            Assert.IsTrue(entries.Any(e => e == appName + "/Contents/Info.plist"),
                $"The quoted bundle name must be preserved literally. Entries: {string.Join(", ", entries)}");
        }

        [Test]
        public void CreateArchive_OverwritesExistingZip()
        {
            string filePath = Path.Combine(m_workDir, "game.apk");
            File.WriteAllText(filePath, "payload");

            CreateArchive(filePath);
            Assert.DoesNotThrow(() => CreateArchive(filePath),
                "Re-archiving must delete and recreate the existing zip, not fail.");
        }

        [Test]
        public void CreateArchive_MissingPath_Throws()
        {
            string missing = Path.Combine(m_workDir, "does_not_exist.apk");
            Assert.Throws<Exception>(() => CreateArchive(missing));
        }
    }
}
