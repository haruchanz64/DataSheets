using System;
using System.Collections.Generic;
using System.IO;
using DataSheets.Editor.Batch;
using DataSheets.Editor.Export;
using DataSheets.Editor.Generation;
using DataSheets.Editor.Parsers;
using DataSheets.Editor.Profiles;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DataSheets.Editor.UI
{
    /// <summary>
    /// Unified Unity 6 UI Toolkit workbench for Spreadsheet Import, Batch Creation, Bulk Edit &amp; Rename,
    /// SO-to-CSV Round-Trip Export, and ScriptableObject C# Class Generation.
    /// </summary>
    public sealed partial class ScriptableDataWorkbenchWindow : EditorWindow
    {
        private const int MaxPreviewRows = 15;

        private const int TabSpreadsheetImport = 0;
        private const int TabBatchCreate = 1;
        private const int TabBulkEdit = 2;
        private const int TabClassGenerator = 3;

        // Shared discovered SO types
        private List<Type> _soTypes = new List<Type>();
        private List<string> _soTypeLabels = new List<string>();

        // Navigation & shell UI
        private int _activeTab;
        private Button[] _tabButtons;
        private ScrollView _body;
        private Label _statusLabel;
        private string _statusMessage = "Ready. Choose a workflow tab to begin.";

        // --- Tab 0: Spreadsheet Import state ---
        private SpreadsheetImportProfile _profile;
        private UnityEngine.Object _sourceAsset;
        private string _sourceFilePath = string.Empty;
        private List<string> _sheetNames = new List<string>();
        private int _selectedSheetIndex;
        private SpreadsheetParseOptions _parseOptions = new SpreadsheetParseOptions();
        private SpreadsheetSheet _loadedSheet;
        private string _loadError;
        private bool _showParseOptions;
        private bool _showPreview = true;

        private int _importTypeIndex = -1;
        private ImportOutputMode _outputMode = ImportOutputMode.OneAssetPerRow;
        private string _importOutputFolder = "Assets/GeneratedScriptableObjects";
        private string _idColumnName = string.Empty;
        private string _assetNamePrefix = string.Empty;
        private string _assetNameSuffix = string.Empty;
        private string _containerAssetName = "Database";
        private string _containerListFieldName = "items";
        private bool _updateExisting = true;
        private bool _deleteOrphans = false;
        private bool _autoReimportOnChange = false;
        private string _listSeparator = "|";
        private List<ColumnFieldMapping> _mappings = new List<ColumnFieldMapping>();
        private ImportReport _lastReport;
        private Type _lastImportedType;
        private string _lastImportedFolder;

        // --- Tab 1: Batch Create state ---
        private Type _batchCreateType;
        private MonoScript _batchCreateScript;
        private string _batchExportFolder = "Assets";
        private int _batchCount = 5;
        private string _batchNameTemplate = "{type}_{00}";
        private string _batchSearchFilter = string.Empty;
        private readonly List<ScriptableWrapper> _draftItems = new List<ScriptableWrapper>();
        private int _nextDraftIndex = 1;
        private Type _lastBatchExportedType;
        private string _lastBatchExportedFolder;
        private VisualElement _draftListContainer;

        // --- Tab 2: Bulk Edit & Rename state ---
        private Type _bulkEditType;
        private MonoScript _bulkEditScript;
        private string _bulkSourceFolder = "Assets";
        private bool _bulkIncludeSubfolders = true;
        private string _bulkSearchFilter = string.Empty;
        private string _renamePrefix = string.Empty;
        private string _renameSuffix = string.Empty;
        private string _renameFind = string.Empty;
        private string _renameReplace = string.Empty;
        private string _renamePattern = "{type}_{00}";
        private readonly List<ScriptableWrapper> _loadedItems = new List<ScriptableWrapper>();
        private string _lastExportedCsvPath;
        private VisualElement _loadedListContainer;

        // --- Tab 3: Class Generator state ---
        private string _genClassName = "GeneratedData";
        private string _genNamespace = string.Empty;
        private string _genOutputFolder = "Assets/Scripts/Generated";
        private string _genMenuPath = "Data/GeneratedData";
        private bool _genContainerClass = false;
        private string _genContainerClassName = string.Empty;
        private List<GeneratedFieldSpec> _genFields = new List<GeneratedFieldSpec>();

        /// <summary>
        /// Opens or focuses the DataSheets Data Workbench editor window.
        /// </summary>
        [MenuItem("Tools/ScriptableObject Sheets/Data Workbench", false, 154)]
        public static void ShowWindow()
        {
            var window = GetWindow<ScriptableDataWorkbenchWindow>("ScriptableDataToolkit");
            window.minSize = new Vector2(460f, 400f);
            window.Show();
        }

        /// <summary>
        /// Discovers and executes every <see cref="SpreadsheetImportProfile"/> asset in the project, then displays a summary dialog.
        /// </summary>
        [MenuItem("Tools/ScriptableObject Sheets/Re-import All Profiles", false, 155)]
        public static void ReimportAllProfiles()
        {
            List<SpreadsheetImportProfile> profiles = SpreadsheetImportProfile.FindAllProfiles();
            if (profiles.Count == 0)
            {
                EditorUtility.DisplayDialog("ScriptableDataToolkit", "No SpreadsheetImportProfile assets found in the project.", "OK");
                return;
            }

            int totalCreated = 0, totalUpdated = 0, totalErrors = 0;
            foreach (SpreadsheetImportProfile profile in profiles)
            {
                ImportReport report = profile.ExecuteImport();
                totalCreated += report.CreatedCount;
                totalUpdated += report.UpdatedCount;
                totalErrors += report.ErrorCount;
                Debug.Log($"[DataSheets] Profile '{profile.name}': {report.GetSummaryLine()}");
            }

            EditorUtility.DisplayDialog(
                "Re-import Complete",
                $"Processed {profiles.Count} profile(s).\nCreated: {totalCreated}\nUpdated: {totalUpdated}\nErrors: {totalErrors}",
                "OK");
        }

        /// <summary>
        /// Project context menu action opening the Data Workbench preloaded with a spreadsheet, ScriptableObject script, or import profile.
        /// </summary>
        [MenuItem("Assets/ScriptableObject Sheets/Open in Data Workbench...", false, 1200)]
        private static void OpenFromSelectedAsset()
        {
            UnityEngine.Object selected = Selection.activeObject;
            if (selected == null)
                return;

            if (selected is SpreadsheetImportProfile profile)
            {
                OpenWithProfile(profile);
                return;
            }

            if (selected is MonoScript script &&
                ScriptableBatchOperations.TryGetValidScriptableObjectType(script, out Type validType, out _))
            {
                var window = GetWindow<ScriptableDataWorkbenchWindow>("ScriptableDataToolkit");
                window.minSize = new Vector2(460f, 400f);
                window.OpenWithScriptableType(validType, script, TabBatchCreate);
                window.Show();
                return;
            }

            string path = AssetDatabase.GetAssetPath(selected);
            if (SpreadsheetLoader.IsSupportedFile(path))
            {
                var window = GetWindow<ScriptableDataWorkbenchWindow>("ScriptableDataToolkit");
                window.minSize = new Vector2(460f, 400f);
                window.LoadSpreadsheetAsset(selected);
                window.Show();
            }
        }

        /// <summary>
        /// Enables the Project context menu item for <c>.csv</c>, <c>.tsv</c>, <c>.xlsx</c>, concrete <see cref="ScriptableObject"/> <see cref="MonoScript"/>s, and <see cref="SpreadsheetImportProfile"/> assets.
        /// </summary>
        [MenuItem("Assets/ScriptableObject Sheets/Open in Data Workbench...", true)]
        private static bool ValidateOpenFromSelectedAsset()
        {
            UnityEngine.Object selected = Selection.activeObject;
            if (selected == null)
                return false;

            if (selected is SpreadsheetImportProfile)
                return true;

            if (selected is MonoScript script &&
                ScriptableBatchOperations.TryGetValidScriptableObjectType(script, out _, out _))
                return true;

            string path = AssetDatabase.GetAssetPath(selected);
            return SpreadsheetLoader.IsSupportedFile(path);
        }

        /// <summary>
        /// Opens or focuses the Data Workbench and populates the Spreadsheet Import tab from <paramref name="profile"/>.
        /// </summary>
        /// <param name="profile">Import profile asset to load into the workbench.</param>
        public static void OpenWithProfile(SpreadsheetImportProfile profile)
        {
            var window = GetWindow<ScriptableDataWorkbenchWindow>("ScriptableDataToolkit");
            window.minSize = new Vector2(460f, 400f);
            window.ApplyProfile(profile);
            window.Show();
        }

        private void OnDisable()
        {
            ClearDraftItems(destroyUnpersistedInstances: true);
            ClearLoadedItems();
        }

        /// <summary>
        /// Builds the UI Toolkit shell (header, 4 workflow tabs, scrollable body, and footer status bar).
        /// </summary>
        public void CreateGUI()
        {
            RefreshScriptableObjectTypes();

            rootVisualElement.Clear();
            rootVisualElement.AddToClassList("sdt-root");
            AttachStyles(rootVisualElement);

            // Header
            var header = new VisualElement();
            header.AddToClassList("sdt-header");
            var title = new Label("DataSheets — Data Workbench");
            title.AddToClassList("sdt-title");
            header.Add(title);

            var headerActions = new VisualElement();
            headerActions.AddToClassList("sdt-header-actions");
            headerActions.Add(new Button(() =>
            {
                RefreshScriptableObjectTypes();
                SetStatus($"Refreshed {_soTypes.Count} ScriptableObject type(s).");
                SelectTab(_activeTab);
            }) { text = "Refresh Types" });
            headerActions.Add(new Button(ReimportAllProfiles) { text = "Re-import All Profiles" });
            header.Add(headerActions);
            rootVisualElement.Add(header);

            // Navigation tabs
            var tabs = new VisualElement();
            tabs.AddToClassList("sdt-tabs");
            _tabButtons = new[]
            {
                CreateTabButton("Spreadsheet Import", TabSpreadsheetImport),
                CreateTabButton("Batch Create", TabBatchCreate),
                CreateTabButton("Bulk Edit & Rename", TabBulkEdit),
                CreateTabButton("Class Generator", TabClassGenerator)
            };
            for (int i = 0; i < _tabButtons.Length; i++)
                tabs.Add(_tabButtons[i]);
            rootVisualElement.Add(tabs);

            // Scrollable body
            _body = new ScrollView(ScrollViewMode.Vertical);
            _body.AddToClassList("sdt-body");
            rootVisualElement.Add(_body);

            // Footer status bar
            _statusLabel = new Label(_statusMessage);
            _statusLabel.AddToClassList("sdt-status");
            rootVisualElement.Add(_statusLabel);

            SelectTab(_activeTab);
        }

        private Button CreateTabButton(string label, int index)
        {
            var btn = new Button(() => SelectTab(index)) { text = label };
            btn.AddToClassList("sdt-tab-btn");
            return btn;
        }

        private void SelectTab(int index)
        {
            _activeTab = index;
            if (_tabButtons != null)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                    _tabButtons[i].EnableInClassList("sdt-tab-btn--active", i == index);
            }

            if (_body == null)
                return;

            _body.Clear();
            _draftListContainer = null;
            _loadedListContainer = null;

            switch (index)
            {
                case TabSpreadsheetImport: BuildSpreadsheetImportTab(); break;
                case TabBatchCreate: BuildBatchCreateTab(); break;
                case TabBulkEdit: BuildBulkEditTab(); break;
                case TabClassGenerator: BuildClassGeneratorTab(); break;
            }
        }

        // =====================================================================
        // Public Handoff / Preload Helpers
        // =====================================================================

        /// <summary>
        /// Loads a Unity project spreadsheet asset into the Spreadsheet Import tab and switches to it.
        /// </summary>
        public void LoadSpreadsheetAsset(UnityEngine.Object asset)
        {
            _sourceAsset = asset;
            _sourceFilePath = asset != null ? AssetDatabase.GetAssetPath(asset) : string.Empty;
            ReloadSpreadsheet(resetMappings: true);
            SetStatus(_loadedSheet != null
                ? $"Loaded '{_loadedSheet.Name}' ({_loadedSheet.RowCount} rows, {_loadedSheet.ColumnCount} cols)."
                : (_loadError ?? "Cleared spreadsheet source."));
            SelectTab(TabSpreadsheetImport);
        }

        /// <summary>
        /// Loads a filesystem or project spreadsheet path into the Spreadsheet Import tab and switches to it.
        /// </summary>
        public void LoadSpreadsheetPath(string filePath)
        {
            string projectRel = ToProjectRelativeIfInsideAssets(filePath);
            _sourceFilePath = projectRel;
            _sourceAsset = projectRel.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                ? AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(projectRel)
                : null;
            ReloadSpreadsheet(resetMappings: true);
            SetStatus(_loadedSheet != null
                ? $"Loaded '{_loadedSheet.Name}' ({_loadedSheet.RowCount} rows, {_loadedSheet.ColumnCount} cols)."
                : (_loadError ?? "Could not load spreadsheet."));
            SelectTab(TabSpreadsheetImport);
        }

        /// <summary>
        /// Applies a saved <see cref="SpreadsheetImportProfile"/> to the Spreadsheet Import tab.
        /// </summary>
        public void ApplyProfile(SpreadsheetImportProfile profile)
        {
            _profile = profile;
            if (profile == null)
            {
                SelectTab(TabSpreadsheetImport);
                return;
            }

            _sourceAsset = profile.sourceAsset;
            _sourceFilePath = profile.sourceFilePath;
            _parseOptions = profile.parseOptions != null ? profile.parseOptions.Clone() : new SpreadsheetParseOptions();
            _outputMode = profile.outputMode;
            _importOutputFolder = profile.outputFolder;
            _idColumnName = profile.idColumnName;
            _assetNamePrefix = profile.assetNamePrefix;
            _assetNameSuffix = profile.assetNameSuffix;
            _containerAssetName = profile.containerAssetName;
            _containerListFieldName = profile.containerListFieldName;
            _updateExisting = profile.updateExisting;
            _deleteOrphans = profile.deleteOrphans;
            _autoReimportOnChange = profile.autoReimportOnChange;
            _listSeparator = string.IsNullOrEmpty(profile.listSeparator) ? "|" : profile.listSeparator;

            RefreshScriptableObjectTypes();
            Type resolved = profile.ResolveTargetType();
            _importTypeIndex = resolved != null ? _soTypes.IndexOf(resolved) : -1;

            ReloadSpreadsheet(resetMappings: false);

            if (!string.IsNullOrEmpty(profile.sheetName) && _sheetNames.Count > 0)
            {
                int idx = _sheetNames.FindIndex(s => string.Equals(s, profile.sheetName, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0 && idx != _selectedSheetIndex)
                {
                    _selectedSheetIndex = idx;
                    ReloadSelectedSheet(resetMappings: false);
                }
            }

            if (profile.mappings != null && profile.mappings.Count > 0)
            {
                _mappings = new List<ColumnFieldMapping>();
                foreach (ColumnFieldMapping m in profile.mappings)
                    _mappings.Add(new ColumnFieldMapping(m.ColumnName, m.TargetFieldName, m.Enabled));
            }

            SetStatus($"Loaded import profile '{profile.name}'.");
            SelectTab(TabSpreadsheetImport);
        }

        /// <summary>
        /// Pre-selects a <see cref="ScriptableObject"/> type on either the Batch Create or Bulk Edit tab.
        /// </summary>
        public void OpenWithScriptableType(Type targetType, MonoScript script = null, int tabIndex = TabBatchCreate)
        {
            RefreshScriptableObjectTypes();
            MonoScript resolvedScript = script != null ? script : FindMonoScriptForType(targetType);

            if (tabIndex == TabBulkEdit)
            {
                _bulkEditType = targetType;
                _bulkEditScript = resolvedScript;
                LoadExistingBulkItems();
            }
            else
            {
                if (_batchCreateType != targetType)
                    ClearDraftItems(destroyUnpersistedInstances: true);
                _batchCreateType = targetType;
                _batchCreateScript = resolvedScript;
            }

            SetStatus($"Selected ScriptableObject type '{targetType?.Name}'.");
            SelectTab(tabIndex);
        }

        /// <summary>
        /// Seamless workflow handoff: switches to Bulk Edit &amp; Rename, targets <paramref name="targetType"/> in <paramref name="folder"/>, and loads the assets immediately.
        /// </summary>
        private void OpenInBulkEdit(Type targetType, string folder)
        {
            if (targetType == null || string.IsNullOrWhiteSpace(folder))
            {
                SetStatus("Cannot open Bulk Edit: missing target type or folder.");
                return;
            }

            _bulkEditType = targetType;
            _bulkEditScript = FindMonoScriptForType(targetType);
            _bulkSourceFolder = ScriptableObjectGenerator.NormalizeUnityFolder(folder);
            _bulkIncludeSubfolders = false;
            LoadExistingBulkItems();
            SetStatus($"Opened {_loadedItems.Count} '{targetType.Name}' asset(s) from '{_bulkSourceFolder}' in Bulk Edit & Rename.");
            SelectTab(TabBulkEdit);
        }

        // =====================================================================
        // Tab 0: Spreadsheet Import
        // =====================================================================

        private void AddTypeAndScriptPicker(
            VisualElement parent,
            Type currentType,
            MonoScript currentScript,
            Action<Type, MonoScript> onTypeChosen)
        {
            var choices = new List<string> { "(Select ScriptableObject Type)" };
            choices.AddRange(_soTypeLabels);
            int selectedIdx = currentType != null ? _soTypes.IndexOf(currentType) + 1 : 0;
            if (selectedIdx < 0 || selectedIdx >= choices.Count)
                selectedIdx = 0;

            var typeRow = MakeRow();
            var dropdown = new DropdownField("SO Type", choices, selectedIdx);
            dropdown.AddToClassList("sdt-grow");
            dropdown.RegisterValueChangedCallback(evt =>
            {
                int idx = choices.IndexOf(evt.newValue);
                Type picked = idx > 0 ? _soTypes[idx - 1] : null;
                onTypeChosen(picked, picked != null ? FindMonoScriptForType(picked) : null);
            });
            typeRow.Add(dropdown);
            parent.Add(typeRow);

            var scriptField = new ObjectField("Or Script (.cs)")
            {
                objectType = typeof(MonoScript),
                allowSceneObjects = false,
                value = currentScript
            };
            scriptField.RegisterValueChangedCallback(evt =>
            {
                var pickedScript = evt.newValue as MonoScript;
                if (pickedScript == null)
                {
                    onTypeChosen(null, null);
                    return;
                }

                if (ScriptableBatchOperations.TryGetValidScriptableObjectType(pickedScript, out Type validType, out string err))
                {
                    onTypeChosen(validType, pickedScript);
                }
                else
                {
                    EditorUtility.DisplayDialog("Invalid Script", err, "OK");
                    scriptField.SetValueWithoutNotify(currentScript);
                }
            });
            parent.Add(scriptField);
        }

        private static VisualElement BuildSerializedFieldsContainer(ScriptableWrapper wrapper)
        {
            var container = new VisualElement();
            if (wrapper == null || wrapper.SerializedObject == null)
                return container;

            wrapper.SerializedObject.Update();
            SerializedProperty iterator = wrapper.SerializedObject.GetIterator();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (iterator.name == "m_Script")
                    continue;

                var propField = new PropertyField(iterator.Copy());
                container.Add(propField);
            }

            container.Bind(wrapper.SerializedObject);
            return container;
        }

        private static VisualElement MakeCard(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("sdt-card");
            if (!string.IsNullOrEmpty(title))
                card.Add(MakeSectionTitle(title));
            return card;
        }

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("sdt-row");
            return row;
        }

        private static Label MakeSectionTitle(string text)
        {
            var lbl = new Label(text);
            lbl.AddToClassList("sdt-section-title");
            return lbl;
        }

        private static void AddKpi(VisualElement parent, string label, string value)
        {
            var box = new VisualElement();
            box.AddToClassList("sdt-kpi");
            var l = new Label(label);
            l.AddToClassList("sdt-kpi-label");
            var v = new Label(value);
            v.AddToClassList("sdt-kpi-value");
            box.Add(l);
            box.Add(v);
            parent.Add(box);
        }

        private void SetStatus(string message)
        {
            _statusMessage = message ?? string.Empty;
            if (_statusLabel != null)
                _statusLabel.text = _statusMessage;
        }

        // =====================================================================
        // State & Engine Operations
        // =====================================================================

        private void RefreshScriptableObjectTypes()
        {
            Type prevImportType = GetSelectedImportTargetType();
            _soTypes = FieldMappingUtility.GetAllScriptableObjectTypes();
            _soTypeLabels = new List<string>(_soTypes.Count);
            _importTypeIndex = -1;

            for (int i = 0; i < _soTypes.Count; i++)
            {
                Type t = _soTypes[i];
                _soTypeLabels.Add(string.IsNullOrEmpty(t.Namespace) ? t.Name : $"{t.Name}  ({t.Namespace})");
                if (prevImportType != null && t == prevImportType)
                    _importTypeIndex = i;
            }
        }

        private string ResolveCurrentSourcePath()
        {
            if (_sourceAsset != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(_sourceAsset);
                if (!string.IsNullOrEmpty(assetPath))
                    return Path.GetFullPath(assetPath);
            }

            if (string.IsNullOrWhiteSpace(_sourceFilePath))
                return string.Empty;

            return Path.IsPathRooted(_sourceFilePath)
                ? _sourceFilePath
                : Path.GetFullPath(_sourceFilePath);
        }

        private static bool MatchesSearch(string assetName, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return true;
            return !string.IsNullOrEmpty(assetName) &&
                   assetName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static MonoScript FindMonoScriptForType(Type type)
        {
            if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type) || type.IsAbstract)
                return null;

            ScriptableObject temp = null;
            try
            {
                temp = CreateInstance(type);
                return temp != null ? MonoScript.FromScriptableObject(temp) : null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (temp != null)
                    DestroyImmediate(temp);
            }
        }

        private static string ToProjectRelativeIfInsideAssets(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath))
                return string.Empty;

            if (TryConvertToAssetPath(absolutePath, out string rel))
                return rel;

            return absolutePath;
        }

        private static bool TryConvertToAssetPath(string absolutePath, out string assetPath)
        {
            assetPath = null;
            if (string.IsNullOrWhiteSpace(absolutePath))
                return false;

            string normalizedDataPath = Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/');
            string normalizedSelected = Path.GetFullPath(absolutePath).Replace('\\', '/').TrimEnd('/');

            if (string.Equals(normalizedSelected, normalizedDataPath, StringComparison.OrdinalIgnoreCase))
            {
                assetPath = "Assets";
                return true;
            }

            if (normalizedSelected.StartsWith(normalizedDataPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                assetPath = "Assets" + normalizedSelected.Substring(normalizedDataPath.Length);
                return true;
            }

            return false;
        }

        private void AttachStyles(VisualElement target)
        {
            const string pkgPath = "Packages/com.haruchanz64.scriptableobject-sheets/Editor/UI/ScriptableDataWorkbenchStyles.uss";
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(pkgPath);

            if (sheet == null)
            {
                MonoScript selfScript = MonoScript.FromScriptableObject(this);
                if (selfScript != null)
                {
                    string scriptPath = AssetDatabase.GetAssetPath(selfScript);
                    string dir = Path.GetDirectoryName(scriptPath)?.Replace('\\', '/');
                    if (!string.IsNullOrEmpty(dir))
                        sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{dir}/ScriptableDataWorkbenchStyles.uss");
                }
            }

            if (sheet == null)
            {
                string[] guids = AssetDatabase.FindAssets("ScriptableDataWorkbenchStyles t:StyleSheet");
                if (guids.Length > 0)
                    sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }

            if (sheet != null)
                target.styleSheets.Add(sheet);
        }
    }
}
