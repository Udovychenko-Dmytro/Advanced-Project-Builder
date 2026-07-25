[![license](https://img.shields.io/badge/license-MIT-red.svg)](LICENSE.txt)
[![version](https://img.shields.io/badge/version-1.3.0-brightgreen.svg)](CHANGELOG.md)

# Advanced Project Builder

`version 1.3.0`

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

1. Download `AdvancedProjectBuilder.unitypackage` from the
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

The window displays your build configurations and provides four main actions:

- **Build** – Initiate the build process with the selected configuration.
- **Open** – View and edit the selected configuration.
- **Duplicate** – Copy an existing configuration.
- **Delete** – Remove an existing configuration.

---

## Configuration Settings

**General Build Settings:**

- `BUILD_CONFIGURATION_NAME` – Name of the configuration asset to load. If omitted or empty, a transient default configuration is used. If a name is provided but no matching config exists, the build fails.
- `BUILD_PATH` – Path for the build.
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

> **Note:** these three go together. Passing *some* of them fails the build, so a mistyped CI
> variable name cannot silently produce a build pointing at the wrong Unity project. Passing
> none of them is fine — the override is simply not applied — and
> `-UNITY_SERVICE_ID_OVERRIDE="false"` disables it without the IDs.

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
> in process arguments. Only the two `*_PASS` values are masked in the build log — the
> keystore path and alias name are printed, because a wrong keystore path is a common CI
> failure and hiding it makes the log useless for diagnosing one.

**iOS Build Settings:**

- `APPLE_DEVELOPER_TEAM_ID` – [Apple Developer Team ID](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PlayerSettings.iOS-appleDeveloperTeamID.html)
- `APPLE_BUILD_COCOA_PODS` – [CocoaPods install](https://guides.cocoapods.org/using/using-cocoapods)

---

## Command Line Builds

> **Note:** Build failures are reported through the Unity process exit code — a failed build,
> an empty build path, a missing named configuration, or a failed platform switch all exit
> non-zero, so CI can fail the job.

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
  -BUILD_CONFIGURATION_NAME="" ^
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
