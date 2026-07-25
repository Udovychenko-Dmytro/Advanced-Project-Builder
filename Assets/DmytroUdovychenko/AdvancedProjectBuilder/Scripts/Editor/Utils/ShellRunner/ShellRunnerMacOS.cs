#if UNITY_EDITOR

using System;
using System.Diagnostics;
using System.Threading;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    /// <summary>
    /// Runs a command through the macOS editor's login shell.
    ///
    /// Guarded by <c>#if UNITY_EDITOR</c> only — deliberately NOT by <c>UNITY_EDITOR_OSX</c>.
    /// The OS check lives in the caller (<see cref="ShellRunner.Run(string,string,int)"/>), and
    /// <c>ShellRunnerTests</c> references this type at compile time on every platform. Narrowing
    /// the guard here would stop the whole test assembly from compiling on the Linux CI lanes —
    /// the entire EditMode job would fail, not just these five tests.
    /// </summary>
    public static class ShellRunnerMacOS
    {
        private const string ShellPath      = "/bin/zsh";
        private const string ShellArguments = "-l -c"; // l-login shell, c-command
        private const string ShellEncoding  = "en_US.UTF-8";
        private const string ShellLogName   = "[ShellRunner]";
        private const string CommandEnvironmentVariable = "APB_SHELL_COMMAND";

        public static int Run(string workingDir, string command)
        {
            return Run(workingDir, command, ShellRunner.DefaultTimeoutSeconds);
        }

        public static int Run(string workingDir, string command, int timeoutSeconds)
        {
            ProcessStartInfo processStartInfo = new ProcessStartInfo
            {
                // Keep the user command out of ProcessStartInfo.Arguments entirely: quotes in
                // valid paths must not corrupt the -c argument. WorkingDirectory already gives
                // the child the requested directory, so a shell-interpolated `cd` is redundant.
                Arguments        = $"{ShellArguments} \"eval \\\"${CommandEnvironmentVariable}\\\"\"",
                FileName         = ShellPath,
                WorkingDirectory = workingDir,
                UseShellExecute  = false,
                CreateNoWindow   = true,

                RedirectStandardOutput = true,
                RedirectStandardError  = true
            };

            processStartInfo.EnvironmentVariables["LANG"]   = ShellEncoding;
            processStartInfo.EnvironmentVariables["LC_ALL"] = ShellEncoding;
            processStartInfo.EnvironmentVariables[CommandEnvironmentVariable] = command;

            using Process process = new Process();
            process.StartInfo     = processStartInfo;

            process.OutputDataReceived += OnProcessOnOutputDataReceived;
            process.ErrorDataReceived  += OnProcessOnErrorDataReceived;

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            int timeoutMs = timeoutSeconds > 0 ? timeoutSeconds * 1000 : Timeout.Infinite;

            if (!process.WaitForExit(timeoutMs))
            {
                TryKill(process);
                throw new TimeoutException(
                    $"{ShellLogName}: command timed out after {timeoutSeconds}s and was terminated: {command}");
            }

            // The timed WaitForExit(int) can return before the async output handlers have
            // flushed; the parameterless call blocks until they complete so ExitCode is valid.
            process.WaitForExit();

            return process.ExitCode;
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    // Kills the login shell. A grandchild (pod / ditto) may briefly linger, but
                    // the build no longer hangs on it. Killing the whole tree portably is a
                    // future improvement (Process.Kill(bool) is not available on this runtime).
                    process.Kill();
                }
            }
            catch (Exception e)
            {
                AdvancedProjectBuilder.LogWarning($"{ShellLogName}: failed to kill timed-out process: {e.Message}");
            }
        }

        private static void OnProcessOnOutputDataReceived(object _, DataReceivedEventArgs eventArgs)
        {
            if (!string.IsNullOrEmpty(eventArgs.Data))
            {
                AdvancedProjectBuilder.LogMessage($"{ShellLogName}: {eventArgs.Data}");
            }
        }

        private static void OnProcessOnErrorDataReceived(object _, DataReceivedEventArgs eventArgs)
        {
            if (!string.IsNullOrEmpty(eventArgs.Data))
            {
                AdvancedProjectBuilder.LogWarning($"{ShellLogName}: Error - {eventArgs.Data}");
            }
        }
    }
}
#endif
