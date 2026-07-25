#if UNITY_EDITOR

using System;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public static class ShellRunner
    {
        // Hang guard: a stuck `pod install` / `ditto` would otherwise block the build forever
        // (the process is waited on with no timeout). This bounds that wait. It is generous by
        // design — long-but-legitimate installs must still complete. Set to 0 (or negative) to
        // disable, or override before a build (e.g. from a CI bootstrap script) if needed.
        public static int DefaultTimeoutSeconds = 30 * 60;

        public static int Run(string workingDir, string command)
        {
            return Run(workingDir, command, DefaultTimeoutSeconds);
        }

        public static int Run(string workingDir, string command, int timeoutSeconds)
        {
#if UNITY_EDITOR_OSX
            return ShellRunnerMacOS.Run(workingDir, command, timeoutSeconds);
#else
            // Unreachable today — both callers (CocoaPods, ditto archiving) already guard on the
            // editor OS. Returning 0 here would report success for a command that never ran, so
            // a future caller that forgets its guard fails loudly instead of silently.
            throw new PlatformNotSupportedException(
                $"Shell commands are only supported in the macOS editor. Command: {command}");
#endif
        }

        /// <summary>Quotes one value as a literal POSIX-shell argument.</summary>
        internal static string QuoteShellArgument(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            return "'" + value.Replace("'", "'\"'\"'") + "'";
        }
    }
}
#endif
