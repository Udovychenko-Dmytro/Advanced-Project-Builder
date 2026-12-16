// Advanced Project Builder Tool - Unity Plugin
// Dmytro Udovychenko | MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace DmytroUdovychenko.AdvancedProjectBuilderTool
{
    public partial class AdvancedProjectBuilderWindow : EditorWindow
    {
        private const float SplitWidth = 900;
        private const string RenameField = "APB.ConfigName";
        private static readonly string[] Tabs = { "Configurations", "Build History" };
        private readonly HashSet<AdvancedProjectBuilderConfig> selected = new HashSet<AdvancedProjectBuilderConfig>();
        private readonly List<AdvancedProjectBuilderConfig> configs = new List<AdvancedProjectBuilderConfig>();
        private readonly List<AdvancedProjectBuilderConfig> visible = new List<AdvancedProjectBuilderConfig>();
        private readonly Dictionary<AdvancedProjectBuilderConfig, string> guids = new Dictionary<AdvancedProjectBuilderConfig, string>();
        private AdvancedProjectBuilderSettingsMain order;
        private ReorderableList rows;
        private Editor inspector;
        private string folder, search = "", platform = "";
        private string[] targets;
        [SerializeField] private AdvancedProjectBuilderConfig current;
        [SerializeField] private int tab;
        [SerializeField] private bool editing;
        private bool rename, refresh;
        private Vector2 listScroll, editScroll;
        private bool Split => position.width >= SplitWidth;
        private bool Filtered => search.Length > 0 || platform.Length > 0;

        [MenuItem(AdvancedProjectBuilderSettings.MenuButtonPath)]
        public static void ShowWindow()
        {
            var window = GetWindow<AdvancedProjectBuilderWindow>(AdvancedProjectBuilderSettings.Name);
            window.minSize = new Vector2(600, 400);
        }

        private void OnEnable()
        {
            folder = EditorPrefs.GetString(AdvancedProjectBuilderSettings.GetSavedPathId());
            rows = new ReorderableList(visible, typeof(AdvancedProjectBuilderConfig), true, false, false, false)
            {
                headerHeight = 0, footerHeight = 0, elementHeight = 60,
                drawElementCallback = DrawRow,
                onSelectCallback = list =>
                {
                    if (list.index < 0 || list.index >= visible.Count) return;
                    current = visible[list.index];
                    editScroll = Vector2.zero;
                },
                onReorderCallback = _ => SaveOrder(visible)
            };
            LoadConfigurations();
        }

        private void OnDisable()
        {
            directoryCheck?.Cancel();
            if (inspector != null) DestroyImmediate(inspector);
        }

        private void OnProjectChange()
        {
            refresh = true;
            Repaint();
        }

        private void OnFocus()
        {
            RefreshArtifacts();
            Repaint();
        }

        private void LoadConfigurations()
        {
            string path = AdvancedProjectBuilderSettings.GetConfigFolder() + "/BuildToolSettingsOrder.asset";
            order = AssetDatabase.LoadAssetAtPath<AdvancedProjectBuilderSettingsMain>(path);
            var found = AdvancedProjectBuilderSettings.FindAllBuildToolSettings();
            configs.Clear();
            if (order != null && order.orderedSettings != null)
                configs.AddRange(order.orderedSettings.Where(c => c != null && found.Contains(c)).Distinct());
            configs.AddRange(found.Except(configs).ToArray());
            guids.Clear();
            foreach (var c in configs) guids[c] = BuildRecord.GuidOf(c);
            selected.RemoveWhere(c => c == null || !configs.Contains(c));
            if (current == null || !configs.Contains(current))
            {
                current = configs.FirstOrDefault();
                editing = false;
            }
            ApplyFilter();
            refresh = false;
        }

        // Filtering and merely opening the window never write an order asset.
        private void SaveOrder(IEnumerable<AdvancedProjectBuilderConfig> items)
        {
            if (order == null)
            {
                order = CreateInstance<AdvancedProjectBuilderSettingsMain>();
                AssetDatabase.CreateAsset(order, AdvancedProjectBuilderSettings.GetConfigFolder() + "/BuildToolSettingsOrder.asset");
            }
            order.orderedSettings = items.ToList();
            EditorUtility.SetDirty(order);
            AssetDatabase.SaveAssetIfDirty(order);
            refresh = true;
        }

        internal static bool Matches(string name, string target, string text, string filter) =>
            (string.IsNullOrEmpty(filter) || filter == target) &&
            (string.IsNullOrEmpty(text) || (name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);

        private void ApplyFilter()
        {
            targets = configs.Select(c => c.BuildTarget.ToString()).Distinct().OrderBy(x => x).ToArray();
            if (!targets.Contains(platform)) platform = "";
            visible.Clear();
            visible.AddRange(configs.Where(c => Matches(c.name, c.BuildTarget.ToString(), search, platform)));
            rows.draggable = !Filtered;
            rows.index = visible.IndexOf(current);
            if (rows.index < 0 && (!editing || Split))
            {
                current = visible.FirstOrDefault();
                rows.index = current == null ? -1 : 0;
            }
        }

        internal void Open(AdvancedProjectBuilderConfig config, bool focusName = false)
        {
            if (config == null) return;
            directoryCheck?.Cancel();
            tab = 0;
            current = config;
            editing = true;
            rename = focusName;
            editScroll = Vector2.zero;
            if (!visible.Contains(config)) { search = platform = ""; refresh = true; }
            rows.index = visible.IndexOf(config);
            if (Event.current != null) GUIUtility.keyboardControl = 0;
            Repaint();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                if (refresh) LoadConfigurations();
                SyncHistory();
                selected.RemoveWhere(c => c == null || c.BuildTarget != EditorUserBuildSettings.activeBuildTarget);
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int next = GUILayout.Toolbar(tab, Tabs, EditorStyles.toolbarButton, GUILayout.Width(240));
                if (next != tab)
                {
                    tab = next;
                    RefreshArtifacts();
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("Active: " + TargetName(EditorUserBuildSettings.activeBuildTarget.ToString()), EditorStyles.miniLabel);
                GUILayout.Space(8);
                if (tab == 0 && GUILayout.Button("+ New Config", EditorStyles.toolbarButton, GUILayout.Width(100)))
                {
                    Create(null);
                    GUIUtility.ExitGUI();
                }
                if (tab == 1) DrawClearHistory();
            }
            if (tab == 1) { DrawHistory(); return; }

            GUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(6);
                if (Split || !editing) DrawConfigurations();
                if (Split) GUILayout.Space(6);
                if (Split || editing) DrawInspector();
                GUILayout.Space(6);
            }
            DrawFooter();
        }

        private void DrawConfigurations()
        {
            using var panel = new EditorGUILayout.VerticalScope(Split
                ? GUILayout.Width(Mathf.Clamp(position.width * 0.39f, 350, 480)) : GUILayout.ExpandWidth(true));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Filters(ref search, ref platform, targets))
                {
                    editing = false;
                    ApplyFilter();
                    listScroll = Vector2.zero;
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.Space(4);
            using var scroll = new EditorGUILayout.ScrollViewScope(listScroll, GUILayout.ExpandHeight(true));
            listScroll = scroll.scrollPosition;
            if (visible.Count == 0)
                EditorGUILayout.HelpBox(Filtered ? "No matching configurations." : "Create a configuration to get started.", MessageType.Info);
            else rows.DoLayoutList();
        }

        private static bool Filters(ref string text, ref string target, string[] options)
        {
            EditorGUI.BeginChangeCheck();
            text = EditorGUILayout.TextField(text, EditorStyles.toolbarSearchField, GUILayout.MinWidth(60));
            if (GUILayout.Button(new GUIContent("x", "Clear search"), EditorStyles.miniButton, GUILayout.Width(22)))
            {
                GUIUtility.keyboardControl = 0;
                text = "";
                GUI.changed = true;
            }
            int index = Array.IndexOf(options, target) + 1;
            var labels = new[] { "All platforms" }.Concat(options.Select(TargetName)).ToArray();
            index = EditorGUILayout.Popup(index, labels, GUILayout.Width(125));
            target = index == 0 ? "" : options[index - 1];
            return EditorGUI.EndChangeCheck();
        }

        internal static string TargetName(string target) => target switch
        {
            "StandaloneOSX" => "macOS",
            "StandaloneWindows64" => "Windows x64",
            "StandaloneWindows" => "Windows x86",
            "StandaloneLinux64" => "Linux x64",
            _ => target
        };

        internal static string Description(AdvancedProjectBuilderConfig c)
        {
            var label = TargetName(c.BuildTarget.ToString());
            if (c.BuildTarget == BuildTarget.Android) label += c.UseAppBundle ? " / AAB" : " / APK";
            if (c.BuildTarget == BuildTarget.iOS || (c.BuildTarget == BuildTarget.StandaloneOSX && c.CreateXcodeProject))
                label += " / Xcode";
            return label + " / " + c.BuildConfigType;
        }

        private static GUIContent Icon(BuildTarget target)
        {
            string icon = target switch
            {
                BuildTarget.Android => "Android",
                BuildTarget.iOS => "iPhone",
                BuildTarget.WebGL => "WebGL",
                _ => "Standalone"
            };
            return EditorGUIUtility.IconContent("BuildSettings." + icon + ".Small");
        }

        private void DrawRow(Rect rect, int index, bool active, bool focused)
        {
            if (index >= visible.Count || visible[index] == null) return;
            var c = visible[index];
            float x = rect.x, y = rect.y + 2;
            if (c == current)
                EditorGUI.DrawRect(new Rect(x - 2, y, 2, 54), EditorGUIUtility.isProSkin
                    ? new Color(.38f, .71f, 1) : new Color(.05f, .32f, .65f));
            x += 4;
            bool eligible = c.BuildTarget == EditorUserBuildSettings.activeBuildTarget;
            using (new EditorGUI.DisabledScope(!eligible))
            {
                bool check = GUI.Toggle(new Rect(x, y + 18, 18, 18), selected.Contains(c),
                    new GUIContent("", "Build Selected uses the active platform only."));
                if (check) selected.Add(c);
                else selected.Remove(c);
            }
            GUI.Label(new Rect(x + 19, y, 22, 20), Icon(c.BuildTarget));
            float edge = rect.xMax - 94;
            GUI.Label(new Rect(x + 42, y, edge - x - 44, 18), new GUIContent(c.name, c.name), EditorStyles.boldLabel);
            GUI.Label(new Rect(x + 21, y + 18, edge - x - 23, 18), Description(c));
            latest.TryGetValue(guids[c], out var last);
            var status = new Rect(x + 21, y + 36, rect.width - 25, 17);
            if (last == null) GUI.Label(status, "No builds yet", EditorStyles.miniLabel);
            else DrawStatus(status, last, true, c.BuildTarget.ToString());

            if (GUI.Button(new Rect(edge, y + 1, 56, 21), "Build"))
            {
                MakeBuild(c);
                GUIUtility.ExitGUI();
            }
            if (!Split && GUI.Button(new Rect(edge, y + 26, 56, 20), "Open"))
            {
                Open(c);
                GUIUtility.ExitGUI();
            }
            if (GUI.Button(new Rect(edge + 60, y + 1, 30, 21), new GUIContent("...", "Configuration actions")) ||
                (Event.current.type == EventType.ContextClick && rect.Contains(Event.current.mousePosition)))
            {
                ShowActions(c);
                Event.current.Use();
            }
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
                new Rect(x + 19, y, edge - x - 20, 55).Contains(Event.current.mousePosition))
            {
                if (Split || Event.current.clickCount == 2) Open(c);
                else current = c;
            }
        }

        private void DrawInspector()
        {
            using var panel = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (!Split && GUILayout.Button("Back", GUILayout.Width(58))) { editing = false; GUIUtility.ExitGUI(); }
                if (current != null)
                {
                    GUILayout.Label(new GUIContent(current.name, current.name), EditorStyles.boldLabel, GUILayout.MinWidth(60));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("...", GUILayout.Width(32))) ShowActions(current);
                }
            }
            if (current == null) { GUILayout.Label("Select a configuration."); return; }
            string output = FolderFor(current);
            string destination = string.IsNullOrWhiteSpace(output) ? "No output folder selected"
                : "Output: " + output.TrimEnd('/', '\\') + "/" + current.BuildTarget;
            EditorGUILayout.LabelField(new GUIContent(destination, destination), EditorStyles.miniLabel);
            using var scroll = new EditorGUILayout.ScrollViewScope(editScroll);
            editScroll = scroll.scrollPosition;
            GUI.SetNextControlName(RenameField);
            string newName = EditorGUILayout.DelayedTextField("Config Name", current.name);
            if (rename && Event.current.type == EventType.Repaint)
            {
                EditorGUI.FocusTextInControl(RenameField);
                rename = false;
            }
            if (newName != current.name && !string.IsNullOrWhiteSpace(newName))
            {
                string error = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(current), newName);
                if (!string.IsNullOrEmpty(error)) EditorUtility.DisplayDialog("Cannot rename", error, "OK");
                refresh = true;
                GUIUtility.ExitGUI();
            }
            Editor.CreateCachedEditor(current, null, ref inspector);
            float previousWidth = EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth = 197;
                BuildTarget previousTarget = current.BuildTarget;
                inspector.OnInspectorGUI();
                if (current != null && current.BuildTarget != previousTarget) refresh = true;
            }
            finally { EditorGUIUtility.labelWidth = previousWidth; }
        }

        private string FolderFor(AdvancedProjectBuilderConfig c) => c.OverrideBuildPath ? c.ConfigBuildPath : folder;

        private void DrawFooter()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                string activeFolder = current == null ? folder : FolderFor(current);
                GUILayout.Label("Build Path", EditorStyles.boldLabel, GUILayout.Width(76));
                GUILayout.Label(new GUIContent(string.IsNullOrEmpty(folder) ? "Choose a default folder" : folder, folder),
                    EditorStyles.label, GUILayout.ExpandWidth(true), GUILayout.MinWidth(30));
                if (GUILayout.Button("Browse", GUILayout.Width(78)))
                {
                    string path = EditorUtility.OpenFolderPanel("Select Build Folder", folder, "");
                    if (!string.IsNullOrEmpty(path))
                    {
                        folder = path;
                        EditorPrefs.SetString(AdvancedProjectBuilderSettings.GetSavedPathId(), folder);
                    }
                }
                using (new EditorGUI.DisabledScope(!Directory.Exists(activeFolder)))
                    if (GUILayout.Button("Show Folder", GUILayout.Width(100))) EditorUtility.RevealInFinder(Path.GetFullPath(activeFolder));
            }
            var queue = configs.Where(c => c != null && selected.Contains(c) && c.BuildTarget == EditorUserBuildSettings.activeBuildTarget).ToArray();
            int hidden = queue.Count(c => !visible.Contains(c));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(5);
                using (new EditorGUI.DisabledScope(queue.Length == 0))
                {
                    if (GUILayout.Button($"Build Selected ({queue.Length})", GUILayout.Width(155), GUILayout.Height(26)))
                    {
                        BuildQueue(queue);
                        GUIUtility.ExitGUI();
                    }
                    if (GUILayout.Button("Clear", GUILayout.Width(52), GUILayout.Height(26))) selected.Clear();
                }
                if (hidden > 0) GUILayout.Label($"{hidden} hidden by filter", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(current == null))
                    if (GUILayout.Button(new GUIContent("Build", current == null ? "" : current.name), GUILayout.Width(120), GUILayout.Height(26)))
                    {
                        MakeBuild(current);
                        GUIUtility.ExitGUI();
                    }
                GUILayout.Space(5);
            }
            GUILayout.Space(5);
        }

        private void ShowActions(AdvancedProjectBuilderConfig c)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Duplicate"), false, () => Create(c));
            menu.AddItem(new GUIContent("Rename"), false, () => Open(c, true));
            menu.AddItem(new GUIContent("Show in Project"), false, () => EditorGUIUtility.PingObject(c));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Delete"), false, () =>
            {
                if (c == null || !EditorUtility.DisplayDialog("Delete configuration", $"Delete '{c.name}'?", "Delete", "Cancel")) return;
                Delete(c);
            });
            menu.ShowAsContext();
        }

        private void Delete(AdvancedProjectBuilderConfig c)
        {
            if (!AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(c)))
            {
                EditorUtility.DisplayDialog("Cannot delete", "Check the asset permissions.", "OK");
                return;
            }
            SaveOrder(configs.Where(item => item != null));
            LoadConfigurations();
        }

        private void Create(AdvancedProjectBuilderConfig original)
        {
            string dir = original == null ? AdvancedProjectBuilderSettings.GetConfigFolder()
                : Path.GetDirectoryName(AssetDatabase.GetAssetPath(original)).Replace('\\', '/');
            if (!AdvancedProjectBuilderUtility.EnsureFoldersExist(dir)) return;
            string name = original == null ? AdvancedProjectBuilderSettings.NewConfigName : original.name + "_Copy";
            string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{name}.asset");
            var created = original == null ? CreateInstance<AdvancedProjectBuilderConfig>() : Instantiate(original);
            created.name = Path.GetFileNameWithoutExtension(path);
            if (original == null) created.BuildTarget = EditorUserBuildSettings.activeBuildTarget;
            AssetDatabase.CreateAsset(created, path);
            SaveOrder(configs.Append(created));
            LoadConfigurations();
            Open(created, true);
        }

        private void BuildQueue(AdvancedProjectBuilderConfig[] queue)
        {
            try
            {
                foreach (var c in queue)
                {
                    c.IsCommandLineBuild = false;
                    try { c.BuildPath = AdvancedProjectBuilder.OutputFolder(c, FolderFor(c), queue.Length > 1); }
                    catch { new BuildRecord(c, "Window").Complete(0); throw; }
                }
                AdvancedProjectBuilder.BuildSequence(queue, "Window");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Build stopped", ex.Message, "OK");
            }
        }

        private void MakeBuild(AdvancedProjectBuilderConfig c)
        {
            c.BuildPath = FolderFor(c);
            c.IsCommandLineBuild = false;
            try
            {
                switch (AdvancedProjectBuilder.Build(c, "Window"))
                {
                    case AdvancedProjectBuilder.BuildOutcome.PlatformSwitched:
                        EditorUtility.DisplayDialog("Platform switched",
                            $"Switched to {c.BuildTarget}. Press Build again when Unity finishes reloading.", "OK");
                        break;
                    case AdvancedProjectBuilder.BuildOutcome.Failed:
                        EditorUtility.DisplayDialog("Build stopped", $"'{c.name}' did not build. See Build History and the Console.", "OK");
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Build stopped", ex.Message, "OK");
            }
        }
    }
}
