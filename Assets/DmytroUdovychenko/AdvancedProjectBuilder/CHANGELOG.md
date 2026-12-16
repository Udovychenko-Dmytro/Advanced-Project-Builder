# Changelog

All notable changes to Advanced Project Builder are documented here.
This project adheres to [Semantic Versioning](https://semver.org/).

## [1.4.0] - Release candidate

- Fixed output links after failed post-processing. History now checks nested file metadata and handles equivalent output paths on case-insensitive volumes.
- Updated the configuration window with side-by-side editing, compact navigation, filters, grouped settings and last-build status.
- Added local history for the last 100 build attempts with results, failure stages and links to profiles and artifacts.
- Updated the illustrated PDF with a quick start, queue examples, report settings and troubleshooting.

- Added ordered scene overrides, configuration output folders, sequential builds and JSON reports.
- CLI builds use temporary copies and reject duplicate or blank arguments, composite targets and empty option lists.
- Fixed the Unity Services disable flag for saved presets and rejected missing CLI values and empty define lists.
- Checked output folders before starting a queue and prevented Windows/Linux ZIPs from including the project root.
- Kept saved configurations loaded until the entire build queue and its reports finish.
- Fixed define removal in the inspector and added scrolling to the configuration list.
- Updated Android split binary settings for Unity 6 while keeping Unity 2022.3 support.
- Stopped logging unknown command-line arguments. Report metadata rejects common secret names.
- Fixed relative ZIP paths on macOS and preserved previous archives when compression fails.

## [1.3.0] - 2026-07-24

The packaged tool requires **Unity 2022.3 LTS or newer**. CI verifies the compatibility
floor on **Unity 2022.3.0f1** and the current LTS patch on **Unity 2022.3.62f3**; the latter
is also the repository development/test project version.

### Fixed
- **Building from the window no longer races the platform switch.** When the configuration
  targets another platform, the editor switches, tells you so, and asks you to press Build
  again — `SwitchActiveBuildTarget` schedules a domain reload, so building in the same call
  built against the previous platform's state. Batch-mode builds are unchanged: they switch
  synchronously and continue.
- **Build failures are surfaced as a dialog**, not only written to the Console.
- **Windows and Linux file names no longer contain empty brackets** — those targets have no
  store build number, so `Game_v1.0.0()_Dev` is now `Game_v1.0.0_Dev`.
- **The build log no longer masks non-secrets.** Only `*_PASS` values are hidden;
  `ANDROID_KEYSTORE_PATH`, `ANDROID_KEYALIAS_NAME` and `ANDROID_USE_KEYSTORE` are printed
  again. A wrong keystore path is a common CI failure and masking it made the log useless
  for diagnosing one.
- **A configuration that cannot be found now lists the ones that exist**, instead of only
  naming the one that does not.
- **The configuration list refreshes** when assets are created, deleted or renamed outside
  the window.
- **Importing defines** reports how many symbols were imported.
- **GUI config rename** no longer renames the asset on every keystroke (now commits on
  Enter / focus loss via `DelayedTextField`) and correctly detects a successful rename
  (`AssetDatabase.RenameAsset` returns an empty string on success — the previous
  `MoveAsset().StartsWith("Assets/")` check was inverted, so the save never ran). The
  existing object reference is retained, avoiding invalid backslash-based AssetDatabase
  paths on Windows.
- Incomplete Android keystore now aborts both GUI and CLI build flows before
  `BuildPlayer`, so stale credentials cannot silently sign a release.
- Existing third-party `IPlatformSpecifics` implementations remain compatible:
  archive-path customization is now an optional `IArchivePathProvider`.
- The bundle ID is now written to the **configuration's own** build target group. The previous
  `PlayerSettings.applicationIdentifier` setter wrote to whichever group was active, while the
  settings snapshot captured and restored an explicit one; the two matched only because the
  platform switch happens first. Both sides are explicit now, so the pairing no longer depends
  on call order.
- Dotted output directories retain their complete ZIP name and are archived as ordinary
  folders; only `.app` directories are treated as bundles.
- Shell-backed archive paths containing quotes are handled literally.

### Changed — ⚠️ breaking
- **An incomplete Unity Services override now fails the build.** If any of
  `-UNITY_SERVICE_ID_OVERRIDE`, `-UNITY_SERVICE_PROJECT_ID` or
  `-UNITY_SERVICE_ORGANIZATION_ID` is passed, all three must be. Passing none of them is
  still fine, and `-UNITY_SERVICE_ID_OVERRIDE="false"` still disables the override without
  the IDs (the other two are then ignored with a warning). Previously an incomplete set was
  skipped without a word, so a mistyped CI variable name produced a green build pointing at
  the wrong Unity project.
- **A duplicate configuration name now fails the build.** Configurations may live in
  sub-folders of `Configs/`, so two of them can share an asset name;
  `-BUILD_CONFIGURATION_NAME` used to pick one arbitrarily. It now fails and lists the
  conflicting asset paths.
- **Upgrading from 1.2 — delete `Assets/DmytroUdovychenko/AdvancedProjectBuilder/Scripts/`
  before importing.** Folders were renamed in this release. Importing the `.unitypackage`
  over an installation that still has its `.meta` files is safe — Unity matches assets by
  GUID and moves the existing ones — so you can skip this step if you installed 1.2 from a
  released package and kept the `.meta` files in version control. If the sources were
  vendored from git without `.meta` files, the old and new paths coexist and compilation
  fails with `CS0101: the namespace 'DmytroUdovychenko.AdvancedProjectBuilderTool' already
  contains a definition for 'IosExtension'`. This cannot be repaired automatically:
  duplicate types break compilation, and any cleanup script would need the project to
  compile first. Your `Configs/*.asset` presets survive either way — they reference the
  script by GUID, not by path.
- **Renamed folders and types.**
  - `Scripts/Editor/PlatformsExtensions/` → `Scripts/Editor/PlatformExtensions/`
  - `Scripts/Editor/PlatformsExtensions/PlaformExtensions/` →
    `Scripts/Editor/PlatformExtensions/Platforms/` (the old name was a typo)
  - `iOSExtension` → `IosExtension` (C# type names are PascalCase)
  - `ShellRunnerIOS` → `ShellRunnerMacOS` (it is about the editor's OS, not the iOS target)

  **Unchanged:** `IPlatformSpecifics`, `IArchivePathProvider`, `AdvancedProjectBuilderConfig`,
  `AdvancedProjectBuilderSettings`, the `-executeMethod` entry point, and every command-line
  parameter. Only the two folder names and the two class names above changed.
- **Assembly definition.** The tool now compiles into its own editor assembly,
  `AdvancedProjectBuilder.Editor`, instead of the project-wide `Assembly-CSharp-Editor`.
  Scripts in the predefined assemblies keep working with no setup (the assembly is
  auto-referenced), so an existing `Assets/Editor/MyBuildHooks.cs` that calls
  `AdvancedProjectBuilder.Build(...)` needs no change. Projects that use their own editor
  assembly definitions can now reference the tool explicitly — previously they could not
  reach it at all.
- **Strict CLI validation** — ⚠️ breaking for pipelines that pass invalid values. An
  explicitly passed but invalid value now fails the build
  instead of being silently ignored:
  - unknown or out-of-range `-BUILD_PLATFORM` (e.g. a typo like `Andriod`, or `999`);
  - unknown `-BUILD_OPTION` token;
  - non-boolean value for any `true`/`false` parameter (e.g. `-CREATE_ZIP="yes"`);
  - Android keystore enabled but with a missing path, alias name, or either password.
  A *missing* (unset) parameter is still skipped without error — only present-but-invalid
  values fail. GUI builds log and abort cleanly without leaking an exception into the
  editor. Pipelines that were passing typo'd values will now fail, which is the intent
  (no more green CI on a wrong build).
- Command-line builds exit non-zero on failure (failed build result, empty build path,
  missing named config, or failed platform switch).
- Config/CLI define symbols are passed through `BuildPlayerOptions.extraScriptingDefines`,
  so they affect the current player build without waiting for a domain reload or mutating
  Player Settings.

### Added
- **Build preflight validation** runs before platform switching or PlayerSettings mutation and
  reports all detected problems together: missing target module/scenes, invalid output paths
  or extensions, GUI filename segments, invalid C# conditional symbols, platform bundle
  IDs/build numbers, incomplete Unity Services overrides, and missing signing
  files/IDs/passwords.
- **`ProjectSettingsSnapshot`** — Player/Project settings mutated by a build (versions,
  bundle id, cloud IDs, Android export mode/keystore, `createXcodeProject`) are snapshotted before
  and restored after the build, so a build no longer permanently changes project state.
  (The active build target is intentionally not switched back.)
- **Windows standalone** archiving (archives the whole output folder) and **macOS** `.app`
  archiving via `ditto` (preserves the bundle root, exec permissions, and symlinks).
- **Linux standalone** registration and complete player-folder archiving; GUI builds use a
  dedicated output directory so ZIPs cannot capture files from another build.
- Shipped Windows presets now target 64-bit Windows and are covered by the Windows64 QA lane.
- A GitHub Actions gate for static/QA-report contracts, EditMode tests on the Unity
  2022.3.0f1 compatibility floor and the pinned Unity 2022.3.62f3 development version,
  a real StandaloneOSX smoke build, and validated release-package export/import on a
  dedicated self-hosted macOS runner.
- A single public `AdvancedProjectBuilderSettings.Version` source of truth, a rewritten
  PDF user guide, and a `.unitypackage` release pipeline. The package contract
  excludes QA/tests/signing material, byte-compares every payload with the repository,
  and smoke-imports the result into a blank Unity 2022.3 project.
- Machine-local **EditorPrefs password fields** in the GUI; keystore/keyalias passwords are
  `[NonSerialized]`. CLI resolves them from arguments → environment and never reads GUI
  state. GUI preferences are scoped by project and config asset, with environment fallback.
  Previously serialized password fields have been removed from every shipped config.
- **EditMode test suite** (`Tests/Editor/`): CLI argument parsing and CLI→config mapping,
  strict-validation throws, Android secret-resolution chain, `ProjectSettingsSnapshot`
  round-trip, `ArchiveUtility` (file / directory / bundle branches), and build-entry
  validation.

### Robustness
- `AdvancedProjectBuilder.Build` reports its outcome (`Succeeded` / `Failed` /
  `PlatformSwitched`) instead of returning `void`, so an editor script can react to a failed
  build. Callers that ignore the result are unaffected. The builder itself never opens
  dialogs — that would block batch runs — the window decides what the user sees.
- `ShellRunner.Run` throws `PlatformNotSupportedException` on editors without shell support
  instead of returning `0`, which reported success for a command that never ran.
- **Shell hang-guard** — a stuck `pod install` / `ditto` no longer blocks the build forever.
  `ShellRunner.DefaultTimeoutSeconds` (default 30 min; `0` disables) bounds the wait; on
  timeout the process is terminated and the build fails with a clear `TimeoutException`.

### Security
- Keystore and keyalias passwords are never serialized into config assets or version
  control.
- GUI signing secrets are project-scoped and cannot override CLI/CI environment secrets.
- The shipped release preset no longer enables a bundled signing identity, and the
  demonstration private keystore has been removed. Signing material must be supplied by
  the project or CI secret store.
