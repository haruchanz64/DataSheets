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


        private void ClearDraftItems(bool destroyUnpersistedInstances)
        {
            for (int i = 0; i < _draftItems.Count; i++)
                _draftItems[i]?.Dispose(destroyUnpersistedInstances);
            _draftItems.Clear();
            _nextDraftIndex = 1;
        }

    }
}
