#if UNITY_EDITOR

using UnityEditor;
using UnityEditor.Build;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public static class DefineSymbolsEditor
    {
        public static void SetDefineSymbols(BuildTargetGroup targetGroup, string[] define)
        {
            // A null array means the config never had defines set (fresh asset or a CLI
            // build without -BUILD_DEFINES) — keep the existing Player Settings defines.
            // An empty array is an explicit request to clear them.
            if (define == null)
            {
                AdvancedProjectBuilder.LogMessage("No define symbols specified — keeping existing Player Settings defines.");
                return;
            }

            if (!AdvancedProjectBuilderUtility.TryGetNamedBuildTarget(targetGroup, out NamedBuildTarget namedBuildTarget))
            {
                AdvancedProjectBuilder.LogError($"Cannot set define symbols for build target group '{targetGroup}'.");
                return;
            }

            string defineSymbols = string.Join(";", define);
            PlayerSettings.SetScriptingDefineSymbols(namedBuildTarget, defineSymbols);
            AdvancedProjectBuilder.LogMessage($"Set DefineSymbols: {defineSymbols}");
        }
    }
}

#endif