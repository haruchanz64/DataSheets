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
    public sealed partial class ScriptableDataWorkbenchWindow
    {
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
            Debug.Log($"[DataSheets] Import finished — {_lastReport.GetSummaryLine()}");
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

    }
}
