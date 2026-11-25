using System;
using System.Collections.Generic;
using System.IO;
using ScriptableDataToolkit.Editor.Batch;
using ScriptableDataToolkit.Editor.Export;
using ScriptableDataToolkit.Editor.Generation;
using ScriptableDataToolkit.Editor.Parsers;
using ScriptableDataToolkit.Editor.Profiles;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace ScriptableDataToolkit.Editor.UI
{
    /// <summary>
    /// Unified Unity 6 UI Toolkit workbench for Spreadsheet Import, Batch Creation, Bulk Edit &amp; Rename,
    /// SO-to-CSV Round-Trip Export, and ScriptableObject C# Class Generation.
    /// </summary>
    public sealed class ScriptableDataWorkbenchWindow : EditorWindow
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
        /// Opens or focuses the ScriptableDataToolkit Data Workbench editor window.
        /// </summary>
        [MenuItem("Tools/HaruChanZ64/Assets/ScriptableDataToolkit/Data Workbench", false, 154)]
        public static void ShowWindow()
        {
            var window = GetWindow<ScriptableDataWorkbenchWindow>("ScriptableDataToolkit");
            window.minSize = new Vector2(460f, 400f);
            window.Show();
        }

        /// <summary>
        /// Discovers and executes every <see cref="SpreadsheetImportProfile"/> asset in the project, then displays a summary dialog.
        /// </summary>
        [MenuItem("Tools/HaruChanZ64/Assets/ScriptableDataToolkit/Re-import All Profiles", false, 155)]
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
                Debug.Log($"[ScriptableDataToolkit] Profile '{profile.name}': {report.GetSummaryLine()}");
            }

            EditorUtility.DisplayDialog(
                "Re-import Complete",
                $"Processed {profiles.Count} profile(s).\nCreated: {totalCreated}\nUpdated: {totalUpdated}\nErrors: {totalErrors}",
                "OK");
        }

        /// <summary>
        /// Project context menu action opening the Data Workbench preloaded with a spreadsheet, ScriptableObject script, or import profile.
        /// </summary>
        [MenuItem("Assets/ScriptableDataToolkit/Open in Data Workbench...", false, 1200)]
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
        [MenuItem("Assets/ScriptableDataToolkit/Open in Data Workbench...", true)]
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
            var title = new Label("ScriptableDataToolkit — Data Workbench");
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

        private void BuildSpreadsheetImportTab()
        {
            // 1. Profile card
            var profileCard = MakeCard("Import Profile");
            var profileRow = MakeRow();
            var profileField = new ObjectField("Profile Asset")
            {
                objectType = typeof(SpreadsheetImportProfile),
                allowSceneObjects = false,
                value = _profile
            };
            profileField.AddToClassList("sdt-grow");
            profileField.RegisterValueChangedCallback(evt =>
            {
                ApplyProfile(evt.newValue as SpreadsheetImportProfile);
            });
            profileRow.Add(profileField);
            profileRow.Add(new Button(SaveCurrentProfile) { text = "Save Profile" });
            profileRow.Add(new Button(ReimportAllProfiles) { text = "Re-import All" });
            profileCard.Add(profileRow);
            _body.Add(profileCard);

            // 2. Source card (with drag & drop)
            var sourceCard = MakeCard("1. Source Spreadsheet (.csv / .tsv / .xlsx)");
            RegisterSpreadsheetDropTarget(sourceCard);

            var assetRow = MakeRow();
            var sourceObjField = new ObjectField("Project Asset")
            {
                objectType = typeof(UnityEngine.Object),
                allowSceneObjects = false,
                value = _sourceAsset
            };
            sourceObjField.AddToClassList("sdt-grow");
            sourceObjField.RegisterValueChangedCallback(evt =>
            {
                UnityEngine.Object picked = evt.newValue;
                if (picked == null)
                {
                    _sourceAsset = null;
                    return;
                }

                string path = AssetDatabase.GetAssetPath(picked);
                if (SpreadsheetLoader.IsSupportedFile(path))
                {
                    LoadSpreadsheetAsset(picked);
                }
                else
                {
                    _loadError = "Selected asset must be a .csv, .tsv, or .xlsx file.";
                    SetStatus(_loadError);
                    SelectTab(TabSpreadsheetImport);
                }
            });
            assetRow.Add(sourceObjField);
            assetRow.Add(new Button(() =>
            {
                string selected = EditorUtility.OpenFilePanel("Select CSV, TSV, or XLSX Spreadsheet", Application.dataPath, "csv,tsv,xlsx");
                if (!string.IsNullOrEmpty(selected))
                    LoadSpreadsheetPath(selected);
            }) { text = "Browse..." });
            assetRow.Add(new Button(() =>
            {
                ReloadSpreadsheet(resetMappings: false);
                SetStatus(_loadedSheet != null ? $"Reloaded '{_loadedSheet.Name}'." : (_loadError ?? "No file loaded."));
                SelectTab(TabSpreadsheetImport);
            }) { text = "Reload" });
            sourceCard.Add(assetRow);

            var pathField = new TextField("File Path") { value = _sourceFilePath ?? string.Empty };
            pathField.RegisterValueChangedCallback(evt =>
            {
                _sourceFilePath = evt.newValue;
                if (File.Exists(ResolveCurrentSourcePath()))
                {
                    ReloadSpreadsheet(resetMappings: true);
                    SelectTab(TabSpreadsheetImport);
                }
            });
            sourceCard.Add(pathField);

            var dropHint = new Label("Tip: Drag and drop a .csv, .tsv, or .xlsx file onto this card, or right-click any spreadsheet in Project.");
            dropHint.AddToClassList("sdt-muted");
            sourceCard.Add(dropHint);

            if (_sheetNames.Count > 1)
            {
                int safeIdx = Mathf.Clamp(_selectedSheetIndex, 0, _sheetNames.Count - 1);
                var sheetDropdown = new DropdownField("Worksheet", new List<string>(_sheetNames), safeIdx);
                sheetDropdown.RegisterValueChangedCallback(evt =>
                {
                    int nextIdx = _sheetNames.IndexOf(evt.newValue);
                    if (nextIdx >= 0 && nextIdx != _selectedSheetIndex)
                    {
                        _selectedSheetIndex = nextIdx;
                        ReloadSelectedSheet(resetMappings: true);
                        SelectTab(TabSpreadsheetImport);
                    }
                });
                sourceCard.Add(sheetDropdown);
            }

            // Collapsible parse options
            var parseFoldout = new Foldout { text = "Parse Options", value = _showParseOptions };
            parseFoldout.RegisterValueChangedCallback(evt => _showParseOptions = evt.newValue);

            var headerIdxField = new UnityEngine.UIElements.IntegerField("Header Row Index (0-based)") { value = _parseOptions.HeaderRowIndex };
            headerIdxField.RegisterValueChangedCallback(evt =>
            {
                _parseOptions.HeaderRowIndex = Math.Max(0, evt.newValue);
                ReloadAfterParseOptionChange();
            });
            parseFoldout.Add(headerIdxField);

            var typeHintField = new UnityEngine.UIElements.IntegerField("Type Hint Row Index (-1 = none)") { value = _parseOptions.TypeHintRowIndex };
            typeHintField.RegisterValueChangedCallback(evt =>
            {
                _parseOptions.TypeHintRowIndex = evt.newValue;
                ReloadAfterParseOptionChange();
            });
            parseFoldout.Add(typeHintField);

            var trimToggle = new Toggle("Trim Cell Whitespace") { value = _parseOptions.TrimWhitespace };
            trimToggle.RegisterValueChangedCallback(evt =>
            {
                _parseOptions.TrimWhitespace = evt.newValue;
                ReloadAfterParseOptionChange();
            });
            parseFoldout.Add(trimToggle);

            var skipEmptyToggle = new Toggle("Skip Empty Rows") { value = _parseOptions.SkipEmptyRows };
            skipEmptyToggle.RegisterValueChangedCallback(evt =>
            {
                _parseOptions.SkipEmptyRows = evt.newValue;
                ReloadAfterParseOptionChange();
            });
            parseFoldout.Add(skipEmptyToggle);

            var commentField = new TextField("Comment Row Prefix") { value = _parseOptions.CommentPrefix ?? string.Empty };
            commentField.RegisterValueChangedCallback(evt =>
            {
                _parseOptions.CommentPrefix = evt.newValue;
                ReloadAfterParseOptionChange();
            });
            parseFoldout.Add(commentField);

            if (!SpreadsheetLoader.IsXlsx(_sourceFilePath))
            {
                var delimField = new TextField("CSV Delimiter") { value = _parseOptions.Delimiter.ToString() };
                delimField.SetEnabled(!_parseOptions.AutoDetectDelimiter);
                delimField.RegisterValueChangedCallback(evt =>
                {
                    if (!string.IsNullOrEmpty(evt.newValue))
                    {
                        _parseOptions.Delimiter = evt.newValue[0];
                        ReloadAfterParseOptionChange();
                    }
                });

                var autoDetectToggle = new Toggle("Auto-Detect Delimiter") { value = _parseOptions.AutoDetectDelimiter };
                autoDetectToggle.RegisterValueChangedCallback(evt =>
                {
                    _parseOptions.AutoDetectDelimiter = evt.newValue;
                    delimField.SetEnabled(!evt.newValue);
                    ReloadAfterParseOptionChange();
                });

                parseFoldout.Add(autoDetectToggle);
                parseFoldout.Add(delimField);
            }

            sourceCard.Add(parseFoldout);
            _body.Add(sourceCard);

            if (!string.IsNullOrEmpty(_loadError))
            {
                var err = new Label(_loadError);
                err.AddToClassList("sdt-banner-error");
                _body.Add(err);
            }

            if (_loadedSheet != null)
            {
                BuildPreviewCard();
                BuildImportSettingsAndMappingsCards();
            }

            if (_lastReport != null)
            {
                BuildImportReportCard();
            }
        }

        private void BuildPreviewCard()
        {
            var card = new VisualElement();
            card.AddToClassList("sdt-card");

            var foldout = new Foldout
            {
                text = $"2. Data Preview — Sheet '{_loadedSheet.Name}' ({_loadedSheet.RowCount} rows, {_loadedSheet.ColumnCount} columns)",
                value = _showPreview
            };
            foldout.RegisterValueChangedCallback(evt => _showPreview = evt.newValue);

            var tableScroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            tableScroll.AddToClassList("sdt-table-scroll");

            // Header row
            var headerRow = new VisualElement();
            headerRow.AddToClassList("sdt-table-header");
            var idxHead = new Label("#");
            idxHead.AddToClassList("sdt-table-index");
            idxHead.AddToClassList("sdt-table-cell--header");
            headerRow.Add(idxHead);

            for (int c = 0; c < _loadedSheet.ColumnCount; c++)
            {
                var colLbl = new Label(_loadedSheet.Headers[c]);
                colLbl.AddToClassList("sdt-table-cell");
                colLbl.AddToClassList("sdt-table-cell--header");
                headerRow.Add(colLbl);
            }
            tableScroll.Add(headerRow);

            int previewCount = Math.Min(_loadedSheet.RowCount, MaxPreviewRows);
            for (int r = 0; r < previewCount; r++)
            {
                var dataRow = new VisualElement();
                dataRow.AddToClassList("sdt-table-row");
                var rowIdxLbl = new Label((r + 1).ToString());
                rowIdxLbl.AddToClassList("sdt-table-index");
                dataRow.Add(rowIdxLbl);

                for (int c = 0; c < _loadedSheet.ColumnCount; c++)
                {
                    string cellText = _loadedSheet.GetCell(r, c).Replace("\r", string.Empty).Replace("\n", " ");
                    var cellLbl = new Label(cellText) { tooltip = cellText };
                    cellLbl.AddToClassList("sdt-table-cell");
                    dataRow.Add(cellLbl);
                }
                tableScroll.Add(dataRow);
            }

            foldout.Add(tableScroll);

            if (_loadedSheet.RowCount > MaxPreviewRows)
            {
                var more = new Label($"... and {_loadedSheet.RowCount - MaxPreviewRows} more row(s).");
                more.AddToClassList("sdt-muted");
                foldout.Add(more);
            }

            var genShortcutRow = MakeRow();
            genShortcutRow.style.marginTop = 6f;
            genShortcutRow.Add(new Button(() => SelectTab(TabClassGenerator)) { text = "Generate New C# SO Class From This Sheet..." });
            foldout.Add(genShortcutRow);

            card.Add(foldout);
            _body.Add(card);
        }

        private void BuildImportSettingsAndMappingsCards()
        {
            var settingsCard = MakeCard("3. Target ScriptableObject & Output Settings");

            // Target SO Type dropdown
            var typeChoices = new List<string> { "(Select ScriptableObject Type)" };
            typeChoices.AddRange(_soTypeLabels);
            int selectedChoiceIdx = _importTypeIndex >= 0 && _importTypeIndex < _soTypes.Count ? _importTypeIndex + 1 : 0;

            var typeRow = MakeRow();
            var typeDropdown = new DropdownField("Target SO Type", typeChoices, selectedChoiceIdx);
            typeDropdown.AddToClassList("sdt-grow");
            typeDropdown.RegisterValueChangedCallback(evt =>
            {
                int idx = typeChoices.IndexOf(evt.newValue);
                _importTypeIndex = idx > 0 ? idx - 1 : -1;
                RebuildMappingsForCurrentType();
                SelectTab(TabSpreadsheetImport);
            });
            typeRow.Add(typeDropdown);
            typeRow.Add(new Button(() =>
            {
                RefreshScriptableObjectTypes();
                SelectTab(TabSpreadsheetImport);
            }) { text = "Refresh" });
            settingsCard.Add(typeRow);

            Type targetType = GetSelectedImportTargetType();

            // Output mode dropdown
            var modeChoices = new List<string> { "One Asset Per Row", "Single Container Asset" };
            var modeDropdown = new DropdownField("Output Mode", modeChoices, (int)_outputMode);
            modeDropdown.RegisterValueChangedCallback(evt =>
            {
                int idx = modeChoices.IndexOf(evt.newValue);
                if (idx >= 0)
                {
                    _outputMode = (ImportOutputMode)idx;
                    RebuildMappingsForCurrentType();
                    SelectTab(TabSpreadsheetImport);
                }
            });
            settingsCard.Add(modeDropdown);

            // Output folder
            var folderRow = MakeRow();
            var folderField = new TextField("Output Folder") { value = _importOutputFolder ?? "Assets/GeneratedScriptableObjects" };
            folderField.AddToClassList("sdt-grow");
            folderField.RegisterValueChangedCallback(evt => _importOutputFolder = evt.newValue);
            folderRow.Add(folderField);
            folderRow.Add(new Button(() =>
            {
                string picked = EditorUtility.OpenFolderPanel("Select Output Folder Inside Assets", Application.dataPath, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    _importOutputFolder = ToProjectRelativeIfInsideAssets(picked);
                    folderField.value = _importOutputFolder;
                }
            }) { text = "Select..." });
            settingsCard.Add(folderRow);

            if (_outputMode == ImportOutputMode.OneAssetPerRow)
            {
                if (_loadedSheet.Headers.Count > 0)
                {
                    var headerChoices = new List<string>(_loadedSheet.Headers);
                    int idIdx = Math.Max(0, headerChoices.FindIndex(h => string.Equals(h, _idColumnName, StringComparison.OrdinalIgnoreCase)));
                    _idColumnName = headerChoices[idIdx];

                    var idDropdown = new DropdownField("ID / Asset Name Column", headerChoices, idIdx);
                    idDropdown.RegisterValueChangedCallback(evt => _idColumnName = evt.newValue);
                    settingsCard.Add(idDropdown);
                }

                var fixRow = MakeRow();
                var prefixField = new TextField("Asset Name Prefix") { value = _assetNamePrefix ?? string.Empty };
                prefixField.AddToClassList("sdt-grow");
                prefixField.RegisterValueChangedCallback(evt => _assetNamePrefix = evt.newValue);
                var suffixField = new TextField("Suffix") { value = _assetNameSuffix ?? string.Empty };
                suffixField.AddToClassList("sdt-grow");
                suffixField.RegisterValueChangedCallback(evt => _assetNameSuffix = evt.newValue);
                fixRow.Add(prefixField);
                fixRow.Add(suffixField);
                settingsCard.Add(fixRow);

                var updateToggle = new Toggle("Update Existing Assets (Preserve GUIDs)") { value = _updateExisting };
                updateToggle.RegisterValueChangedCallback(evt => _updateExisting = evt.newValue);
                settingsCard.Add(updateToggle);

                var orphanToggle = new Toggle("Delete Orphan Assets in Output Folder") { value = _deleteOrphans };
                orphanToggle.RegisterValueChangedCallback(evt => _deleteOrphans = evt.newValue);
                settingsCard.Add(orphanToggle);
            }
            else
            {
                var containerNameField = new TextField("Container Asset Name") { value = _containerAssetName ?? "Database" };
                containerNameField.RegisterValueChangedCallback(evt => _containerAssetName = evt.newValue);
                settingsCard.Add(containerNameField);

                var listFieldField = new TextField("Container List Field Name") { value = _containerListFieldName ?? "items" };
                listFieldField.RegisterValueChangedCallback(evt =>
                {
                    _containerListFieldName = evt.newValue;
                    RebuildMappingsForCurrentType();
                    SelectTab(TabSpreadsheetImport);
                });
                settingsCard.Add(listFieldField);
            }

            var sepField = new TextField("List/Array Element Separator") { value = _listSeparator ?? "|" };
            sepField.RegisterValueChangedCallback(evt => _listSeparator = evt.newValue);
            settingsCard.Add(sepField);

            var autoReimportToggle = new Toggle("Auto-Reimport When Spreadsheet Changes (Profile)") { value = _autoReimportOnChange };
            autoReimportToggle.RegisterValueChangedCallback(evt => _autoReimportOnChange = evt.newValue);
            settingsCard.Add(autoReimportToggle);

            _body.Add(settingsCard);

            // 4. Column-to-field mappings card
            var mappingCard = new VisualElement();
            mappingCard.AddToClassList("sdt-card");

            var mapHeaderRow = MakeRow();
            var mapTitle = MakeSectionTitle("4. Column-to-Field Mappings");
            mapTitle.style.flexGrow = 1f;
            mapHeaderRow.Add(mapTitle);
            mapHeaderRow.Add(new Button(() =>
            {
                RebuildMappingsForCurrentType();
                SelectTab(TabSpreadsheetImport);
            }) { text = "Auto-Map" });
            mappingCard.Add(mapHeaderRow);

            Type mappingTargetType = ResolveMappingTargetType(targetType);
            if (mappingTargetType == null)
            {
                var hint = new Label("Select a valid target ScriptableObject type above to configure column-to-field mappings.");
                hint.AddToClassList("sdt-muted");
                mappingCard.Add(hint);
            }
            else
            {
                List<SerializableFieldDescriptor> fields = FieldMappingUtility.GetSerializableFields(mappingTargetType);
                var fieldLabels = new List<string> { "(Unmapped)" };
                var fieldNames = new List<string> { string.Empty };
                foreach (SerializableFieldDescriptor f in fields)
                {
                    fieldLabels.Add($"{f.FieldName}  ({f.FieldType.Name})");
                    fieldNames.Add(f.FieldName);
                }

                for (int i = 0; i < _mappings.Count; i++)
                {
                    ColumnFieldMapping mapping = _mappings[i];
                    var row = new VisualElement();
                    row.AddToClassList("sdt-row--nowrap");

                    var enabledToggle = new Toggle { value = mapping.Enabled };
                    enabledToggle.style.marginRight = 6f;
                    enabledToggle.RegisterValueChangedCallback(evt => mapping.Enabled = evt.newValue);
                    row.Add(enabledToggle);

                    var colLbl = new Label(mapping.ColumnName);
                    colLbl.style.width = 160f;
                    colLbl.style.flexShrink = 0f;
                    colLbl.AddToClassList("sdt-mono");
                    row.Add(colLbl);

                    var arrow = new Label("->");
                    arrow.style.width = 22f;
                    arrow.style.flexShrink = 0f;
                    arrow.AddToClassList("sdt-muted");
                    row.Add(arrow);

                    int currentIdx = Math.Max(0, fieldNames.IndexOf(mapping.TargetFieldName ?? string.Empty));
                    var fieldDropdown = new DropdownField(fieldLabels, currentIdx);
                    fieldDropdown.AddToClassList("sdt-grow");
                    fieldDropdown.RegisterValueChangedCallback(evt =>
                    {
                        int nextIdx = fieldLabels.IndexOf(evt.newValue);
                        if (nextIdx >= 0)
                        {
                            mapping.TargetFieldName = fieldNames[nextIdx];
                            mapping.Enabled = nextIdx > 0;
                            enabledToggle.SetValueWithoutNotify(mapping.Enabled);
                        }
                    });
                    row.Add(fieldDropdown);

                    mappingCard.Add(row);
                }
            }

            var convertBtn = new Button(RunSpreadsheetConversion) { text = "Convert Spreadsheet to ScriptableObjects" };
            convertBtn.AddToClassList("sdt-primary-btn");
            convertBtn.SetEnabled(targetType != null);
            mappingCard.Add(convertBtn);

            _body.Add(mappingCard);
        }

        private void BuildImportReportCard()
        {
            var card = MakeCard("Import Report");

            var kpiRow = new VisualElement();
            kpiRow.AddToClassList("sdt-kpi-row");
            AddKpi(kpiRow, "Created", _lastReport.CreatedCount.ToString());
            AddKpi(kpiRow, "Updated", _lastReport.UpdatedCount.ToString());
            AddKpi(kpiRow, "Skipped", _lastReport.SkippedCount.ToString());
            AddKpi(kpiRow, "Deleted", _lastReport.DeletedCount.ToString());
            AddKpi(kpiRow, "Warnings", _lastReport.WarningCount.ToString());
            AddKpi(kpiRow, "Errors", _lastReport.ErrorCount.ToString());
            card.Add(kpiRow);

            // Synergy handoff button: Open Output in Bulk Edit
            if (_lastImportedType != null && !string.IsNullOrEmpty(_lastImportedFolder) && AssetDatabase.IsValidFolder(_lastImportedFolder))
            {
                var handoffRow = MakeRow();
                var openBulkBtn = new Button(() => OpenInBulkEdit(_lastImportedType, _lastImportedFolder))
                {
                    text = $"Open Output in Bulk Edit ({_lastImportedType.Name})"
                };
                handoffRow.Add(openBulkBtn);
                card.Add(handoffRow);
            }

            if (_lastReport.Messages.Count > 0)
            {
                var msgScroll = new ScrollView(ScrollViewMode.Vertical);
                msgScroll.style.maxHeight = 180f;

                foreach (ImportMessage msg in _lastReport.Messages)
                {
                    var item = new VisualElement();
                    item.AddToClassList("sdt-msg-item");
                    if (msg.Severity == ImportMessageSeverity.Warning)
                        item.AddToClassList("sdt-msg-item--warning");
                    else if (msg.Severity == ImportMessageSeverity.Error)
                        item.AddToClassList("sdt-msg-item--error");

                    var lbl = new Label(msg.ToString());
                    lbl.AddToClassList("sdt-mono");
                    lbl.style.flexGrow = 1f;
                    item.Add(lbl);

                    if (!string.IsNullOrEmpty(msg.AssetPath))
                    {
                        string capturedPath = msg.AssetPath;
                        item.Add(new Button(() =>
                        {
                            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(capturedPath);
                            if (asset != null)
                            {
                                Selection.activeObject = asset;
                                EditorGUIUtility.PingObject(asset);
                            }
                        }) { text = "Ping" });
                    }

                    msgScroll.Add(item);
                }

                card.Add(msgScroll);
            }

            _body.Add(card);
        }

        private void RegisterSpreadsheetDropTarget(VisualElement element)
        {
            element.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (TryGetDraggedSpreadsheetPath(out _))
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    element.AddToClassList("sdt-card--drop-hover");
                    evt.StopPropagation();
                }
            });

            element.RegisterCallback<DragLeaveEvent>(_ => element.RemoveFromClassList("sdt-card--drop-hover"));

            element.RegisterCallback<DragPerformEvent>(evt =>
            {
                element.RemoveFromClassList("sdt-card--drop-hover");
                if (TryGetDraggedSpreadsheetPath(out string droppedPath))
                {
                    DragAndDrop.AcceptDrag();
                    LoadSpreadsheetPath(droppedPath);
                    evt.StopPropagation();
                }
            });
        }

        private static bool TryGetDraggedSpreadsheetPath(out string path)
        {
            path = null;
            if (DragAndDrop.paths != null)
            {
                for (int i = 0; i < DragAndDrop.paths.Length; i++)
                {
                    if (SpreadsheetLoader.IsSupportedFile(DragAndDrop.paths[i]))
                    {
                        path = DragAndDrop.paths[i];
                        return true;
                    }
                }
            }

            if (DragAndDrop.objectReferences != null)
            {
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    string assetPath = AssetDatabase.GetAssetPath(DragAndDrop.objectReferences[i]);
                    if (SpreadsheetLoader.IsSupportedFile(assetPath))
                    {
                        path = assetPath;
                        return true;
                    }
                }
            }

            return false;
        }

        // =====================================================================
        // Tab 1: Batch Create
        // =====================================================================

        private void BuildBatchCreateTab()
        {
            var setupCard = MakeCard("1. ScriptableObject Type & Export Target");

            // Type dropdown + MonoScript picker synced
            AddTypeAndScriptPicker(
                setupCard,
                _batchCreateType,
                _batchCreateScript,
                onTypeChosen: (newType, newScript) =>
                {
                    if (_batchCreateType != null && newType != _batchCreateType && _draftItems.Count > 0)
                    {
                        bool ok = EditorUtility.DisplayDialog(
                            "Change ScriptableObject Type?",
                            "Changing the ScriptableObject class will clear the current in-memory draft entries. Continue?",
                            "Change Type",
                            "Cancel");
                        if (!ok)
                        {
                            SelectTab(TabBatchCreate);
                            return;
                        }
                        ClearDraftItems(destroyUnpersistedInstances: true);
                    }

                    _batchCreateType = newType;
                    _batchCreateScript = newScript;
                    SetStatus(newType != null ? $"Batch Create target: {newType.FullName}" : "Cleared Batch Create target.");
                    SelectTab(TabBatchCreate);
                });

            // Export folder
            var folderRow = MakeRow();
            var folderField = new TextField("Export Folder") { value = _batchExportFolder ?? "Assets" };
            folderField.AddToClassList("sdt-grow");
            folderField.RegisterValueChangedCallback(evt => _batchExportFolder = evt.newValue);
            folderRow.Add(folderField);
            folderRow.Add(new Button(() =>
            {
                string picked = EditorUtility.OpenFolderPanel("Choose Export Folder Inside Assets", Application.dataPath, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    if (TryConvertToAssetPath(picked, out string rel))
                    {
                        _batchExportFolder = rel;
                        folderField.value = rel;
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("Invalid Folder", "Selected folder must be inside the project's Assets folder.", "OK");
                    }
                }
            }) { text = "Browse..." });
            setupCard.Add(folderRow);

            // Count & pattern controls
            var patternRow = MakeRow();
            var countField = new UnityEngine.UIElements.IntegerField("Count") { value = _batchCount };
            countField.style.width = 140f;
            var patternField = new TextField("Naming Pattern") { value = _batchNameTemplate ?? "{type}_{00}" };
            patternField.AddToClassList("sdt-grow");
            patternField.RegisterValueChangedCallback(evt => _batchNameTemplate = evt.newValue);
            patternRow.Add(countField);
            patternRow.Add(patternField);
            setupCard.Add(patternRow);

            var tokenHint = new Label("Tokens: {type}, {index}, {00}, {000}, {name}");
            tokenHint.AddToClassList("sdt-muted");
            setupCard.Add(tokenHint);

            var addNBtn = new Button(() =>
            {
                AddDraftEntries(_batchCount);
                RenderDraftList();
            }) { text = $"Add {_batchCount} Entries" };

            countField.RegisterValueChangedCallback(evt =>
            {
                _batchCount = Mathf.Clamp(evt.newValue, 1, 200);
                if (evt.newValue != _batchCount)
                    countField.SetValueWithoutNotify(_batchCount);
                addNBtn.text = $"Add {_batchCount} Entries";
            });

            var actionRow = MakeRow();
            var add1Btn = new Button(() =>
            {
                AddDraftEntries(1);
                RenderDraftList();
            }) { text = "Add 1 Entry" };
            var clearBtn = new Button(() =>
            {
                ClearDraftItems(destroyUnpersistedInstances: true);
                SetStatus("Cleared all in-memory drafts.");
                SelectTab(TabBatchCreate);
            }) { text = "Clear Drafts" };

            add1Btn.SetEnabled(_batchCreateType != null);
            addNBtn.SetEnabled(_batchCreateType != null);
            clearBtn.SetEnabled(_draftItems.Count > 0);

            actionRow.Add(add1Btn);
            actionRow.Add(addNBtn);
            actionRow.Add(clearBtn);
            setupCard.Add(actionRow);

            _body.Add(setupCard);

            // Post-export handoff banner
            if (_lastBatchExportedType != null && !string.IsNullOrEmpty(_lastBatchExportedFolder) && AssetDatabase.IsValidFolder(_lastBatchExportedFolder))
            {
                var handoffBox = new VisualElement();
                handoffBox.AddToClassList("sdt-banner-info");
                var hRow = MakeRow();
                var hLbl = new Label($"Last batch exported '{_lastBatchExportedType.Name}' assets to '{_lastBatchExportedFolder}'.");
                hLbl.AddToClassList("sdt-mono");
                hLbl.style.flexGrow = 1f;
                hRow.Add(hLbl);
                hRow.Add(new Button(() => OpenInBulkEdit(_lastBatchExportedType, _lastBatchExportedFolder))
                {
                    text = "Open Created in Bulk Edit"
                });
                handoffBox.Add(hRow);
                _body.Add(handoffBox);
            }

            // Draft entries list card
            var listCard = MakeCard($"2. Draft Entries ({_draftItems.Count})");
            var toolbarRow = MakeRow();
            var searchField = new TextField("Search") { value = _batchSearchFilter ?? string.Empty };
            searchField.AddToClassList("sdt-grow");
            searchField.RegisterValueChangedCallback(evt =>
            {
                _batchSearchFilter = evt.newValue;
                RenderDraftList();
            });
            toolbarRow.Add(searchField);
            toolbarRow.Add(new Button(() =>
            {
                foreach (ScriptableWrapper item in _draftItems) item.IsExpanded = true;
                RenderDraftList();
            }) { text = "Expand All" });
            toolbarRow.Add(new Button(() =>
            {
                foreach (ScriptableWrapper item in _draftItems) item.IsExpanded = false;
                RenderDraftList();
            }) { text = "Collapse All" });
            listCard.Add(toolbarRow);

            _draftListContainer = new VisualElement();
            listCard.Add(_draftListContainer);
            _body.Add(listCard);

            RenderDraftList();
        }

        private void RenderDraftList()
        {
            if (_draftListContainer == null)
                return;

            _draftListContainer.Clear();

            if (_draftItems.Count == 0)
            {
                var empty = new Label(_batchCreateType == null
                    ? "Select a ScriptableObject type above, then click 'Add 1 Entry' or 'Add N Entries'."
                    : "No draft entries yet. Use 'Add 1 Entry' or 'Add N Entries' to begin.");
                empty.AddToClassList("sdt-muted");
                _draftListContainer.Add(empty);
                return;
            }

            for (int i = 0; i < _draftItems.Count; i++)
            {
                ScriptableWrapper item = _draftItems[i];
                if (item == null || item.Instance == null || item.SerializedObject == null)
                    continue;

                if (!MatchesSearch(item.AssetName, _batchSearchFilter))
                    continue;

                int capturedIndex = i;
                string typeName = _batchCreateType != null ? _batchCreateType.Name : item.Instance.GetType().Name;

                var card = new VisualElement();
                card.AddToClassList("sdt-item-card");

                var headerRow = new VisualElement();
                headerRow.AddToClassList("sdt-item-header");

                var foldout = new Foldout
                {
                    text = $"#{i + 1} {typeName}: {item.AssetName}",
                    value = item.IsExpanded
                };
                foldout.style.flexGrow = 1f;

                var btnRow = new VisualElement();
                btnRow.AddToClassList("sdt-row");
                btnRow.style.marginBottom = 0f;

                btnRow.Add(new Button(() =>
                {
                    string cloneName = ScriptableBatchNaming.FormatName(_batchNameTemplate, typeName, _nextDraftIndex++);
                    ScriptableWrapper cloned = ScriptableBatchOperations.CloneWrapper(_draftItems[capturedIndex], cloneName);
                    _draftItems.Insert(capturedIndex + 1, cloned);
                    SetStatus($"Cloned '{item.AssetName}' as '{cloned.AssetName}'.");
                    SelectTab(TabBatchCreate);
                }) { text = "Clone" });

                if (_draftItems.Count > 1)
                {
                    btnRow.Add(new Button(() =>
                    {
                        int updated = ScriptableBatchOperations.CopyFieldsFromSource(_draftItems[capturedIndex], _draftItems);
                        SetStatus($"Copied serialized fields from '{item.AssetName}' to {updated} draft(s).");
                        RenderDraftList();
                    }) { text = "Copy to All" });
                }

                btnRow.Add(new Button(() =>
                {
                    _draftItems[capturedIndex]?.Dispose(destroyUnpersistedInstance: true);
                    _draftItems.RemoveAt(capturedIndex);
                    SetStatus("Removed draft entry.");
                    SelectTab(TabBatchCreate);
                }) { text = "Remove" });

                headerRow.Add(foldout);
                headerRow.Add(btnRow);
                card.Add(headerRow);

                var itemBody = new VisualElement();
                itemBody.AddToClassList("sdt-item-body");
                itemBody.style.display = item.IsExpanded ? DisplayStyle.Flex : DisplayStyle.None;

                var nameField = new TextField("Asset Name") { value = item.AssetName ?? string.Empty };
                nameField.RegisterValueChangedCallback(evt =>
                {
                    item.AssetName = evt.newValue;
                    foldout.text = $"#{capturedIndex + 1} {typeName}: {item.AssetName}";
                });
                itemBody.Add(nameField);
                itemBody.Add(BuildSerializedFieldsContainer(item));

                foldout.RegisterValueChangedCallback(evt =>
                {
                    item.IsExpanded = evt.newValue;
                    itemBody.style.display = evt.newValue ? DisplayStyle.Flex : DisplayStyle.None;
                });

                card.Add(itemBody);
                _draftListContainer.Add(card);
            }

            // Export footer
            var exportRow = MakeRow();
            exportRow.style.marginTop = 8f;
            var exportBtn = new Button(() =>
            {
                if (!AssetDatabase.IsValidFolder(_batchExportFolder))
                {
                    EditorUtility.DisplayDialog(
                        "Invalid Output Folder",
                        $"The folder '{_batchExportFolder}' does not exist. Please select a valid folder inside Assets.",
                        "OK");
                    return;
                }

                int exported = ScriptableBatchExporter.ExportAssets(_draftItems, _batchExportFolder);
                if (exported > 0)
                {
                    _lastBatchExportedType = _batchCreateType;
                    _lastBatchExportedFolder = _batchExportFolder;
                    ClearDraftItems(destroyUnpersistedInstances: false);
                    SetStatus($"Exported {exported} ScriptableObject asset(s) to '{_batchExportFolder}'.");
                    SelectTab(TabBatchCreate);
                }
            }) { text = $"Export All ({_draftItems.Count}) to {_batchExportFolder}" };
            exportBtn.AddToClassList("sdt-primary-btn");
            exportBtn.AddToClassList("sdt-grow");
            exportBtn.SetEnabled(!EditorApplication.isCompiling && !EditorApplication.isUpdating);
            exportRow.Add(exportBtn);

            _draftListContainer.Add(exportRow);
        }

        // =====================================================================
        // Tab 2: Bulk Edit & Rename
        // =====================================================================

        private void BuildBulkEditTab()
        {
            var sourceCard = MakeCard("1. Load Existing Assets");

            AddTypeAndScriptPicker(
                sourceCard,
                _bulkEditType,
                _bulkEditScript,
                onTypeChosen: (newType, newScript) =>
                {
                    _bulkEditType = newType;
                    _bulkEditScript = newScript;
                    LoadExistingBulkItems();
                    SetStatus(newType != null
                        ? $"Loaded {_loadedItems.Count} '{newType.Name}' asset(s) from '{_bulkSourceFolder}'."
                        : "Cleared Bulk Edit type.");
                    SelectTab(TabBulkEdit);
                });

            var folderRow = MakeRow();
            var folderField = new TextField("Source Folder") { value = _bulkSourceFolder ?? "Assets" };
            folderField.AddToClassList("sdt-grow");
            folderField.RegisterValueChangedCallback(evt => _bulkSourceFolder = evt.newValue);
            folderRow.Add(folderField);
            folderRow.Add(new Button(() =>
            {
                string picked = EditorUtility.OpenFolderPanel("Choose Source Folder Inside Assets", Application.dataPath, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    if (TryConvertToAssetPath(picked, out string rel))
                    {
                        _bulkSourceFolder = rel;
                        folderField.value = rel;
                        if (_bulkEditType != null)
                        {
                            LoadExistingBulkItems();
                            SelectTab(TabBulkEdit);
                        }
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("Invalid Folder", "Selected folder must be inside the project's Assets folder.", "OK");
                    }
                }
            }) { text = "Browse..." });
            sourceCard.Add(folderRow);

            var loadRow = MakeRow();
            var subToggle = new Toggle("Include Subfolders") { value = _bulkIncludeSubfolders };
            subToggle.RegisterValueChangedCallback(evt => _bulkIncludeSubfolders = evt.newValue);
            loadRow.Add(subToggle);
            var reloadBtn = new Button(() =>
            {
                LoadExistingBulkItems();
                SetStatus($"Loaded {_loadedItems.Count} asset(s) from '{_bulkSourceFolder}'.");
                SelectTab(TabBulkEdit);
            }) { text = "Load / Reload Assets" };
            reloadBtn.SetEnabled(_bulkEditType != null);
            loadRow.Add(reloadBtn);
            sourceCard.Add(loadRow);
            _body.Add(sourceCard);

            // Batch rename card
            if (_bulkEditType != null)
            {
                var renameCard = MakeCard("2. Batch Rename Rules");

                var fixRow = MakeRow();
                var preField = new TextField("Prefix") { value = _renamePrefix ?? string.Empty };
                preField.AddToClassList("sdt-grow");
                preField.RegisterValueChangedCallback(evt => _renamePrefix = evt.newValue);
                var sufField = new TextField("Suffix") { value = _renameSuffix ?? string.Empty };
                sufField.AddToClassList("sdt-grow");
                sufField.RegisterValueChangedCallback(evt => _renameSuffix = evt.newValue);
                fixRow.Add(preField);
                fixRow.Add(sufField);
                renameCard.Add(fixRow);

                var frRow = MakeRow();
                var findField = new TextField("Find") { value = _renameFind ?? string.Empty };
                findField.AddToClassList("sdt-grow");
                findField.RegisterValueChangedCallback(evt => _renameFind = evt.newValue);
                var repField = new TextField("Replace") { value = _renameReplace ?? string.Empty };
                repField.AddToClassList("sdt-grow");
                repField.RegisterValueChangedCallback(evt => _renameReplace = evt.newValue);
                frRow.Add(findField);
                frRow.Add(repField);
                renameCard.Add(frRow);

                var patRow = MakeRow();
                var patField = new TextField("Renumber Pattern") { value = _renamePattern ?? "{type}_{00}" };
                patField.AddToClassList("sdt-grow");
                patField.RegisterValueChangedCallback(evt => _renamePattern = evt.newValue);
                patRow.Add(patField);
                renameCard.Add(patRow);

                var renameBtns = MakeRow();
                renameBtns.Add(new Button(() =>
                {
                    foreach (ScriptableWrapper item in _loadedItems)
                    {
                        item.AssetName = ScriptableBatchNaming.ApplyRenameRule(
                            item.AssetName,
                            _renamePrefix,
                            _renameSuffix,
                            _renameFind,
                            _renameReplace);
                    }
                    SetStatus($"Queued rename rule on {_loadedItems.Count} loaded asset(s). Click 'Save & Rename All' to commit.");
                    RenderLoadedList();
                }) { text = "Apply Rename Rules to Loaded" });

                renameBtns.Add(new Button(() =>
                {
                    for (int i = 0; i < _loadedItems.Count; i++)
                    {
                        _loadedItems[i].AssetName = ScriptableBatchNaming.FormatName(
                            _renamePattern,
                            _bulkEditType.Name,
                            i + 1,
                            _loadedItems[i].AssetName);
                    }
                    SetStatus($"Queued pattern renumbering on {_loadedItems.Count} loaded asset(s). Click 'Save & Rename All' to commit.");
                    RenderLoadedList();
                }) { text = "Renumber with Pattern" });
                renameCard.Add(renameBtns);

                _body.Add(renameCard);
            }

            // Exported CSV round-trip handoff banner
            if (!string.IsNullOrEmpty(_lastExportedCsvPath) && File.Exists(_lastExportedCsvPath))
            {
                var csvBanner = new VisualElement();
                csvBanner.AddToClassList("sdt-banner-info");
                var row = MakeRow();
                var lbl = new Label($"Exported CSV: {_lastExportedCsvPath}");
                lbl.AddToClassList("sdt-mono");
                lbl.style.flexGrow = 1f;
                row.Add(lbl);
                row.Add(new Button(() => LoadSpreadsheetPath(_lastExportedCsvPath))
                {
                    text = "Open CSV in Spreadsheet Import"
                });
                csvBanner.Add(row);
                _body.Add(csvBanner);
            }

            // Loaded assets list card
            var listCard = MakeCard($"3. Loaded Assets ({_loadedItems.Count})");
            var toolbarRow = MakeRow();
            var searchField = new TextField("Search") { value = _bulkSearchFilter ?? string.Empty };
            searchField.AddToClassList("sdt-grow");
            searchField.RegisterValueChangedCallback(evt =>
            {
                _bulkSearchFilter = evt.newValue;
                RenderLoadedList();
            });
            toolbarRow.Add(searchField);
            toolbarRow.Add(new Button(() =>
            {
                foreach (ScriptableWrapper item in _loadedItems) item.IsExpanded = true;
                RenderLoadedList();
            }) { text = "Expand All" });
            toolbarRow.Add(new Button(() =>
            {
                foreach (ScriptableWrapper item in _loadedItems) item.IsExpanded = false;
                RenderLoadedList();
            }) { text = "Collapse All" });
            listCard.Add(toolbarRow);

            _loadedListContainer = new VisualElement();
            listCard.Add(_loadedListContainer);
            _body.Add(listCard);

            RenderLoadedList();
        }

        private void RenderLoadedList()
        {
            if (_loadedListContainer == null)
                return;

            _loadedListContainer.Clear();

            if (_loadedItems.Count == 0)
            {
                var empty = new Label(_bulkEditType == null
                    ? "Select a ScriptableObject type and source folder above, then click 'Load / Reload Assets'."
                    : $"No '{_bulkEditType.Name}' assets loaded from '{_bulkSourceFolder}'.");
                empty.AddToClassList("sdt-muted");
                _loadedListContainer.Add(empty);
                return;
            }

            for (int i = 0; i < _loadedItems.Count; i++)
            {
                ScriptableWrapper item = _loadedItems[i];
                if (item == null || item.Instance == null || item.SerializedObject == null)
                    continue;

                if (!MatchesSearch(item.AssetName, _bulkSearchFilter))
                    continue;

                int capturedIndex = i;

                var card = new VisualElement();
                card.AddToClassList("sdt-item-card");

                var headerRow = new VisualElement();
                headerRow.AddToClassList("sdt-item-header");

                var foldout = new Foldout
                {
                    text = $"#{i + 1} {item.AssetName} ({item.SourceAssetPath})",
                    value = item.IsExpanded
                };
                foldout.style.flexGrow = 1f;

                var btnRow = new VisualElement();
                btnRow.AddToClassList("sdt-row");
                btnRow.style.marginBottom = 0f;

                btnRow.Add(new Button(() =>
                {
                    Selection.activeObject = item.Instance;
                    EditorGUIUtility.PingObject(item.Instance);
                }) { text = "Ping" });

                if (_loadedItems.Count > 1)
                {
                    btnRow.Add(new Button(() =>
                    {
                        int updated = ScriptableBatchOperations.CopyFieldsFromSource(_loadedItems[capturedIndex], _loadedItems);
                        SetStatus($"Copied serialized fields from '{item.AssetName}' to {updated} asset(s).");
                        RenderLoadedList();
                    }) { text = "Copy to All" });
                }

                btnRow.Add(new Button(() =>
                {
                    _loadedItems[capturedIndex]?.Dispose(destroyUnpersistedInstance: false);
                    _loadedItems.RemoveAt(capturedIndex);
                    SetStatus("Unloaded asset from Bulk Edit list.");
                    SelectTab(TabBulkEdit);
                }) { text = "Unload" });

                headerRow.Add(foldout);
                headerRow.Add(btnRow);
                card.Add(headerRow);

                var itemBody = new VisualElement();
                itemBody.AddToClassList("sdt-item-body");
                itemBody.style.display = item.IsExpanded ? DisplayStyle.Flex : DisplayStyle.None;

                var nameField = new TextField("Asset Name") { value = item.AssetName ?? string.Empty };
                nameField.RegisterValueChangedCallback(evt =>
                {
                    item.AssetName = evt.newValue;
                    foldout.text = $"#{capturedIndex + 1} {item.AssetName} ({item.SourceAssetPath})";
                });
                itemBody.Add(nameField);
                itemBody.Add(BuildSerializedFieldsContainer(item));

                foldout.RegisterValueChangedCallback(evt =>
                {
                    item.IsExpanded = evt.newValue;
                    itemBody.style.display = evt.newValue ? DisplayStyle.Flex : DisplayStyle.None;
                });

                card.Add(itemBody);
                _loadedListContainer.Add(card);
            }

            // Action footer: Save & Rename All + Export Loaded to CSV...
            var footerRow = MakeRow();
            footerRow.style.marginTop = 8f;

            var saveBtn = new Button(() =>
            {
                BulkSaveResult result = ScriptableBatchOperations.ApplyChangesToExistingAssets(_loadedItems);
                SetStatus($"Saved {result.SavedCount} asset(s), renamed {result.RenamedCount} asset(s).");
                Debug.Log($"[ScriptableDataToolkit] Saved {result.SavedCount} asset(s), renamed {result.RenamedCount} asset(s).");
                RenderLoadedList();
            }) { text = $"Save & Rename All ({_loadedItems.Count})" };
            saveBtn.AddToClassList("sdt-primary-btn");
            saveBtn.AddToClassList("sdt-grow");
            saveBtn.SetEnabled(!EditorApplication.isCompiling && !EditorApplication.isUpdating);
            footerRow.Add(saveBtn);

            var exportCsvBtn = new Button(ExportLoadedAssetsToCsv)
            {
                text = "Export Loaded to CSV..."
            };
            exportCsvBtn.style.height = 30f;
            exportCsvBtn.style.marginTop = 4f;
            footerRow.Add(exportCsvBtn);

            _loadedListContainer.Add(footerRow);
        }

        private void ExportLoadedAssetsToCsv()
        {
            if (_loadedItems.Count == 0 || _bulkEditType == null)
            {
                SetStatus("No assets loaded to export.");
                return;
            }

            // Flush any pending SerializedObject edits before reading field values via reflection
            var assets = new List<ScriptableObject>(_loadedItems.Count);
            for (int i = 0; i < _loadedItems.Count; i++)
            {
                ScriptableWrapper w = _loadedItems[i];
                if (w == null || w.Instance == null)
                    continue;
                w.SerializedObject?.ApplyModifiedProperties();
                assets.Add(w.Instance);
            }

            string defaultFileName = $"{_bulkEditType.Name}s";
            string savePath = EditorUtility.SaveFilePanel(
                "Export ScriptableObjects to CSV",
                Application.dataPath,
                defaultFileName,
                "csv");
            if (string.IsNullOrEmpty(savePath))
                return;

            char sep = !string.IsNullOrEmpty(_listSeparator) ? _listSeparator[0] : '|';
            int rows = ScriptableCsvExporter.ExportToCsvFile(
                _bulkEditType,
                assets,
                savePath,
                new CsvExportOptions { ListSeparator = sep });

            _lastExportedCsvPath = savePath;
            string projectRel = ToProjectRelativeIfInsideAssets(savePath);
            if (projectRel.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                AssetDatabase.Refresh();
                UnityEngine.Object csvAsset = AssetDatabase.LoadMainAssetAtPath(projectRel);
                if (csvAsset != null)
                    EditorGUIUtility.PingObject(csvAsset);
            }

            SetStatus($"Exported {rows} '{_bulkEditType.Name}' asset(s) to CSV: {projectRel}");
            SelectTab(TabBulkEdit);
        }

        // =====================================================================
        // Tab 3: Class Generator
        // =====================================================================

        private void BuildClassGeneratorTab()
        {
            if (_loadedSheet == null)
            {
                var emptyCard = MakeCard("Generate New ScriptableObject C# Class");
                var msg = new Label("Load a .csv, .tsv, or .xlsx file in the Spreadsheet Import tab first so columns and types can be inferred automatically.");
                msg.AddToClassList("sdt-muted");
                emptyCard.Add(msg);

                var btnRow = MakeRow();
                btnRow.style.marginTop = 8f;
                btnRow.Add(new Button(() => SelectTab(TabSpreadsheetImport)) { text = "Go to Spreadsheet Import" });
                emptyCard.Add(btnRow);
                _body.Add(emptyCard);
                return;
            }

            var classCard = MakeCard($"1. Class Settings (from sheet '{_loadedSheet.Name}')");

            var classNameField = new TextField("Class Name") { value = _genClassName ?? "GeneratedData" };
            classNameField.RegisterValueChangedCallback(evt => _genClassName = evt.newValue);
            classCard.Add(classNameField);

            var nsField = new TextField("Namespace (Optional)") { value = _genNamespace ?? string.Empty };
            nsField.RegisterValueChangedCallback(evt => _genNamespace = evt.newValue);
            classCard.Add(nsField);

            var menuField = new TextField("CreateAssetMenu Path") { value = _genMenuPath ?? $"Data/{_genClassName}" };
            menuField.RegisterValueChangedCallback(evt => _genMenuPath = evt.newValue);
            classCard.Add(menuField);

            var outRow = MakeRow();
            var outFolderField = new TextField("Script Output Folder") { value = _genOutputFolder ?? "Assets/Scripts/Generated" };
            outFolderField.AddToClassList("sdt-grow");
            outFolderField.RegisterValueChangedCallback(evt => _genOutputFolder = evt.newValue);
            outRow.Add(outFolderField);
            outRow.Add(new Button(() =>
            {
                string picked = EditorUtility.OpenFolderPanel("Select Script Output Folder", Application.dataPath, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    _genOutputFolder = ToProjectRelativeIfInsideAssets(picked);
                    outFolderField.value = _genOutputFolder;
                }
            }) { text = "Select..." });
            classCard.Add(outRow);

            var containerNameField = new TextField("Container Class Name")
            {
                value = string.IsNullOrWhiteSpace(_genContainerClassName) ? $"{_genClassName}Database" : _genContainerClassName
            };
            containerNameField.style.display = _genContainerClass ? DisplayStyle.Flex : DisplayStyle.None;
            containerNameField.RegisterValueChangedCallback(evt => _genContainerClassName = evt.newValue);

            var containerToggle = new Toggle("Also Generate Container Database Class") { value = _genContainerClass };
            containerToggle.RegisterValueChangedCallback(evt =>
            {
                _genContainerClass = evt.newValue;
                containerNameField.style.display = evt.newValue ? DisplayStyle.Flex : DisplayStyle.None;
            });
            classCard.Add(containerToggle);
            classCard.Add(containerNameField);
            _body.Add(classCard);

            // Inferred fields card
            var fieldsCard = new VisualElement();
            fieldsCard.AddToClassList("sdt-card");

            var fHeader = MakeRow();
            var fTitle = MakeSectionTitle($"2. Inferred Fields ({_genFields.Count})");
            fTitle.style.flexGrow = 1f;
            fHeader.Add(fTitle);
            fHeader.Add(new Button(() =>
            {
                RebuildInferredFields();
                SetStatus("Re-inferred field types from loaded sheet.");
                SelectTab(TabClassGenerator);
            }) { text = "Re-Infer Types" });
            fieldsCard.Add(fHeader);

            for (int i = 0; i < _genFields.Count; i++)
            {
                GeneratedFieldSpec spec = _genFields[i];
                var row = new VisualElement();
                row.AddToClassList("sdt-row--nowrap");

                var incToggle = new Toggle { value = spec.Include, tooltip = "Include field in generated class" };
                incToggle.style.marginRight = 4f;
                incToggle.RegisterValueChangedCallback(evt => spec.Include = evt.newValue);
                row.Add(incToggle);

                var colLbl = new Label(spec.ColumnName);
                colLbl.style.width = 130f;
                colLbl.style.flexShrink = 0f;
                colLbl.AddToClassList("sdt-mono");
                row.Add(colLbl);

                var fieldNameInput = new TextField { value = spec.FieldName ?? string.Empty };
                fieldNameInput.AddToClassList("sdt-grow");
                fieldNameInput.RegisterValueChangedCallback(evt => spec.FieldName = evt.newValue);
                row.Add(fieldNameInput);

                var typeInput = new TextField { value = spec.TypeName ?? "string" };
                typeInput.style.width = 110f;
                typeInput.style.flexShrink = 0f;
                typeInput.RegisterValueChangedCallback(evt => spec.TypeName = evt.newValue);
                row.Add(typeInput);

                var idToggle = new Toggle("ID") { value = spec.IsIdField, tooltip = "Mark with [SpreadsheetId]" };
                idToggle.style.width = 48f;
                idToggle.style.flexShrink = 0f;
                idToggle.style.marginLeft = 4f;
                idToggle.RegisterValueChangedCallback(evt => spec.IsIdField = evt.newValue);
                row.Add(idToggle);

                fieldsCard.Add(row);
            }

            var actions = MakeRow();
            actions.style.marginTop = 8f;

            var genBtn = new Button(() =>
            {
                var req = new CodeGenerationRequest
                {
                    ClassName = _genClassName,
                    Namespace = _genNamespace,
                    OutputFolder = _genOutputFolder,
                    CreateAssetMenuPath = _genMenuPath,
                    GenerateContainerClass = _genContainerClass,
                    ContainerClassName = _genContainerClassName,
                    Fields = _genFields
                };

                string path = ScriptableObjectCodeGenerator.WriteScriptFile(req);
                SetStatus($"Generated C# ScriptableObject class at '{path}'.");
                EditorUtility.DisplayDialog(
                    "Script Generated",
                    $"Generated ScriptableObject class at:\n{path}\n\nWait for Unity to finish compiling, then use 'Spreadsheet Import' to generate .asset files.",
                    "OK");
                SelectTab(TabSpreadsheetImport);
            }) { text = "Generate C# Script" };
            genBtn.AddToClassList("sdt-primary-btn");
            genBtn.AddToClassList("sdt-grow");
            actions.Add(genBtn);

            var backBtn = new Button(() => SelectTab(TabSpreadsheetImport)) { text = "Back to Spreadsheet Import" };
            backBtn.style.height = 30f;
            backBtn.style.marginTop = 4f;
            actions.Add(backBtn);

            fieldsCard.Add(actions);
            _body.Add(fieldsCard);
        }

        // =====================================================================
        // Shared UI Helpers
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

        private Type GetSelectedImportTargetType()
        {
            if (_importTypeIndex >= 0 && _importTypeIndex < _soTypes.Count)
                return _soTypes[_importTypeIndex];
            return null;
        }

        private void ReloadAfterParseOptionChange()
        {
            if (_loadedSheet != null)
            {
                ReloadSelectedSheet(resetMappings: false);
                SelectTab(TabSpreadsheetImport);
            }
        }

        private void ReloadSpreadsheet(bool resetMappings)
        {
            _loadError = null;
            _loadedSheet = null;
            _sheetNames.Clear();
            _selectedSheetIndex = 0;

            string fullPath = ResolveCurrentSourcePath();
            if (string.IsNullOrEmpty(fullPath))
                return;

            if (!File.Exists(fullPath))
            {
                _loadError = $"File not found: {fullPath}";
                return;
            }

            try
            {
                _sheetNames = SpreadsheetLoader.GetSheetNames(fullPath);
                ReloadSelectedSheet(resetMappings);
            }
            catch (Exception ex)
            {
                _loadError = $"Failed to read spreadsheet: {ex.Message}";
            }
        }

        private void ReloadSelectedSheet(bool resetMappings)
        {
            _loadError = null;
            string fullPath = ResolveCurrentSourcePath();
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
                return;

            try
            {
                string sheetName = (_selectedSheetIndex >= 0 && _selectedSheetIndex < _sheetNames.Count)
                    ? _sheetNames[_selectedSheetIndex]
                    : null;

                _loadedSheet = SpreadsheetLoader.LoadSheet(fullPath, sheetName, _parseOptions);
                _genClassName = ScriptableObjectCodeGenerator.ToValidIdentifier(_loadedSheet.Name, lowerCamelCase: false);
                _genMenuPath = $"Data/{_genClassName}";

                RebuildInferredFields();

                if (resetMappings || _mappings.Count == 0)
                    RebuildMappingsForCurrentType();
            }
            catch (Exception ex)
            {
                _loadError = $"Failed to parse sheet: {ex.Message}";
            }
        }

        private void RebuildMappingsForCurrentType()
        {
            if (_loadedSheet == null)
                return;

            Type mappingTargetType = ResolveMappingTargetType(GetSelectedImportTargetType());
            _mappings = FieldMappingUtility.AutoMapColumns(_loadedSheet.Headers, mappingTargetType);
            _idColumnName = FieldMappingUtility.GuessIdColumn(_loadedSheet.Headers, mappingTargetType);
        }

        private void RebuildInferredFields()
        {
            if (_loadedSheet == null)
                return;

            char sep = !string.IsNullOrEmpty(_listSeparator) ? _listSeparator[0] : '|';
            _genFields = ScriptableObjectCodeGenerator.InferFields(_loadedSheet, sep);
        }

        private Type ResolveMappingTargetType(Type targetType)
        {
            if (targetType == null)
                return null;

            if (_outputMode == ImportOutputMode.OneAssetPerRow)
                return targetType;

            foreach (SerializableFieldDescriptor f in FieldMappingUtility.GetSerializableFields(targetType))
            {
                if (string.Equals(f.FieldName, _containerListFieldName, StringComparison.Ordinal))
                    return ScriptableObjectGenerator.GetListOrArrayElementType(f.FieldType);
            }
            return null;
        }

        private void RunSpreadsheetConversion()
        {
            Type targetType = GetSelectedImportTargetType();
            char sep = !string.IsNullOrEmpty(_listSeparator) ? _listSeparator[0] : '|';

            var request = new ImportRequest
            {
                Sheet = _loadedSheet,
                TargetType = targetType,
                OutputFolder = _importOutputFolder,
                Mappings = _mappings,
                IdColumnName = _idColumnName,
                AssetNamePrefix = _assetNamePrefix,
                AssetNameSuffix = _assetNameSuffix,
                OutputMode = _outputMode,
                ContainerAssetName = _containerAssetName,
                ContainerListFieldName = _containerListFieldName,
                UpdateExisting = _updateExisting,
                DeleteOrphans = _deleteOrphans,
                ListSeparator = sep
            };

            _lastReport = ScriptableObjectGenerator.Execute(request);
            _lastImportedType = targetType;
            _lastImportedFolder = ScriptableObjectGenerator.NormalizeUnityFolder(_importOutputFolder);

            SetStatus($"Import complete — {_lastReport.GetSummaryLine()}");
            Debug.Log($"[ScriptableDataToolkit] Import finished — {_lastReport.GetSummaryLine()}");
            SelectTab(TabSpreadsheetImport);
        }

        private void SaveCurrentProfile()
        {
            if (_profile == null)
            {
                string savePath = EditorUtility.SaveFilePanelInProject(
                    "Save Spreadsheet Import Profile",
                    $"{(_loadedSheet != null ? _loadedSheet.Name : "Spreadsheet")}ImportProfile",
                    "asset",
                    "Choose a location to save the import profile asset.");

                if (string.IsNullOrEmpty(savePath))
                    return;

                _profile = CreateInstance<SpreadsheetImportProfile>();
                AssetDatabase.CreateAsset(_profile, savePath);
            }

            _profile.sourceAsset = _sourceAsset;
            _profile.sourceFilePath = _sourceFilePath;
            _profile.sheetName = (_selectedSheetIndex >= 0 && _selectedSheetIndex < _sheetNames.Count) ? _sheetNames[_selectedSheetIndex] : string.Empty;
            _profile.parseOptions = _parseOptions.Clone();
            _profile.targetTypeAssemblyQualifiedName = GetSelectedImportTargetType()?.AssemblyQualifiedName ?? string.Empty;
            _profile.outputMode = _outputMode;
            _profile.outputFolder = _importOutputFolder;
            _profile.idColumnName = _idColumnName;
            _profile.assetNamePrefix = _assetNamePrefix;
            _profile.assetNameSuffix = _assetNameSuffix;
            _profile.containerAssetName = _containerAssetName;
            _profile.containerListFieldName = _containerListFieldName;
            _profile.updateExisting = _updateExisting;
            _profile.deleteOrphans = _deleteOrphans;
            _profile.autoReimportOnChange = _autoReimportOnChange;
            _profile.listSeparator = _listSeparator;
            _profile.mappings = new List<ColumnFieldMapping>();
            foreach (ColumnFieldMapping m in _mappings)
                _profile.mappings.Add(new ColumnFieldMapping(m.ColumnName, m.TargetFieldName, m.Enabled));

            EditorUtility.SetDirty(_profile);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(_profile);
            SetStatus($"Saved import profile '{_profile.name}'.");
            SelectTab(TabSpreadsheetImport);
        }

        private void AddDraftEntries(int count)
        {
            if (_batchCreateType == null || count <= 0)
                return;

            List<ScriptableWrapper> created = ScriptableBatchOperations.CreateBatch(
                _batchCreateType,
                count,
                _batchNameTemplate,
                _nextDraftIndex);
            _nextDraftIndex += created.Count;
            _draftItems.AddRange(created);
            SetStatus($"Added {created.Count} draft entry(s). Total drafts: {_draftItems.Count}.");
            SelectTab(TabBatchCreate);
        }

        private void LoadExistingBulkItems()
        {
            ClearLoadedItems();
            if (_bulkEditType == null)
                return;

            List<ScriptableWrapper> loaded = ScriptableBatchOperations.LoadExistingAssets(
                _bulkEditType,
                _bulkSourceFolder,
                _bulkIncludeSubfolders);
            _loadedItems.AddRange(loaded);
        }

        private void ClearDraftItems(bool destroyUnpersistedInstances)
        {
            for (int i = 0; i < _draftItems.Count; i++)
                _draftItems[i]?.Dispose(destroyUnpersistedInstances);
            _draftItems.Clear();
            _nextDraftIndex = 1;
        }

        private void ClearLoadedItems()
        {
            for (int i = 0; i < _loadedItems.Count; i++)
                _loadedItems[i]?.Dispose(destroyUnpersistedInstance: false);
            _loadedItems.Clear();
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
            const string pkgPath = "Packages/com.haruchanz64.scriptable-data-toolkit/Editor/UI/ScriptableDataWorkbenchStyles.uss";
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
