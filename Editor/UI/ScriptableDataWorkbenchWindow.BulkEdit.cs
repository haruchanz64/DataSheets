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
                Debug.Log($"[DataSheets] Saved {result.SavedCount} asset(s), renamed {result.RenamedCount} asset(s).");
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


        private void ClearLoadedItems()
        {
            for (int i = 0; i < _loadedItems.Count; i++)
                _loadedItems[i]?.Dispose(destroyUnpersistedInstance: false);
            _loadedItems.Clear();
        }

    }
}
