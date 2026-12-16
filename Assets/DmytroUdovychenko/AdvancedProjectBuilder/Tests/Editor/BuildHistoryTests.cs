using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.TestTools;
using Cli = DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    // Existing API/CLI validation tests also make failed attempts. Keep them out of the user's history.
    [SetUpFixture]
    public class IsolateTestHistory
    {
        private BuildHistory original;
        private string root;

        [OneTimeSetUp]
        public void Start()
        {
            root = Path.Combine("Temp", "APB-" + Guid.NewGuid().ToString("N"));
            original = BuildHistory.Local;
            BuildHistory.Local = new BuildHistory(Path.Combine(root, "history.json"));
        }

        [OneTimeTearDown]
        public void Finish()
        {
            BuildHistory.Local = original;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public class BuildHistoryTests
    {
        private string root, path;
        private BuildHistory original;
        private AdvancedProjectBuilderConfig config;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine("Temp", "APB-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            path = Path.Combine(root, "history.json");
            original = BuildHistory.Local;
            BuildHistory.Local = new BuildHistory(path);
            config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            config.name = "Demo";
            config.BuildTarget = BuildTarget.StandaloneOSX;
        }

        [TearDown]
        public void TearDown()
        {
            Cli._commandLineArguments = null;
            BuildHistory.Local = original;
            UnityEngine.Object.DestroyImmediate(config);
            Directory.Delete(root, true);
        }

        [TestCase("demo", "", true)]
        [TestCase("MO", "Android", true)]
        [TestCase("demo", "iOS", false)]
        [TestCase("missing", "", false)]
        public void FilterCombinesNameAndPlatform(string search, string target, bool matches)
        {
            Assert.AreEqual(matches, AdvancedProjectBuilderWindow.Matches("Demo", "Android", search, target));
        }

        [Test]
        public void SummaryReflectsTheProfileInsteadOfActiveEditorSettings()
        {
            config.BuildTarget = BuildTarget.Android;
            config.BuildConfigType = BuildConfigType.Release;
            Assert.AreEqual("Android / APK / Release", AdvancedProjectBuilderWindow.Description(config));
            config.UseAppBundle = true;
            Assert.AreEqual("Android / AAB / Release", AdvancedProjectBuilderWindow.Description(config));
            config.BuildTarget = BuildTarget.StandaloneOSX;
            config.CreateXcodeProject = true;
            Assert.AreEqual("macOS / Xcode / Release", AdvancedProjectBuilderWindow.Description(config));
        }

        [Test]
        public void CancellationSurvivesReloadWithNoPhantomLinks()
        {
            var row = new BuildRecord(config, "Window") { stage = "Build player" };
            row.RecordPlayerResult(UnityEditor.Build.Reporting.BuildResult.Cancelled);
            row.Complete(0.5);
            var loaded = new BuildHistory(path).Entries.Single();
            Assert.AreEqual("Cancelled", loaded.result);
            Assert.IsNull(loaded.output);
            Assert.IsNull(loaded.report);
            Assert.IsNull(loaded.archive);
        }

        [Test]
        public void KeepsNewestHundredAcrossReload()
        {
            for (int i = 0; i < 103; i++)
                new BuildRecord(config, "API") { number = i.ToString() }.Complete(1.25);
            var loaded = new BuildHistory(path).Entries;
            Assert.AreEqual(100, loaded.Count);
            Assert.AreEqual("102", loaded.First().number);
            Assert.AreEqual("3", loaded.Last().number);
            Assert.AreEqual(1.25, loaded.First().seconds);
        }

        [Test]
        public void ReplacedChangedMissingAndClearDoNotDeleteFiles()
        {
            var file = Path.Combine(root, "build.zip");
            File.WriteAllText(file, "v1");
            for (int i = 0; i < 2; i++)
                new BuildRecord(config, "Window") { archive = BuildRecord.Artifact.Capture(file) }.Complete(2);
            var history = new BuildHistory(path);
            Assert.AreEqual("Replaced", history.Entries.Last().archive.State());
            var current = history.Entries.First().archive;
            Assert.IsEmpty(current.State());
            File.AppendAllText(file, "more");
            Assert.AreEqual("Changed", current.State());
            history.Clear();
            Assert.IsEmpty(new BuildHistory(path).Entries);
            Assert.IsTrue(File.Exists(file));
            File.Delete(file);
            Assert.AreEqual("Missing", current.State());
        }

        [Test]
        public void OpeningConfigurationCancelsOutstandingHistoryScan()
        {
            var window = ScriptableObject.CreateInstance<AdvancedProjectBuilderWindow>();
            using var check = window.BeginDirectoryCheck();
            try
            {
                Assert.IsFalse(check.IsCancellationRequested);
                window.Open(config);
                Assert.IsTrue(check.IsCancellationRequested);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void FailedPostprocessingCapturesTheFinalDirectoryAndPreservesTheException()
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Xcode")).FullName;
            var row = new BuildRecord(config, "API") { stage = "Post-processing" };
            var error = new IOException("pod install failed");
            var caught = Assert.Throws<IOException>(() => row.PostprocessOutput(folder, () =>
            {
                File.WriteAllText(Path.Combine(folder, "Podfile"), "test");
                throw error;
            }));
            Assert.AreSame(error, caught);
            row.Complete(1);
            var saved = new BuildHistory(path).Entries.Single();
            Assert.AreEqual("Failed", saved.result);
            Assert.AreEqual("Post-processing", saved.stage);
            Assert.IsEmpty(saved.output.State());
            Assert.IsTrue(saved.output.CanRevealDirectory());
        }

        [Test]
        public void FolderStampSurvivesReloadAndIgnoresFinderMetadata()
        {
            var folder = Path.Combine(root, "Game.app");
            var nested = Directory.CreateDirectory(Path.Combine(folder, "Contents")).FullName;
            var file = Path.Combine(nested, "Info.plist");
            File.WriteAllText(file, "original");
            new BuildRecord(config, "Window") { output = BuildRecord.Artifact.Capture(folder) }.Complete(1);
            var artifact = new BuildHistory(path).Entries.Single().output;
            Assert.IsNotEmpty(artifact.directoryStamp);
            File.WriteAllText(Path.Combine(folder, ".DS_Store"), "finder");
            Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddDays(-1));
            Assert.IsEmpty(artifact.State());
            File.AppendAllText(file, "-changed");
            Assert.AreEqual("Changed", artifact.State());
            Assert.IsTrue(artifact.CanRevealDirectory());
            var next = BuildRecord.Artifact.Capture(folder);
            File.Delete(file);
            Assert.AreEqual("Changed", next.State());
            Directory.Delete(folder, true);
            Assert.AreEqual("Missing", artifact.State());
            Assert.IsFalse(artifact.CanRevealDirectory());
        }

        [Test]
        public void DirectoryChangesIncludeRenamesAndTimestamps()
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "Xcode")).FullName;
            string file = Path.Combine(folder, "Podfile");
            File.WriteAllText(file, "same length");
            var original = BuildRecord.Artifact.Capture(folder);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-1));
            Assert.AreEqual("Changed", original.State());
            var updated = BuildRecord.Artifact.Capture(folder);
            File.Move(file, Path.Combine(folder, "Podfile.old"));
            Assert.AreEqual("Changed", updated.State());
            Assert.Throws<OperationCanceledException>(() =>
                updated.CheckState(new System.Threading.CancellationToken(true)));
        }

        [Test]
        public void ReplacementHandlesTrailingSeparatorsAndLegacyRecords()
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
            var legacy = BuildRecord.Artifact.Capture(folder);
            legacy.path += Path.DirectorySeparatorChar;
            legacy.directoryStamp = null;
            Assert.IsEmpty(legacy.State());
            legacy.CheckReplacement(BuildRecord.Artifact.Capture(folder + Path.DirectorySeparatorChar));
            Assert.AreEqual("Replaced", legacy.State());
            Assert.IsFalse(legacy.CanRevealDirectory());
        }

        [TestCase("Demo.app", "DEMO.app")]
        [TestCase("Demo.app/Contents", "DEMO.app/Contents")]
        public void ReplacementRespectsVolumeCaseRules(string first, string second)
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, first)).FullName;
            string alias = Path.Combine(root, second);
            bool same = Directory.Exists(alias);
            var previous = BuildRecord.Artifact.Capture(folder);
            Directory.CreateDirectory(alias);
            var newer = BuildRecord.Artifact.Capture(alias);
            previous.CheckReplacement(newer);
            Assert.AreEqual(same, previous.replaced);

            // On a case-sensitive volume the newer directory can disappear independently.
            Directory.Delete(alias);
            previous = BuildRecord.Artifact.Capture(folder);
            if (same) Assert.IsNull(previous);
            else
            {
                Assert.IsNotNull(previous);
                previous.CheckReplacement(newer);
                Assert.IsFalse(previous.replaced);
                Assert.IsTrue(previous.CanRevealDirectory());
            }
        }

        [Test]
        public void CorruptDataRecoversAndWriteErrorsAreNonFatal()
        {
            File.WriteAllText(path, "{broken");
            Assert.IsEmpty(BuildHistory.Local.Entries);
            Assert.IsNotEmpty(BuildHistory.Local.Warning);
            new BuildRecord(config, "API").Complete(1);
            Assert.AreEqual(1, new BuildHistory(path).Entries.Count);
            BuildHistory.Local = new BuildHistory(Path.Combine(path, "blocked"));
            LogAssert.Expect(LogType.Warning, new Regex("Cannot save local build history"));
            Assert.DoesNotThrow(() => new BuildRecord(config, "API").Complete(1));
            Assert.AreEqual(1, BuildHistory.Local.Entries.Count);
        }

        [Test]
        public void FailureWithoutReportIsRecordedOnceWithoutSecrets()
        {
            config.WriteBuildReport = false;
            config.AndroidKeystorePass = "test-sensitive";
            config.AndroidKeyaliasName = "test-sensitive";
            config.ReportMetadata = BuildReportWriter.ParseMetadata("description=test-sensitive");
            LogAssert.Expect(LogType.Error, new Regex("Build path is empty"));
            Assert.AreEqual(AdvancedProjectBuilder.BuildOutcome.Failed, AdvancedProjectBuilder.Build(config));
            var row = new BuildHistory(path).Entries.Single();
            Assert.AreEqual("API", row.source);
            Assert.AreEqual("Validation", row.stage);
            Assert.AreEqual("Failed", row.result);
            StringAssert.DoesNotContain("test-sensitive", File.ReadAllText(path));
        }

        [Test]
        public void BatchPreflightRecordsOnlyRejectedConfiguration()
        {
            Assert.Throws<BuildFailedException>(() => AdvancedProjectBuilder.BuildSequence(new[] {config, config}, "Window"));
            var row = new BuildHistory(path).Entries.Single();
            Assert.AreEqual("Window", row.source);
            Assert.AreEqual("Demo", row.configuration);
        }

        [Test]
        public void CliValidationRetainsSourceGuidAndDoesNotSerializeArguments()
        {
            var source = AdvancedProjectBuilderSettings.FindAllBuildToolSettings().First(c => c.name == "MacOS_Release");
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-BUILD_PLATFORM=BadTestTarget" });
            Assert.Catch(() => Cli.RunConfigurations(source.name));
            var row = new BuildHistory(path).Entries.Single();
            Assert.AreEqual("CLI", row.source);
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), row.guid);
            Assert.IsNotEmpty(row.guid);
            StringAssert.DoesNotContain("BadTestTarget", File.ReadAllText(path));
        }
    }
}
