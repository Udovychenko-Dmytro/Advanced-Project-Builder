// ====================================================
// Advanced Project Builder Tool - Unity Plugin
// EditMode tests for ShellRunnerMacOS (macOS editor only).
// © 2025 Dmytro Udovychenko. All rights reserved.
// ====================================================

using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool.Tests
{
    /// <summary>
    /// Tests the shell runner's exit-code handling and the hang-guard timeout. The runner
    /// shells out to <c>/bin/zsh</c>, so these only run in the macOS editor; elsewhere they
    /// are ignored.
    ///
    /// Note that the *reference* to <c>ShellRunnerMacOS</c> is a compile-time one on every
    /// platform. That is deliberate and safe because the class is only guarded by
    /// <c>#if UNITY_EDITOR</c> — see the comment on the class itself before narrowing that guard.
    /// </summary>
    public class ShellRunnerTests
    {
        private string m_workDir;

        [SetUp]
        public void SetUp()
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                Assert.Ignore("ShellRunnerMacOS shells out to /bin/zsh — macOS editor only.");
            }

            m_workDir = Path.Combine(Path.GetTempPath(), "apb_shell_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_workDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(m_workDir) && Directory.Exists(m_workDir))
            {
                Directory.Delete(m_workDir, true);
            }
        }

        private int Run(string command, int timeoutSeconds)
        {
            return ShellRunnerMacOS.Run(m_workDir, command, timeoutSeconds);
        }

        [Test]
        public void Run_SuccessfulCommand_ReturnsZero()
        {
            Assert.AreEqual(0, Run("true", 30));
        }

        [Test]
        public void Run_FailingCommand_ReturnsItsExitCode()
        {
            Assert.AreEqual(7, Run("exit 7", 30));
        }

        [Test]
        public void Run_HangingCommand_TimesOutInsteadOfBlockingForever()
        {
            const int timeoutSeconds = 1;
            var sw = Stopwatch.StartNew();

            // 'sleep 8' would block for 8s without the guard; the 1s timeout must terminate it.
            var ex = Assert.Throws<TimeoutException>(() => Run("sleep 8", timeoutSeconds));
            sw.Stop();

            StringAssert.Contains("timed out", ex.Message);
            Assert.Less(sw.ElapsedMilliseconds, (timeoutSeconds * 1000) + 3000,
                "The runner should return shortly after the timeout, not wait for the command to finish.");
        }

        [Test]
        public void Run_ZeroTimeout_DisablesGuardAndStillRuns()
        {
            // 0 disables the timeout; a fast command must still complete normally.
            Assert.AreEqual(0, Run("true", 0));
        }

        [Test]
        public void Run_WorkingDirectoryWithQuotes_UsesItLiterally()
        {
            string quotedDirectory = Path.Combine(m_workDir, "O'Brien \"workspace\"");
            Directory.CreateDirectory(quotedDirectory);

            Assert.AreEqual(0, ShellRunnerMacOS.Run(quotedDirectory, "touch marker.txt", 30));
            Assert.IsTrue(File.Exists(Path.Combine(quotedDirectory, "marker.txt")),
                "The process must start in the exact working directory without shell interpolation.");
        }
    }

    /// <summary>
    /// Covers <see cref="ShellRunner"/>'s dispatch, which is the half that exists on every
    /// editor platform. Its own fixture because <see cref="ShellRunnerTests"/> ignores itself
    /// off macOS, and this is the case that only runs there.
    /// </summary>
    public class ShellRunnerDispatchTests
    {
        [Test]
        public void Run_OnAnEditorWithoutShellSupport_ThrowsInsteadOfReportingSuccess()
        {
            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                Assert.Ignore("The macOS editor has a real implementation — see ShellRunnerTests.");
            }

            // The branch used to `return 0`, i.e. report success for a command that never ran.
            Assert.Throws<PlatformNotSupportedException>(
                () => ShellRunner.Run(Path.GetTempPath(), "true", 30));
        }
    }
}
