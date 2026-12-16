[![license](https://img.shields.io/badge/license-MIT-red.svg)](LICENSE.txt)
[![version](https://img.shields.io/badge/version-1.4.0-brightgreen.svg)](CHANGELOG.md)

# Advanced Project Builder

`version 1.4.0`

## Overview

**Advanced Project Builder** is a Unity tool designed to simplify and automate the build process for your projects directly from the editor (via a dedicated window) and through the command line, making it ideal for continuous integration and delivery (CI/CD) pipelines.

You can create, manage, and save multiple build configurations tailored for different platforms, allowing streamlined local and remote builds.

The packaged editor tool requires Unity **2022.3 LTS or newer**. CI verifies the compatibility
floor on Unity **2022.3.0f1** and the current LTS patch on Unity **2022.3.62f3**. The latter is
also the exact editor version used by this repository's development/test project.

---

## Features

- **Multiple Configuration Support:** Create, duplicate, and manage build configurations for various platforms.
- **Editor Integration:** Easy access through a dedicated Unity Editor window.
- **Command Line Integration:** Fully compatible with command-line builds, enhancing your CI/CD workflows.
- **Cross-Platform Builds:** Supports Android, iOS, Windows 32/64-bit, macOS, and Linux 64-bit.
- **Flexible Overrides:** Easily override any configuration setting via command line parameters.

---

## Upgrading from 1.2

Version 1.3.0 renames two folders (`PlatformsExtensions` → `PlatformExtensions`,
`PlaformExtensions` → `Platforms`) and two classes (`iOSExtension` → `IosExtension`,
`ShellRunnerIOS` → `ShellRunnerMacOS`).

- **Installed 1.2 from the `.unitypackage` and kept the `.meta` files?** Just import the new
  package. Unity matches assets by GUID and moves the existing files to the new paths.
- **Vendored the sources from git without `.meta` files?** Delete
  `Assets/DmytroUdovychenko/AdvancedProjectBuilder/Scripts/` *before* importing. Otherwise
  the old and new files coexist and compilation fails with
  `CS0101: … already contains a definition for 'IosExtension'`.

Your `Configs/*.asset` presets survive either way — they reference the script by GUID, not by
path. All command-line parameters and the `-executeMethod` entry point are unchanged.

---

## Installation

### 1. **Download the Tool**

Clone the repository or download the latest release:

```bash
git clone https://github.com/Udovychenko-Dmytro/Advanced-Project-Builder.git
```

OR

1. Once published, download `AdvancedProjectBuilder-1.4.0.unitypackage` from the
   [GitHub Releases page](https://github.com/Udovychenko-Dmytro/Advanced-Project-Builder/releases).
2. Import it into your Unity project via `Assets > Import Package > Custom Package`.
3. Follow the setup instructions.

The package contains `Scripts`, `Configs`, `Examples`, this README, the CHANGELOG, the
LICENSE, and the PDF guide — nothing else. It ships no signing material, and everything
lands under `Assets/DmytroUdovychenko/AdvancedProjectBuilder/`.

---

## Usage

To open Advanced Project Builder in Unity:

- Navigate to `Tools > DmytroUdovychenko > AdvancedProjectBuilder`

Search **Configurations** by name or filter by platform. Select a row to edit it alongside
the list. In narrow windows use **Open** and **Back**. Choose **+ New Config** to create a
profile or use **...** for Duplicate, Rename, Show in Project and Delete. The profile shows
its target, format, configuration type and latest local result.

Choose **Browse** to set the default output folder. Each profile can override the folder
and scene list. **Build** runs a single profile. Drag rows with filters cleared to set
the order. Check rows for the active platform and use **Build Selected** to run the queue.
The count includes checked profiles hidden by filters. **Clear** resets the selection.

### Build history

**Build History** keeps the last 100 attempts on this machine for this project. Search
by profile name, platform or result. Select an entry for version, build number, Unity
version, source, warnings, duration, player size and the stage where a failure occurred.
Open the saved profile by GUID, reveal the output or ZIP, or open the JSON report.
Missing and replaced artifacts have disabled links. You can still reveal a changed
output folder. Files that have changed stay disabled. Folder checks compare nested
names, file sizes and modification times in the background, skipping Finder and
thumbnail caches. **Clear History** keeps all build files.

History includes the window, CLI and C# API even with **Write Build Report** off.
Validation failures with a resolved profile are recorded. A platform switch and queued
items that never ran do not count. Keep `UserSettings/AdvancedProjectBuilder/BuildHistory.json`
local and out of version control. It contains file paths. Reports next to builds remain
independent, and old reports are not imported.

> **Building for another platform takes two clicks.** If the selected configuration targets a
> platform other than the active one, the editor switches the build target, tells you so, and
> asks you to press **Build** again. Switching schedules a domain reload, so building in the
> same call would build against the previous platform's state. Command-line builds are
> unaffected — they switch synchronously and continue in one invocation.

---

## Configuration Settings

**General Build Settings:**

- `BUILD_CONFIGURATION_NAME` – Name of the configuration asset to load. If omitted, a transient default configuration is used. If a name is provided but no matching config exists, the build fails and the existing names are listed. Configurations may live in sub-folders of `Configs/`, so two of them can share an asset name; a name matching more than one asset also fails the build and lists the conflicting paths instead of picking one arbitrarily.
- `BUILD_PATH` – Exact output for one CLI build, or root folder for a batch.
- `BUILD_SCENES` – Ordered scene asset paths or unique scene names separated by semicolons.
- `WRITE_BUILD_REPORT` – Write a JSON report after success (default true).
- `BUILD_REPORT_METADATA` – Public key=value pairs separated by semicolons, e.g. `sha=abc;run=42`.
- `BUILD_PLATFORM` – [BuildTarget](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/BuildTarget.html)
- `BUILD_OPTION` – [BuildOptions](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/BuildOptions.html)
- `BUILD_DEFINES` – Semicolon-separated, build-only scripting define symbols appended to
  the target's existing Player Settings symbols; Player Settings are not changed
- `BUILD_VERSION` – [Application.version](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Application-version.html)
- `BUILD_VERSION_NUMBER` – Android ([bundleVersionCode](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PlayerSettings.Android-bundleVersionCode.html)), iOS ([buildNumber](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PlayerSettings.iOS-buildNumber.html)), or macOS build number
- `BUILD_PRODUCT_NAME` – [Application.productName](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Application-productName.html)
- `BUNDLE_ID` – [Application.identifier](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Application-identifier.html)
- `CREATE_ZIP` – "true" or "false"

**Unity Services ID Settings:**

- `UNITY_SERVICE_ID_OVERRIDE` – "true" or "false"
- `UNITY_SERVICE_PROJECT_ID` – Your Unity Project ID
- `UNITY_SERVICE_ORGANIZATION_ID` – Your Unity Organization ID

> **Note:** Omit all three to keep the configuration's Unity Services settings. To override
> them, supply both IDs and `-UNITY_SERVICE_ID_OVERRIDE=true`. Use
> `-UNITY_SERVICE_ID_OVERRIDE=false` alone to disable a saved override for this build.

**Android Build Settings:**

- `ANDROID_APP_BUNDLE` – [App Bundle](https://docs.unity3d.com/2022.3/Documentation/Manual/android-BuildProcess.html)
- `ANDROID_SPLIT_BINARY` – [Split Application Binary](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PlayerSettings.Android-splitApplicationBinary.html)
- `ANDROID_USE_KEYSTORE` – "true" or "false"
- `ANDROID_KEYSTORE_PATH`
- `ANDROID_KEYSTORE_PASS`
- `ANDROID_KEYALIAS_NAME`
- `ANDROID_KEYALIAS_PASS` – [Keystore settings](https://docs.unity3d.com/2022.3/Documentation/Manual/class-PlayerSettingsAndroid.html#projectkeystore)

> **Note:** Keystore values are applied individually. Passwords are never stored in the
> config asset (and therefore never in version control). CLI builds resolve them from
> explicit arguments first and then `ANDROID_KEYSTORE_PASS` /
> `ANDROID_KEYALIAS_PASS` environment variables; they never read GUI state. Interactive
> builds use project-scoped, machine-local EditorPrefs and can fall back to the same
> environment variables. Prefer environment variables in CI so passwords don't appear
> in process arguments. The argument parser logs recognized parameter names only.
> Unity and CI tools may log their own command lines. Some build steps also log settings
> and diagnostic paths.

**iOS Build Settings:**

- `APPLE_DEVELOPER_TEAM_ID` – [Apple Developer Team ID](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PlayerSettings.iOS-appleDeveloperTeamID.html)
- `APPLE_BUILD_COCOA_PODS` – [CocoaPods install](https://guides.cocoapods.org/using/using-cocoapods)

---

## Configuration overrides and sequential builds

Enable **Override Scenes** and drag scene assets into the ordered list. The first scene opens at launch.
Leave the switch off to use enabled scenes in Build Settings. Empty overrides, missing scenes and duplicates fail validation.
**Override Build Path** saves an output folder with the configuration. Prefer a relative path such as
`Builds/QA` in shared projects. Otherwise the window uses its global folder. CLI builds require either
an explicit output or a configured folder. Explicit CLI values take precedence.

Select rows for the active platform and click **Build Selected**. For CI, append these arguments to
the existing Unity command with the builder entry point:

```sh
-BUILD_CONFIGURATION_NAME="Demo;Full" -BUILD_PATH="Builds" \
-BUILD_SCENES="Assets/Scenes/Menu.unity;Game" -WRITE_BUILD_REPORT=true \
-BUILD_REPORT_METADATA="sha=abc;run=42"
```

Use your own configuration and scene names. Both configurations are validated before the first build.
They run in order under `Builds/Demo` and `Builds/Full`. The first failure stops the queue.
Use one target per Unity invocation with the matching Unity `-buildTarget` for reliable CI runs.
Shared overrides apply to every configuration. Omit `BUNDLE_ID` and `BUILD_PRODUCT_NAME` in batches.
Pass each option once as `-NAME=value`. Omit unused options. Missing values and lists
containing only separators fail validation. To keep preset defines, omit `BUILD_DEFINES`.

For Windows and Linux, put the executable in its own player folder, for example
`Builds/Demo/Game.exe`. ZIP includes every file in that folder. Preflight rejects a ZIP
source that contains the project Assets folder and files blocking the output directory.

Reports use schema version 1 and append `.buildreport.json` to the ZIP name, or to the output
artifact name when ZIP is disabled. Windows and Linux use the player folder as the artifact.
The report contains paths, build settings, scenes, warnings, timing and optional metadata.
Review it before sharing. Keep passwords and tokens out of metadata and command lines.

## Command Line Builds

> **Note:** Build failures are reported through the Unity process exit code — a failed build,
> an empty build path, a missing named configuration, or a failed platform switch all exit
> non-zero, so CI can fail the job.

> **Strict validation — ⚠️ changed in 1.3.0.** A parameter that is passed but holds an
> *invalid* value now fails the build instead of being silently ignored:
>
> - an unknown or out-of-range `-BUILD_PLATFORM` (a typo such as `Andriod`, or `999`);
> - an unknown `-BUILD_OPTION` token;
> - a non-boolean value for any `true`/`false` parameter (for example `-CREATE_ZIP="yes"`);
> - an incomplete Android keystore, or an incomplete `-UNITY_SERVICE_*` group;
> - a `-BUILD_CONFIGURATION_NAME` that matches two configurations in different sub-folders.
>
> A *missing* (unset) parameter is still skipped without error — only present-but-invalid
> values fail. Pipelines that were passing typo'd values will start failing, which is the
> point: before 1.3.0 they produced a green build against the wrong settings. Interactive
> builds log the error and abort cleanly instead of surfacing an exception.

> **Preflight:** Before switching the active platform or changing PlayerSettings, the builder
> verifies the target module, enabled scenes, output path/extension, GUI-generated filename
> segments, C# conditional symbols, platform bundle ID and build-number rules, Unity Services
> overrides, and required signing files/IDs/passwords. All detected problems are reported
> together.

> **Note:** Player/Project settings changed by a build (versions, bundle id,
> Unity Services IDs, keystore) are restored to their pre-build values afterwards.
> The active build target is intentionally not switched back. On macOS, ZIP archives of
> directories are created with `ditto`, preserving the `.app` structure, executable
> permissions and symlinks. Windows and Linux ZIPs contain the whole dedicated player
> folder, including sibling data and library files.

Use the following example format for command line builds for the Windows machine:

```bash
@echo off

set UNITY_PATH=D:\Unity\2022.3.62f3\Editor\Unity.exe
set PROJECT_PATH=C:\Projects\advanced-project-builder
set BUILD_METHOD=DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine.Build
set BUILD_PATH_NAME=C:\Builds
set PRODUCT_NAME=AdvancedProjectBuilder
set BUILD_FILE_NAME=Commandline-Android.apk

rem Supply ANDROID_KEYSTORE_PATH, ANDROID_KEYSTORE_PASS and ANDROID_KEYALIAS_PASS
rem through your CI secret store/environment.

%UNITY_PATH% ^
  -batchmode ^
  -quit ^
  -projectPath "%PROJECT_PATH%" ^
  -executeMethod "%BUILD_METHOD%" ^
  -logFile "%BUILD_PATH_NAME%\\build.log" ^
  -BUILD_PATH="%BUILD_PATH_NAME%\\%BUILD_FILE_NAME%" ^
  -BUILD_PLATFORM="Android" ^
  -BUILD_OPTION="Development;CompressWithLz4HC" ^
  -BUILD_DEFINES="DEBUG;ENABLE_LOGS" ^
  -CREATE_ZIP="true" ^
  -UNITY_SERVICE_ID_OVERRIDE="true" ^
  -UNITY_SERVICE_PROJECT_ID="00000000-0000-0000-0000-000000000000" ^
  -UNITY_SERVICE_ORGANIZATION_ID="example-studio" ^
  -BUILD_PRODUCT_NAME="%PRODUCT_NAME%" ^
  -BUNDLE_ID="com.example.game" ^
  -BUILD_VERSION="333" ^
  -BUILD_VERSION_NUMBER="444" ^
  -ANDROID_APP_BUNDLE="false" ^
  -ANDROID_SPLIT_BINARY="false" ^
  -ANDROID_USE_KEYSTORE="true" ^
  -ANDROID_KEYSTORE_PATH="%ANDROID_KEYSTORE_PATH%" ^
  -ANDROID_KEYALIAS_NAME="Advanced Project Builder"
```


Use the following example format for command line builds for the MacOs machine:

```bash
#!/usr/bin/env bash

UNITY_PATH="/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity"
PROJECT_PATH="${PROJECT_PATH:-$HOME/Projects/advanced-project-builder}"
BUILD_METHOD="DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine.Build"
BUILD_PATH_NAME="${BUILD_PATH_NAME:-$HOME/Builds}"
PRODUCT_NAME="AdvancedProjectBuilder"
BUILD_FILE_NAME="test.apk"

# Export ANDROID_KEYSTORE_PATH, ANDROID_KEYSTORE_PASS and ANDROID_KEYALIAS_PASS
# from your CI secret store/environment.

"$UNITY_PATH" \
  -batchmode \
  -quit \
  -projectPath "$PROJECT_PATH" \
  -executeMethod "$BUILD_METHOD" \
  -logFile "$BUILD_PATH_NAME/build.log" \
  \
  -BUILD_CONFIGURATION_NAME="Android_Release" \
  -BUILD_PATH="$BUILD_PATH_NAME/$BUILD_FILE_NAME" \
  -BUILD_PLATFORM="Android" \
  -BUILD_OPTION="Development;CompressWithLz4HC" \
  -BUILD_DEFINES="DEBUG;ENABLE_LOGS" \
  -CREATE_ZIP="true" \
  \
  -BUILD_PRODUCT_NAME="$PRODUCT_NAME" \
  -BUNDLE_ID="com.example.game" \
  -BUILD_VERSION="111" \
  -BUILD_VERSION_NUMBER="222" \
  \
  -ANDROID_APP_BUNDLE="false" \
  -ANDROID_SPLIT_BINARY="false" \
  -ANDROID_USE_KEYSTORE="true" \
  -ANDROID_KEYSTORE_PATH="$ANDROID_KEYSTORE_PATH" \
  -ANDROID_KEYALIAS_NAME="Advanced Project Builder"
```




Parameters can override configuration file settings or fully define builds directly from the command line.

---

## License

This project is licensed under the MIT License – see the [LICENSE](LICENSE.txt) file for details.

## Contact

For any questions, suggestions, or feedback, please contact:

- **LinkedIn:** [https://www.linkedin.com/in/dmytro-udovychenko/](https://www.linkedin.com/in/dmytro-udovychenko/)
