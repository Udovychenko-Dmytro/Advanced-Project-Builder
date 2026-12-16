using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using Cli = DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    public class ApbAuditTests
    {
        private AdvancedProjectBuilderConfig config;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<AdvancedProjectBuilderConfig>();
            config.name = "Demo";
            Cli._commandLineArguments = Cli.ParseArguments(Array.Empty<string>());
        }

        [TearDown]
        public void TearDown()
        {
            Cli._commandLineArguments = null;
            UnityEngine.Object.DestroyImmediate(config);
        }

        [TestCase("-BUILD_PLATFORM")]
        [TestCase("-write_build_report")]
        public void RejectRecognizedFlagWithoutEquals(string argument)
        {
            Assert.IsEmpty(Cli.ParseArguments(new[] { "-batchmode", "-quit", "-foreign" }));
            Assert.Throws<ArgumentException>(() => Cli.ParseArguments(new[] { argument }));
        }

        [Test]
        public void DisableServicesOverrideFromPreset()
        {
            config.OverrideUnityServiceId = true;
            config.UnityProjectId = "preset";
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-UNITY_SERVICE_ID_OVERRIDE=false" });
            Cli.SetUnityServiceId(config);
            Assert.IsFalse(config.OverrideUnityServiceId);
            Assert.AreEqual("preset", config.UnityProjectId);
        }

        [Test]
        public void EmptyDefineListPreservesPreset()
        {
            config.DefineSymbols = new[] { "FROM_PRESET" };
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-BUILD_DEFINES=; ;" });
            Assert.Throws<ArgumentException>(() => Cli.SetDefines(config));
            CollectionAssert.AreEqual(new[] { "FROM_PRESET" }, config.DefineSymbols);
        }

        [TestCase("Demo")]
        [TestCase("Demo/StandaloneOSX")]
        public void PreflightRejectsFileBlockingGeneratedOutput(string blocked)
        {
            string root = Path.GetFullPath("Temp/Audit-" + Guid.NewGuid());
            try
            {
                string file = Path.Combine(root, blocked);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, "keep");
                config.BuildTarget = BuildTarget.StandaloneOSX;
                config.BuildPath = AdvancedProjectBuilder.OutputFolder(config, root, true);
                Assert.IsTrue(BuildPreflightValidator.Validate(config).Any(e => e.Contains("output folder")));
                Assert.AreEqual("keep", File.ReadAllText(file));
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase(BuildTarget.StandaloneWindows)]
        [TestCase(BuildTarget.StandaloneWindows64)]
        [TestCase(BuildTarget.StandaloneLinux64)]
        public void DoNotZipTheProjectAsAPlayerFolder(BuildTarget platform)
        {
            config.IsCommandLineBuild = true;
            config.CreateZip = true;
            config.BuildTarget = platform;
            config.BuildPath = "Game.exe";
            Assert.IsTrue(BuildPreflightValidator.Validate(config).Any(e => e.Contains("dedicated player folder")));
            config.BuildPath = "Builds/Player/Game.exe";
            Assert.IsFalse(BuildPreflightValidator.Validate(config).Any(e => e.Contains("dedicated player folder")));
        }

        [Test]
        public void SavedConfigIsKeptLoadedAndFlagsAreRestoredOnFailure()
        {
            const string path = AdvancedProjectBuilderSettings.FolderPath + "/Configs/MacOS_Release.asset";
            var preset = AssetDatabase.LoadAssetAtPath<AdvancedProjectBuilderConfig>(path);
            Assert.IsNotNull(preset);
            var flags = preset.hideFlags;
            bool dirty = EditorUtility.IsDirty(preset);
            Assert.Throws<InvalidOperationException>(() =>
            {
                using var outer = new AdvancedProjectBuilder.ConfigLifetime(preset);
                using (new AdvancedProjectBuilder.ConfigLifetime(preset))
                    Assert.AreEqual(flags | HideFlags.DontUnloadUnusedAsset, preset.hideFlags);
                Assert.AreEqual(flags | HideFlags.DontUnloadUnusedAsset, preset.hideFlags);
                throw new InvalidOperationException("simulate build failure");
            });
            Assert.AreEqual(flags, preset.hideFlags);
            Assert.AreEqual(dirty, EditorUtility.IsDirty(preset));
        }

        [Test]
        public void TransientConfigKeepsCallerFlags()
        {
            config.hideFlags = HideFlags.HideInInspector;
            using (new AdvancedProjectBuilder.ConfigLifetime(config))
                Assert.AreEqual(HideFlags.HideInInspector | HideFlags.HideAndDontSave, config.hideFlags);
            Assert.AreEqual(HideFlags.HideInInspector, config.hideFlags);
        }

        [Test]
        public void RejectCompositeTarget()
        {
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-BUILD_PLATFORM=Android,iOS" });
            Assert.Throws<Exception>(() => Cli.SetBuildTarget(config));
        }

        [Test]
        public void EmptyListPreservesOptions()
        {
            config.BuildOptions = BuildOptions.Development;
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-BUILD_OPTION=; ;" });
            Assert.Throws<ArgumentException>(() => Cli.SetBuildOptions(config));
            Assert.AreEqual(BuildOptions.Development, config.BuildOptions);
        }

        [TestCase("-BUILD_PATH=")]
        [TestCase("-build_scenes=  ")]
        [TestCase("-WRITE_BUILD_REPORT=")]
        public void RejectExplicitEmpty(string argument)
        {
            Assert.Throws<ArgumentException>(() => Cli.ParseArguments(new[] { argument }));
        }

        [Test]
        public void IgnoreForeignArgumentsAndRejectDuplicateOverrides()
        {
            Assert.IsTrue(Cli.IsSensitiveParameter("CI_TOKEN"));
            Assert.IsEmpty(Cli.ParseArguments(new[] { "-CI_TOKEN=test", "-unrelated=" }));
            Assert.Throws<ArgumentException>(() => Cli.ParseArguments(new[] { "-BUILD_PATH=a", "-build_path=b" }));
        }

        [TestCase("Demo;demo")]
        [TestCase("Demo;")]
        [TestCase(";Demo")]
        public void RejectInvalidNamesBeforeLookup(string names)
        {
            Assert.Throws<ArgumentException>(() => Cli.RunConfigurations(names));
        }

        [TestCase("BUNDLE_ID")]
        [TestCase("BUILD_PRODUCT_NAME")]
        public void RejectBatchIdentityOverrides(string key)
        {
            Cli._commandLineArguments = Cli.ParseArguments(new[] { "-" + key + "=test" });
            Assert.Throws<ArgumentException>(() => Cli.RunConfigurations("First;Second"));
        }

        [Test]
        public void SeparateBatchOutput()
        {
            Assert.AreEqual("Builds", AdvancedProjectBuilder.OutputFolder(config, "Builds", false));
            Assert.AreEqual(Path.Combine("Builds", "Demo"), AdvancedProjectBuilder.OutputFolder(config, "Builds", true));
            config.name = "..";
            Assert.Throws<ArgumentException>(() => AdvancedProjectBuilder.OutputFolder(config, "Builds", true));
        }

        [Test]
        public void ResolveSceneWithoutChangingGlobalSettings()
        {
            const string path = "Assets/DmytroUdovychenko/AdvancedProjectBuilder/Examples/EmptyScene.unity";
            var original = EditorBuildSettings.scenes.Select(s => s.path).ToArray();
            config.OverrideScenes = true;
            config.Scenes = new[] { Cli.ResolveScene(path) };
            Assert.AreEqual(config.Scenes[0], Cli.ResolveScene("EmptyScene"));
            CollectionAssert.AreEqual(new[] { path }, AdvancedProjectBuilder.GetScenes(config));
            CollectionAssert.AreEqual(original, EditorBuildSettings.scenes.Select(s => s.path));
            Assert.Throws<ArgumentException>(() => Cli.ResolveScene("Missing_" + Guid.NewGuid()));
        }

        [Test]
        public void InvalidOverridesNeverFallBackToGlobalScenes()
        {
            config.OverrideScenes = true;
            Assert.IsEmpty(AdvancedProjectBuilder.GetScenes(config));
            config.Scenes = new SceneAsset[] { null };
            Assert.IsTrue(BuildPreflightValidator.Validate(config).Any(e => e.Contains("<empty>")));
            var scene = Cli.ResolveScene("EmptyScene");
            config.Scenes = new[] { scene, scene };
            Assert.IsTrue(BuildPreflightValidator.Validate(config).Any(e => e.Contains("Duplicate scenes")));
        }

        [Test]
        public void ReportDefaultsAndMetadata()
        {
            Assert.IsTrue(config.WriteBuildReport);
            var pairs = BuildReportWriter.ParseMetadata("sha=abc;link=a=b");
            Assert.AreEqual("a=b", pairs[1].value);
            Assert.AreEqual("sha", pairs[0].key);
        }

        [TestCase("oops")]
        [TestCase("key=")]
        [TestCase("=value")]
        [TestCase("key=1;KEY=2")]
        [TestCase("ci_token=test")]
        public void RejectInvalidMetadata(string raw)
        {
            Assert.Throws<ArgumentException>(() => BuildReportWriter.ParseMetadata(raw));
        }

        [Test]
        public void KeepPreviousArchiveWhenSourceLocked()
        {
            string root = Path.GetFullPath("Temp/Audit-" + Guid.NewGuid());
            Directory.CreateDirectory(root);
            try
            {
                string src = Path.Combine(root, "demo.apk");
                File.WriteAllText(src, "first");
                ArchiveUtility.CreateArchive(src);
                byte[] previous = File.ReadAllBytes(src + ".zip");
                using (File.Open(src, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert.Catch<IOException>(() => ArchiveUtility.CreateArchive(src));
                CollectionAssert.AreEqual(previous, File.ReadAllBytes(src + ".zip"));
                Assert.IsEmpty(Directory.GetFiles(root, ".apb-*"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void ArchiveRelativeDirectory()
        {
            string root = "Temp/Audit-" + Guid.NewGuid();
            string dir = Path.Combine(root, "Game");
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "demo"), "data");
                ArchiveUtility.CreateArchive(dir + Path.DirectorySeparatorChar);
                Assert.IsTrue(File.Exists(dir + ".zip"));
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
