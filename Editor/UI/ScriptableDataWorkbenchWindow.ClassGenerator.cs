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

    }
}
