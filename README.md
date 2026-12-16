# Advanced Project Builder

<div align="center">

### Automate Your Unity Build Pipeline

Configuration-driven builds for the editor window and for CI

[![Unity](https://img.shields.io/badge/Unity-2022.3%2B-black?style=flat-square&logo=unity&logoColor=white)](#requirements)
[![version](https://img.shields.io/badge/version-1.4.0-blue?style=flat-square&label=Version)](Assets/DmytroUdovychenko/AdvancedProjectBuilder/CHANGELOG.md)
[![license](https://img.shields.io/badge/license-MIT-brightgreen?style=flat-square&label=License)](Assets/DmytroUdovychenko/AdvancedProjectBuilder/LICENSE.txt)
![platform](https://img.shields.io/badge/Platform-Editor%20Only-blue?style=flat-square)

<!-- Enable the download badge after publication.
[![download](https://img.shields.io/badge/download-Advanced_Project_Builder_1.4.0-2ea44f?style=for-the-badge&logo=unity&logoColor=white&labelColor=555555)](https://github.com/Udovychenko-Dmytro/Advanced-Project-Builder/releases/download/v1.4.0/AdvancedProjectBuilder-1.4.0.unitypackage)
-->

</div>

---

A Unity editor tool that automates the build process from a dedicated editor window and from
the command line, so the same build configuration drives a local build and a CI job.

Create as many build configurations as you need, store them as assets next to the project,
and override any of them per invocation with command-line parameters.

---

## Requirements

The tool requires Unity **2022.3 LTS or newer** and has no package dependencies beyond the
editor itself. It is verified on Unity **2022.3.0f1** (the compatibility floor) and on Unity
**2022.3.62f3**, which is also the editor this project is pinned to.

Building for a platform still requires that platform's Unity module — plus the Android SDK
for Android, and macOS with Xcode (and CocoaPods, if used) for iOS and macOS.

---

## Installation

This source tree targets `version 1.4.0`.

**From a release, once published**

1. Download `AdvancedProjectBuilder-1.4.0.unitypackage` from the
   [Releases page](https://github.com/Udovychenko-Dmytro/Advanced-Project-Builder/releases).
2. Import it via `Assets > Import Package > Custom Package`.

**From source**

```bash
git clone https://github.com/Udovychenko-Dmytro/Advanced-Project-Builder.git
```

Copy `Assets/DmytroUdovychenko/AdvancedProjectBuilder/` into your project. Take `Tests/`
along only if you want to run the EditMode suite — it is excluded from the released package.

Upgrading from 1.2 renames folders and classes; the migration notes are in the
[package README](Assets/DmytroUdovychenko/AdvancedProjectBuilder/README.md#upgrading-from-12).

---

## Editor usage

Open `Tools > DmytroUdovychenko > AdvancedProjectBuilder`.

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

When the configuration targets a platform other than the active one, the editor switches the
build target, reports it, and asks you to press **Build** again: switching schedules a domain
reload, so building in the same call would build against the previous target. Batch mode
switches synchronously and continues without a second call.

---

## Command-line builds

Entry point:

```text
DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine.Build
```

```bash
#!/usr/bin/env bash
UNITY_PATH="/Applications/Unity/Hub/Editor/2022.3.62f3/Unity.app/Contents/MacOS/Unity"
PROJECT_PATH="${PROJECT_PATH:-$HOME/Projects/my-game}"
BUILD_PATH_NAME="${BUILD_PATH_NAME:-$HOME/Builds}"

# ANDROID_KEYSTORE_PASS and ANDROID_KEYALIAS_PASS come from the CI secret store.

"$UNITY_PATH" \
  -batchmode \
  -quit \
  -projectPath "$PROJECT_PATH" \
  -executeMethod "DmytroUdovychenko.AdvancedProjectBuilderTool.AdvancedProjectBuilderCommandLine.Build" \
  -logFile "$BUILD_PATH_NAME/build.log" \
  -BUILD_CONFIGURATION_NAME="Android_Release" \
  -BUILD_PATH="$BUILD_PATH_NAME/game.apk" \
  -BUILD_PLATFORM="Android" \
  -BUILD_OPTION="Development;CompressWithLz4HC" \
  -BUILD_DEFINES="DEBUG;ENABLE_LOGS" \
  -BUNDLE_ID="com.example.game" \
  -BUILD_VERSION="1.3.0" \
  -BUILD_VERSION_NUMBER="42" \
  -CREATE_ZIP="true" \
  -ANDROID_USE_KEYSTORE="true" \
  -ANDROID_KEYSTORE_PATH="$ANDROID_KEYSTORE_PATH" \
  -ANDROID_KEYALIAS_NAME="Advanced Project Builder"
```

Explicit parameters override a temporary copy of the configuration. Omit unused arguments.
See [sequential builds](Assets/DmytroUdovychenko/AdvancedProjectBuilder/README.md#configuration-overrides-and-sequential-builds) for batch examples. Omitting
`-BUILD_CONFIGURATION_NAME` builds from a transient default configuration.

**Failures exit non-zero.** A failed build, an empty build path, a missing named
configuration, or a failed platform switch all fail the Unity process, so CI fails the job.

**Present-but-invalid values fail the build** rather than being ignored: an unknown build
target or build option, a non-boolean value for a `true`/`false` parameter, an incomplete
keystore set, an incomplete `-UNITY_SERVICE_*` group, or a configuration name that matches
two assets. A parameter you do not pass at all is simply skipped.

**Before touching anything**, a preflight pass validates the target module, enabled scenes,
output path and extension, bundle IDs, build numbers, Unity Services overrides, and signing
material, and reports every problem it finds at once.

**Player and project settings are restored** after the build (versions, bundle id, cloud IDs,
signing and export mode). The active build target is deliberately left switched.

---

## Parameters

Full descriptions, notes, and links to the underlying Unity APIs are in the
[package README](Assets/DmytroUdovychenko/AdvancedProjectBuilder/README.md#configuration-settings)
and in the [PDF guide](Assets/DmytroUdovychenko/AdvancedProjectBuilder/Advanced%20Project%20Builder%20Tool.pdf).

**General**

| Parameter | Meaning |
|---|---|
| `BUILD_CONFIGURATION_NAME` | One name or a semicolon-separated queue. Omit for a transient default |
| `BUILD_PATH` | Exact output for one build, root folder for a queue. Defaults to the configuration folder override |
| `BUILD_SCENES` | Ordered scene paths or unique names separated by semicolons |
| `WRITE_BUILD_REPORT` | Write a JSON report beside the final artifact (default true) |
| `BUILD_REPORT_METADATA` | Public report fields such as `sha=abc;run=42` |
| `BUILD_PLATFORM` | `Android`, `iOS`, `StandaloneOSX`, `StandaloneWindows`, `StandaloneWindows64`, `StandaloneLinux64` |
| `BUILD_OPTION` | `BuildOptions` values separated by `;` |
| `BUILD_DEFINES` | Build-only scripting defines separated by `;`; Player Settings are not modified |
| `BUILD_VERSION` | Application version |
| `BUILD_VERSION_NUMBER` | Store build number (Android `bundleVersionCode`, iOS/macOS build number) |
| `BUILD_PRODUCT_NAME` | Product name |
| `BUNDLE_ID` | Bundle identifier |
| `CREATE_ZIP` | `true` / `false` — archive the build output |

**Unity Services** — omit all three to keep the preset. Supply both IDs with `true`.
Use `-UNITY_SERVICE_ID_OVERRIDE=false` alone to disable a preset override.

| Parameter | Meaning |
|---|---|
| `UNITY_SERVICE_ID_OVERRIDE` | `true` / `false` |
| `UNITY_SERVICE_PROJECT_ID` | Unity project ID |
| `UNITY_SERVICE_ORGANIZATION_ID` | Unity organization ID |

**Android**

| Parameter | Meaning |
|---|---|
| `ANDROID_APP_BUNDLE` | `true` for AAB, `false` for APK |
| `ANDROID_SPLIT_BINARY` | Split application binary |
| `ANDROID_USE_KEYSTORE` | `true` / `false` |
| `ANDROID_KEYSTORE_PATH` | Keystore file |
| `ANDROID_KEYSTORE_PASS` | Keystore password — prefer the environment variable |
| `ANDROID_KEYALIAS_NAME` | Key alias |
| `ANDROID_KEYALIAS_PASS` | Key alias password — prefer the environment variable |

**iOS / macOS**

| Parameter | Meaning |
|---|---|
| `APPLE_DEVELOPER_TEAM_ID` | Apple Developer Team ID |
| `APPLE_BUILD_COCOA_PODS` | Run `pod install` on the generated Xcode project |

### Signing secrets

Passwords are never serialized into a configuration asset. Command-line builds read them from
the explicit arguments first and then from the `ANDROID_KEYSTORE_PASS` and
`ANDROID_KEYALIAS_PASS` environment variables; editor builds use machine-local EditorPrefs
with the same environment fallback. Prefer the environment variables in CI so passwords never
appear in process arguments. The argument parser logs recognized parameter names only.
Build steps may log settings and paths. Unity and CI tools may record the command line.

No signing key ships with this repository or with the released package; provide your own.

---

## Repository layout

```text
Assets/DmytroUdovychenko/AdvancedProjectBuilder/
├── Scripts/Editor/            # the tool (assembly AdvancedProjectBuilder.Editor)
│   ├── PlatformExtensions/    # per-platform build steps
│   └── Utils/                 # preflight, settings snapshot, archiving, shell runner
├── Tests/Editor/              # EditMode tests (not part of the released package)
├── Configs/                   # ready-made configuration presets
├── Examples/                  # example CLI scripts and an empty scene
├── Advanced Project Builder Tool.pdf
├── README.md, CHANGELOG.md, LICENSE.txt
```

---

## Tests

The EditMode suite covers CLI parsing and strict validation, build-entry validation and
preflight, the settings snapshot round-trip, archiving, and the shell-runner timeout guard.
Run it from the Test Runner window, or headless:

```bash
"$UNITY_PATH" -batchmode -nographics -runTests -projectPath . -testPlatform EditMode -testResults results.xml
```

---

## Documentation

- [PDF guide](Assets/DmytroUdovychenko/AdvancedProjectBuilder/Advanced%20Project%20Builder%20Tool.pdf) — the illustrated walkthrough
- [Package README](Assets/DmytroUdovychenko/AdvancedProjectBuilder/README.md) — full parameter reference and behavior notes
- [CHANGELOG](Assets/DmytroUdovychenko/AdvancedProjectBuilder/CHANGELOG.md) — what changed per release

---

## License

MIT — see [LICENSE.txt](Assets/DmytroUdovychenko/AdvancedProjectBuilder/LICENSE.txt).

## Contact

- **LinkedIn:** [https://www.linkedin.com/in/dmytro-udovychenko/](https://www.linkedin.com/in/dmytro-udovychenko/)
