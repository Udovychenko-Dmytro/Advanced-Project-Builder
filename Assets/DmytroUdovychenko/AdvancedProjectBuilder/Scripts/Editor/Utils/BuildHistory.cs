using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    // Store only display data. Never serialize the config, CLI arguments, metadata, or log messages.
    [Serializable]
    internal sealed class BuildRecord
    {
        public string configuration, guid, target, type, source, unity, version, number;
        public string result = "Failed", stage = "Validation";
        public long completedUtc, bytes;
        public int warnings;
        public double seconds;
        public Artifact output, archive, report;

        internal BuildRecord(AdvancedProjectBuilderConfig config, string source)
        {
            configuration = config.name;
            guid = config.SourceGuid ?? GuidOf(config);
            target = config.BuildTarget.ToString();
            type = config.BuildConfigType.ToString();
            this.source = source;
            unity = Application.unityVersion;
            version = config.BuildVersion;
            number = config.BundleVersionNumber;
        }

        internal static string GuidOf(AdvancedProjectBuilderConfig config) =>
            EditorUtility.IsPersistent(config) ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(config)) : "";

        internal void RecordPlayerResult(BuildResult value)
        {
            // Success is final only after post-processing, ZIP, reporting and settings restoration.
            result = value == BuildResult.Cancelled ? "Cancelled" : "Failed";
        }

        internal void PostprocessOutput(string outputPath, Action postprocess)
        {
            // Even a failed pod install can change the exported project.
            try { postprocess(); }
            finally { output = Artifact.Capture(outputPath); }
        }

        internal void Complete(double duration)
        {
            completedUtc = DateTime.UtcNow.Ticks;
            seconds = duration;
            BuildHistory.Local.Add(this);
        }

        [Serializable]
        internal sealed class Artifact
        {
            public string path;
            public long modifiedUtc, size;
            public bool replaced;
            public string directoryStamp;
            internal bool IsDirectory => size == -1;

            // Directory mtimes miss nested edits and change when Finder adds .DS_Store.
            // Hash metadata only. Never read player contents or descend through links.
            private static string Stamp(DirectoryInfo root, CancellationToken token)
            {
                try
                {
                    if ((root.Attributes & FileAttributes.ReparsePoint) != 0) return null;
                    using var hash = SHA256.Create();
                    using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
                    using var writer = new BinaryWriter(stream);
                    var pending = new Stack<DirectoryInfo>();
                    pending.Push(root);
                    while (pending.Count > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        var entries = pending.Pop().GetFileSystemInfos();
                        Array.Sort(entries, (a, b) => string.CompareOrdinal(a.Name, b.Name));
                        foreach (var entry in entries)
                        {
                            token.ThrowIfCancellationRequested();
                            if (entry.Name == ".DS_Store" || entry.Name == "Thumbs.db") continue;
                            writer.Write(entry.FullName.Substring(root.FullName.Length));
                            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                            {
                                writer.Write(-2L);
                                continue;
                            }
                            if (entry is DirectoryInfo folder)
                            {
                                writer.Write(-1L);
                                pending.Push(folder);
                            }
                            else
                            {
                                writer.Write(((FileInfo)entry).Length);
                                writer.Write(entry.LastWriteTimeUtc.Ticks);
                            }
                        }
                    }
                    writer.Flush();
                    stream.FlushFinalBlock();
                    return Convert.ToBase64String(hash.Hash);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { return null; } // Unreadable metadata cannot fail a build.
            }

            private static string Normalize(string value)
            {
                var root = Path.GetPathRoot(value);
                var trimmed = value.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return trimmed.Length < root.Length ? root : trimmed;
            }

            internal static Artifact Capture(string path)
            {
                if (string.IsNullOrEmpty(path)) return null;
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists)
                        return new Artifact { path = info.FullName, modifiedUtc = info.LastWriteTimeUtc.Ticks, size = info.Length };
                    var folder = new DirectoryInfo(Normalize(Path.GetFullPath(path)));
                    if (folder.Exists)
                        return new Artifact { path = folder.FullName, modifiedUtc = folder.LastWriteTimeUtc.Ticks, size = -1,
                            directoryStamp = Stamp(folder, CancellationToken.None) };
                }
                catch (Exception) { /* An unreadable file must never fail a build. */ }
                return null;
            }

            internal string State() => CheckState(CancellationToken.None);

            internal string CheckState(CancellationToken token)
            {
                if (replaced) return "Replaced";
                if (IsDirectory)
                {
                    if (!Directory.Exists(path)) return File.Exists(path) ? "Changed" : "Missing";
                    var directory = new DirectoryInfo(path);
                    // Older history entries only stored the top-level timestamp.
                    if (string.IsNullOrEmpty(directoryStamp))
                        return modifiedUtc == directory.LastWriteTimeUtc.Ticks ? "" : "Changed";
                    return Stamp(directory, token) == directoryStamp ? "" : "Changed";
                }
                if (!File.Exists(path)) return Directory.Exists(path) ? "Changed" : "Missing";
                var current = Capture(path);
                if (current == null) return "Missing";
                return modifiedUtc == current.modifiedUtc && size == current.size ? "" : "Changed";
            }

            internal bool CanRevealDirectory() => IsDirectory && !replaced && Directory.Exists(path);

            internal void CheckReplacement(Artifact newer)
            {
                if (replaced || newer == null || string.IsNullOrEmpty(path)) return;
                try
                {
                    string left = Normalize(path), right = Normalize(newer.path);
                    if (left == right) { replaced = true; return; }
                    if (!string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return;
                    // Both spellings must still resolve when we inspect their parents.
                    if ((!Directory.Exists(left) && !File.Exists(left)) ||
                        (!Directory.Exists(right) && !File.Exists(right))) return;
                    // A case-sensitive volume can hold both Foo and foo. Check only the
                    // differently spelled components, including their parent directories.
                    while (left != right)
                    {
                        var parent = Path.GetDirectoryName(left);
                        if (parent == null) break;
                        var name = Path.GetFileName(left);
                        if (name != Path.GetFileName(right))
                        {
                            int matches = 0;
                            foreach (var entry in Directory.EnumerateFileSystemEntries(parent))
                                if (string.Equals(Path.GetFileName(entry), name, StringComparison.OrdinalIgnoreCase)
                                    && ++matches > 1) return;
                            if (matches == 0) return;
                        }
                        left = parent;
                        right = Path.GetDirectoryName(right);
                    }
                    replaced = true;
                }
                catch (Exception) { /* Unreadable paths are not proof of replacement. */ }
            }
        }
    }

    internal sealed class BuildHistory
    {
        internal const int Limit = 100;
        internal static BuildHistory Local = new BuildHistory("UserSettings/AdvancedProjectBuilder/BuildHistory.json");
        private readonly string path;
        private Data data;
        internal int Revision { get; private set; }
        internal string Warning { get; private set; }
        internal IReadOnlyList<BuildRecord> Entries => (data ??= Load()).entries;

        [Serializable]
        private sealed class Data
        {
            public int schema = 1;
            public List<BuildRecord> entries = new List<BuildRecord>();
        }

        internal BuildHistory(string file) { path = file; }

        private Data Load()
        {
            try
            {
                if (!File.Exists(path)) return new Data();
                var saved = JsonUtility.FromJson<Data>(File.ReadAllText(path));
                if (saved == null || saved.schema != 1 || saved.entries == null)
                    throw new InvalidDataException();
                saved.entries.RemoveAll(e => e == null || string.IsNullOrEmpty(e.target) ||
                    string.IsNullOrEmpty(e.result) || e.completedUtc <= 0 || e.completedUtc > DateTime.MaxValue.Ticks);
                // JsonUtility materializes a null inline class as an object with empty fields.
                foreach (var item in saved.entries)
                {
                    if (string.IsNullOrEmpty(item.output?.path)) item.output = null;
                    if (string.IsNullOrEmpty(item.archive?.path)) item.archive = null;
                    if (string.IsNullOrEmpty(item.report?.path)) item.report = null;
                }
                Trim(saved);
                return saved;
            }
            catch (Exception)
            {
                Warning = "Cannot read local history. New builds will start a fresh list.";
                return new Data();
            }
        }

        internal void Add(BuildRecord record)
        {
            foreach (var previous in Entries)
            {
                previous.output?.CheckReplacement(record.output);
                previous.archive?.CheckReplacement(record.archive);
                previous.report?.CheckReplacement(record.report);
            }
            data.entries.Insert(0, record);
            Trim(data);
            Save();
        }

        private static void Trim(Data list)
        {
            if (list.entries.Count > Limit) list.entries.RemoveRange(Limit, list.entries.Count - Limit);
        }

        internal void Clear()
        {
            data = new Data();
            Save();
        }

        private void Save()
        {
            Revision++;
            string pending = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(pending, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
                Warning = null;
            }
            catch (Exception)
            {
                Warning = "Cannot save local build history. Changes are visible only in this session.";
                AdvancedProjectBuilder.LogWarning(Warning);
            }
        }
    }
}
