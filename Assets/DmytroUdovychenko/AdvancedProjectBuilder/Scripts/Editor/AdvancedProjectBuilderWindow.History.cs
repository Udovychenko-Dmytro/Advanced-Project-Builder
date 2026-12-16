using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public partial class AdvancedProjectBuilderWindow
    {
        private readonly Dictionary<string, BuildRecord> latest = new Dictionary<string, BuildRecord>();
        private readonly List<BuildRecord> filteredHistory = new List<BuildRecord>();
        private static readonly string[] Results = { "All results", "Success", "Failed", "Cancelled" };
        private int revision = -1, resultIndex;
        private string historySearch = "", historyPlatform = "";
        private string[] historyTargets = Array.Empty<string>();
        private Vector2 historyScroll;
        private BuildRecord highlighted;
        private string outputState, zipState, reportState;

        private void SyncHistory()
        {
            var store = BuildHistory.Local;
            if (revision == store.Revision) return;
            revision = store.Revision;
            latest.Clear();
            foreach (var row in store.Entries)
                if (!string.IsNullOrEmpty(row.guid) && !latest.ContainsKey(row.guid)) latest.Add(row.guid, row);
            historyTargets = store.Entries.Select(e => e.target).Distinct().OrderBy(t => t).ToArray();
            if (!historyTargets.Contains(historyPlatform)) historyPlatform = "";
            FilterHistory();
        }

        private void FilterHistory()
        {
            filteredHistory.Clear();
            filteredHistory.AddRange(BuildHistory.Local.Entries.Where(e =>
                Matches(e.configuration, e.target, historySearch, historyPlatform) &&
                (resultIndex == 0 || e.result == Results[resultIndex])));
            highlighted = filteredHistory.FirstOrDefault();
            historyScroll = Vector2.zero;
            RefreshArtifacts();
        }

        private CancellationTokenSource directoryCheck;

        internal CancellationTokenSource BeginDirectoryCheck()
        {
            directoryCheck?.Cancel();
            return directoryCheck = new CancellationTokenSource();
        }

        private async void RefreshArtifacts()
        {
            if (tab != 1)
            {
                directoryCheck?.Cancel();
                return;
            }
            zipState = highlighted?.archive?.State();
            reportState = highlighted?.report?.State();
            var output = highlighted?.output;
            if (output == null || !output.IsDirectory || output.replaced)
            {
                directoryCheck?.Cancel();
                outputState = output?.State();
                return;
            }

            outputState = "Checking";
            using var check = BeginDirectoryCheck();
            try
            {
                var token = check.Token;
                var result = await Task.Run(() => output.CheckState(token), token);
                if (!token.IsCancellationRequested)
                {
                    outputState = result;
                    Repaint();
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (directoryCheck == check) directoryCheck = null;
            }
        }

        private static string Duration(BuildRecord row)
        {
            int seconds = (int)row.seconds;
            return seconds < 60 ? $"{row.seconds:0.0}s" : $"{seconds / 60}m {seconds % 60:00}s";
        }

        private static string When(BuildRecord row) =>
            new DateTime(row.completedUtc, DateTimeKind.Utc).ToLocalTime().ToString("dd MMM HH:mm");

        private static void DrawStatus(Rect rect, BuildRecord row, bool detail, string target = null)
        {
            bool dark = EditorGUIUtility.isProSkin;
            var color = row.result switch
            {
                "Success" => dark ? new Color(.38f, .85f, .63f) : new Color(.03f, .40f, .23f),
                "Cancelled" => dark ? new Color(1, .8f, .4f) : new Color(.55f, .31f, .02f),
                _ => dark ? new Color(1, .55f, .48f) : new Color(.68f, .12f, .10f)
            };
            EditorGUI.DrawRect(new Rect(rect.x + 2, rect.y + 6, 6, 6), color);
            rect.xMin += 13;
            string text = detail ? $"{row.result}    {When(row)}    {Duration(row)}" : row.result;
            if (detail && target != row.target) text += "   " + TargetName(row.target);
            GUI.Label(rect, new GUIContent(text, row.stage), detail ? EditorStyles.miniLabel : EditorStyles.label);
        }

        private void DrawClearHistory()
        {
            using (new EditorGUI.DisabledScope(BuildHistory.Local.Entries.Count == 0))
                if (GUILayout.Button("Clear History", EditorStyles.toolbarButton, GUILayout.Width(100)) &&
                    EditorUtility.DisplayDialog("Clear local history?", "Builds, archives and reports will be kept.", "Clear", "Cancel"))
                {
                    BuildHistory.Local.Clear();
                    GUIUtility.ExitGUI();
                }
        }

        private void DrawHistory()
        {
            GUILayout.Space(8);
            using var panel = new EditorGUILayout.VerticalScope();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(6);
                bool changed = Filters(ref historySearch, ref historyPlatform, historyTargets);
                int index = EditorGUILayout.Popup(resultIndex, Results, GUILayout.Width(105));
                if (changed || index != resultIndex)
                {
                    resultIndex = index;
                    FilterHistory();
                    GUIUtility.ExitGUI();
                }
                GUILayout.Space(6);
            }
            if (BuildHistory.Local.Warning != null) EditorGUILayout.HelpBox(BuildHistory.Local.Warning, MessageType.Warning);
            GUILayout.Space(6);
            if (filteredHistory.Count == 0)
            {
                EditorGUILayout.HelpBox(BuildHistory.Local.Entries.Count == 0
                    ? "No local builds yet. Start a build from Configurations, the CLI or the C# API."
                    : "No builds match these filters.", MessageType.Info);
                return;
            }
            const float rowHeight = 28;
            var header = EditorGUILayout.GetControlRect(false, 22);
            var viewport = GUILayoutUtility.GetRect(0, 10000, 48, 10000, GUILayout.ExpandHeight(true));
            float height = filteredHistory.Count * rowHeight;
            float bar = height > viewport.height ? GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.left + 1 : 0;
            var content = new Rect(0, 0, Mathf.Max(1, viewport.width - bar), height);
            header.x = viewport.x;
            header.width = content.width;
            DrawHistoryRow(null, header);
            using (var scroll = new GUI.ScrollViewScope(viewport, historyScroll, content))
            {
                historyScroll = scroll.scrollPosition;
                int first = Mathf.Max(0, Mathf.FloorToInt(historyScroll.y / rowHeight));
                int end = Mathf.Min(filteredHistory.Count, Mathf.CeilToInt((historyScroll.y + viewport.height) / rowHeight));
                for (int i = first; i < end; i++)
                    DrawHistoryRow(filteredHistory[i], new Rect(0, i * rowHeight, content.width, rowHeight));
            }
            if (highlighted != null) DrawDetails(highlighted);
        }

        private void DrawHistoryRow(BuildRecord row, Rect rect)
        {
            bool header = row == null;
            if (header || row == highlighted || rect.Contains(Event.current.mousePosition))
                EditorGUI.DrawRect(rect, header ? new Color(0, 0, 0, .13f) : row == highlighted
                    ? new Color(.2f, .53f, .86f, .32f) : new Color(.5f, .5f, .5f, .12f));
            if (!header && GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                highlighted = row;
                RefreshArtifacts();
                GUIUtility.ExitGUI();
            }
            rect.y += (rect.height - 18) / 2;
            rect.height = 18;
            rect.xMin += 8;
            float nameWidth = Mathf.Max(80, rect.width - 461);
            void Cell(string label, float width)
            {
                var cell = new Rect(rect.x, rect.y, width - 3, rect.height);
                GUI.Label(cell, new GUIContent(label, label), header ? EditorStyles.miniBoldLabel : EditorStyles.label);
                rect.xMin += width;
            }
            Cell(header ? "Finished" : When(row), 110);
            Cell(header ? "Configuration" : row.configuration, nameWidth);
            Cell(header ? "Platform" : TargetName(row.target), 100);
            if (header) Cell("Result", 94);
            else
            {
                DrawStatus(new Rect(rect.x, rect.y, 94, 18), row, false);
                rect.xMin += 94;
            }
            Cell(header ? "Duration" : Duration(row), 75);
            Cell(header ? "Size" : row.bytes > 0 ? EditorUtility.FormatBytes(row.bytes) : "-", 82);
        }

        private void DrawDetails(BuildRecord row)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(row.configuration + "   /   " + TargetName(row.target) + "   /   " + row.type,
                    row.configuration), EditorStyles.boldLabel, GUILayout.MinWidth(60));
                GUILayout.FlexibleSpace();
                GUILayout.Label(row.result + "   /   " + row.stage, EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            }
            var version = string.IsNullOrEmpty(row.version) ? "-" : row.version;
            if (!string.IsNullOrEmpty(row.number)) version += " (" + row.number + ")";
            GUILayout.Label($"Version {version}      Unity {row.unity}      Source: {row.source}      Warnings: {row.warnings}");
            if (row.result == "Failed") GUILayout.Label("See the Console or the build log for details.", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var config = configs.FirstOrDefault(c => c != null && !string.IsNullOrEmpty(row.guid) && guids[c] == row.guid);
                using (new EditorGUI.DisabledScope(config == null))
                    if (GUILayout.Button("Open Configuration", GUILayout.Height(23)))
                    {
                        Open(config);
                        GUIUtility.ExitGUI();
                    }
                ArtifactButton("Show Output", row.output, outputState);
                ArtifactButton("Show ZIP", row.archive, zipState);
                ArtifactButton("View Report", row.report, reportState, true);
            }
            GUILayout.Space(4);
        }

        private void ArtifactButton(string label, BuildRecord.Artifact file, string state, bool open = false)
        {
            string suffix = string.IsNullOrEmpty(state) ? "" : " (" + state + ")";
            bool revealFolder = !open && file != null && file.IsDirectory;
            bool available = file != null && (suffix.Length == 0 || (revealFolder && state == "Changed"));
            using var disabled = new EditorGUI.DisabledScope(!available);
            if (!GUILayout.Button(new GUIContent(label + suffix, file?.path ?? "Not created"), GUILayout.Height(23))) return;
            RefreshArtifacts();
            if (revealFolder ? !file.CanRevealDirectory() : file.State().Length != 0) return;
            if (open && file.path.EndsWith(".buildreport.json", StringComparison.OrdinalIgnoreCase) && File.Exists(file.path))
                EditorUtility.OpenWithDefaultApp(file.path);
            else EditorUtility.RevealInFinder(file.path);
        }
    }
}
