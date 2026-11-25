using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ScriptableDataToolkit.Editor.Batch;
using ScriptableDataToolkit.Editor.Conversion;
using ScriptableDataToolkit.Editor.Parsers;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Editor.Generation
{
    /// <summary>
    /// Controls whether spreadsheet rows are exported as individual assets or into a single container asset.
    /// </summary>
    public enum ImportOutputMode
    {
        /// <summary>Creates or updates one <see cref="ScriptableObject"/> <c>.asset</c> file per spreadsheet row.</summary>
        OneAssetPerRow = 0,

        /// <summary>Populates a <c>List&lt;T&gt;</c> or <c>T[]</c> field on a single container <see cref="ScriptableObject"/> asset.</summary>
        SingleContainerAsset = 1
    }

    /// <summary>
    /// Diagnostic severity level for an <see cref="ImportMessage"/> entry.
    /// </summary>
    public enum ImportMessageSeverity
    {
        /// <summary>Informational event such as skipping an existing asset or deleting an orphan.</summary>
        Info,

        /// <summary>Non-fatal issue such as a cell conversion error, duplicate ID, or missing mapped column.</summary>
        Warning,

        /// <summary>Fatal configuration or validation error that prevented import execution.</summary>
        Error
    }

    /// <summary>
    /// Single diagnostic message recorded during spreadsheet import, optionally linked to a row, column, and output asset path.
    /// </summary>
    public sealed class ImportMessage
    {
        /// <summary>Gets the severity level of this message.</summary>
        public ImportMessageSeverity Severity { get; }

        /// <summary>Gets the zero-based data row index associated with this message, or <c>-1</c> if not row-specific.</summary>
        public int RowIndex { get; }

        /// <summary>Gets the spreadsheet column header name associated with this message, or <c>null</c> if not column-specific.</summary>
        public string ColumnName { get; }

        /// <summary>Gets the project-relative Unity asset path associated with this message, or <c>null</c> if unavailable.</summary>
        public string AssetPath { get; }

        /// <summary>Gets the human-readable diagnostic message text.</summary>
        public string Text { get; }

        /// <summary>Initializes a new import diagnostic message.</summary>
        public ImportMessage(ImportMessageSeverity severity, string text, int rowIndex = -1, string columnName = null, string assetPath = null)
        {
            Severity = severity;
            Text = text;
            RowIndex = rowIndex;
            ColumnName = columnName;
            AssetPath = assetPath;
        }

        /// <summary>Formats the message with severity, 1-based row number, column header, and description text.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(Severity).Append("] ");
            if (RowIndex >= 0)
                sb.Append($"Row {RowIndex + 1}");
            if (!string.IsNullOrEmpty(ColumnName))
                sb.Append(RowIndex >= 0 ? $", Col '{ColumnName}'" : $"Col '{ColumnName}'");
            if (RowIndex >= 0 || !string.IsNullOrEmpty(ColumnName))
                sb.Append(": ");
            sb.Append(Text);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Summary counters and diagnostic log produced by <see cref="ScriptableObjectGenerator.Execute"/>.
    /// </summary>
    public sealed class ImportReport
    {
        /// <summary>Gets the number of newly created <see cref="ScriptableObject"/> assets.</summary>
        public int CreatedCount { get; internal set; }

        /// <summary>Gets the number of existing <see cref="ScriptableObject"/> assets updated in place.</summary>
        public int UpdatedCount { get; internal set; }

        /// <summary>Gets the number of spreadsheet rows skipped due to empty IDs, duplicate names, or disabled overwrite.</summary>
        public int SkippedCount { get; internal set; }

        /// <summary>Gets the number of orphan assets deleted when <see cref="ImportRequest.DeleteOrphans"/> is enabled.</summary>
        public int DeletedCount { get; internal set; }

        /// <summary>Gets the ordered list of informational, warning, and error messages recorded during import.</summary>
        public List<ImportMessage> Messages { get; } = new List<ImportMessage>();

        /// <summary>Gets the count of entries in <see cref="Messages"/> with <see cref="ImportMessageSeverity.Warning"/>.</summary>
        public int WarningCount
        {
            get
            {
                int c = 0;
                foreach (ImportMessage m in Messages)
                    if (m.Severity == ImportMessageSeverity.Warning) c++;
                return c;
            }
        }

        /// <summary>Gets the count of entries in <see cref="Messages"/> with <see cref="ImportMessageSeverity.Error"/>.</summary>
        public int ErrorCount
        {
            get
            {
                int c = 0;
                foreach (ImportMessage m in Messages)
                    if (m.Severity == ImportMessageSeverity.Error) c++;
                return c;
            }
        }

        /// <summary>Appends a diagnostic message to <see cref="Messages"/>.</summary>
        public void AddMessage(ImportMessageSeverity severity, string text, int rowIndex = -1, string columnName = null, string assetPath = null)
        {
            Messages.Add(new ImportMessage(severity, text, rowIndex, columnName, assetPath));
        }

        /// <summary>Builds a single-line summary of asset counts, warnings, and errors.</summary>
        public string GetSummaryLine()
        {
            return $"Created: {CreatedCount} | Updated: {UpdatedCount} | Skipped: {SkippedCount} | Deleted: {DeletedCount} | Warnings: {WarningCount} | Errors: {ErrorCount}";
        }
    }

    /// <summary>
    /// Configuration payload passed to <see cref="ScriptableObjectGenerator.Execute"/> describing the source sheet, target type, mappings, and output behavior.
    /// </summary>
    public sealed class ImportRequest
    {
        /// <summary>Parsed spreadsheet sheet supplying rows to convert.</summary>
        public SpreadsheetSheet Sheet;

        /// <summary>Concrete <see cref="ScriptableObject"/> subclass to create or update (or the container class in <see cref="ImportOutputMode.SingleContainerAsset"/> mode).</summary>
        public Type TargetType;

        /// <summary>Unity project-relative output folder under <c>Assets/</c>.</summary>
        public string OutputFolder = "Assets/GeneratedScriptableObjects";

        /// <summary>Column-to-field mappings applied to each row.</summary>
        public List<ColumnFieldMapping> Mappings = new List<ColumnFieldMapping>();

        /// <summary>Column header whose cell value names each generated asset (or sub-asset); falls back to <c>{TypeName}_{RowIndex:D3}</c> when unset.</summary>
        public string IdColumnName;

        /// <summary>Optional prefix prepended to generated filenames in <see cref="ImportOutputMode.OneAssetPerRow"/> mode.</summary>
        public string AssetNamePrefix = string.Empty;

        /// <summary>Optional suffix appended to generated filenames in <see cref="ImportOutputMode.OneAssetPerRow"/> mode.</summary>
        public string AssetNameSuffix = string.Empty;

        /// <summary>Asset layout mode (one asset per row or single container asset).</summary>
        public ImportOutputMode OutputMode = ImportOutputMode.OneAssetPerRow;

        /// <summary>Filename stem for the container asset in <see cref="ImportOutputMode.SingleContainerAsset"/> mode.</summary>
        public string ContainerAssetName = "Database";

        /// <summary>Name of the <c>List&lt;T&gt;</c> or <c>T[]</c> field on the container type populated with row entries.</summary>
        public string ContainerListFieldName = "items";

        /// <summary>When <c>true</c>, modifies existing assets in place to keep Unity GUIDs intact; when <c>false</c>, existing assets are skipped.</summary>
        public bool UpdateExisting = true;

        /// <summary>When <c>true</c> in <see cref="ImportOutputMode.OneAssetPerRow"/> mode, deletes assets of <see cref="TargetType"/> in <see cref="OutputFolder"/> that were not generated by this run.</summary>
        public bool DeleteOrphans = false;

        /// <summary>Separator character for array, list, and flags-enum cells. Defaults to <c>'|'</c>.</summary>
        public char ListSeparator = '|';

        /// <summary>Optional Unity project folders limiting <see cref="AssetDatabase.FindAssets(string, string[])"/> lookups for <see cref="UnityEngine.Object"/> fields.</summary>
        public string[] AssetSearchFolders;
    }

    /// <summary>
    /// Creates and non-destructively updates <see cref="ScriptableObject"/> assets from parsed <see cref="SpreadsheetSheet"/> data.
    /// </summary>
    public static class ScriptableObjectGenerator
    {
        /// <summary>
        /// Validates <paramref name="request"/> and executes the import inside a batched <see cref="AssetDatabase.StartAssetEditing"/> block, saving and refreshing the AssetDatabase on completion.
        /// </summary>
        /// <param name="request">Import parameters including sheet, target type, folder, and mappings.</param>
        /// <returns>Detailed <see cref="ImportReport"/> with asset counts and per-cell diagnostics.</returns>
        public static ImportReport Execute(ImportRequest request)
        {
            var report = new ImportReport();
            if (request == null)
            {
                report.AddMessage(ImportMessageSeverity.Error, "Import request is null.");
                return report;
            }

            if (request.Sheet == null)
            {
                report.AddMessage(ImportMessageSeverity.Error, "No spreadsheet data loaded.");
                return report;
            }

            if (request.TargetType == null || !typeof(ScriptableObject).IsAssignableFrom(request.TargetType) || request.TargetType.IsAbstract)
            {
                report.AddMessage(ImportMessageSeverity.Error, "Target type must be a concrete ScriptableObject subclass.");
                return report;
            }

            string outputFolder = NormalizeUnityFolder(request.OutputFolder);
            if (!outputFolder.StartsWith("Assets", StringComparison.Ordinal))
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Output folder must be inside 'Assets/': '{request.OutputFolder}'.");
                return report;
            }

            EnsureFolderExists(outputFolder);

            var context = new CellConversionContext
            {
                ListSeparator = request.ListSeparator,
                AssetSearchFolders = request.AssetSearchFolders
            };

            try
            {
                AssetDatabase.StartAssetEditing();

                if (request.OutputMode == ImportOutputMode.SingleContainerAsset)
                {
                    ExecuteContainerMode(request, outputFolder, context, report);
                }
                else
                {
                    ExecuteOneAssetPerRowMode(request, outputFolder, context, report);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            return report;
        }

        private static void ExecuteOneAssetPerRowMode(
            ImportRequest request,
            string outputFolder,
            CellConversionContext context,
            ImportReport report)
        {
            Dictionary<string, FieldInfo> fieldLookup = BuildFieldLookup(request.TargetType);
            List<(int colIndex, string colName, FieldInfo field)> activeBindings = ResolveBindings(request.Sheet, request.Mappings, fieldLookup, report);

            if (activeBindings.Count == 0)
            {
                report.AddMessage(ImportMessageSeverity.Warning, "No enabled column-to-field mappings found.");
                return;
            }

            int idColIndex = request.Sheet.GetColumnIndex(request.IdColumnName);
            var generatedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int r = 0; r < request.Sheet.RowCount; r++)
            {
                string rawId = idColIndex >= 0
                    ? request.Sheet.GetCell(r, idColIndex)
                    : $"{request.TargetType.Name}_{r + 1:D3}";

                if (string.IsNullOrWhiteSpace(rawId))
                {
                    report.SkippedCount++;
                    report.AddMessage(ImportMessageSeverity.Warning, "Empty ID cell; row skipped.", r, request.IdColumnName);
                    continue;
                }

                string fileName = SanitizeFileName($"{request.AssetNamePrefix}{rawId}{request.AssetNameSuffix}");
                string assetPath = $"{outputFolder}/{fileName}.asset";

                if (!generatedPaths.Add(assetPath))
                {
                    report.SkippedCount++;
                    report.AddMessage(ImportMessageSeverity.Warning, $"Duplicate asset name '{fileName}'; row skipped.", r, request.IdColumnName, assetPath);
                    continue;
                }

                ScriptableObject instance = AssetDatabase.LoadAssetAtPath(assetPath, request.TargetType) as ScriptableObject;
                bool existed = instance != null;

                if (existed && !request.UpdateExisting)
                {
                    report.SkippedCount++;
                    report.AddMessage(ImportMessageSeverity.Info, $"Asset '{fileName}' already exists and UpdateExisting is disabled; skipped.", r, null, assetPath);
                    continue;
                }

                if (!existed)
                {
                    instance = ScriptableObject.CreateInstance(request.TargetType);
                    instance.name = fileName;
                    ApplyRowToObject(instance, request.Sheet, r, activeBindings, context, report, assetPath);
                    AssetDatabase.CreateAsset(instance, assetPath);
                    report.CreatedCount++;
                }
                else
                {
                    ApplyRowToObject(instance, request.Sheet, r, activeBindings, context, report, assetPath);
                    EditorUtility.SetDirty(instance);
                    report.UpdatedCount++;
                }
            }

            if (request.DeleteOrphans)
            {
                string[] existingGuids = AssetDatabase.FindAssets("t:ScriptableObject", new[] { outputFolder });
                foreach (string guid in existingGuids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!string.Equals(Path.GetDirectoryName(path)?.Replace('\\', '/'), outputFolder, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (generatedPaths.Contains(path))
                        continue;

                    var existingAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                    if (existingAsset == null || !request.TargetType.IsAssignableFrom(existingAsset.GetType()))
                        continue;

                    if (AssetDatabase.DeleteAsset(path))
                    {
                        report.DeletedCount++;
                        report.AddMessage(ImportMessageSeverity.Info, $"Deleted orphan asset '{Path.GetFileName(path)}'.", assetPath: path);
                    }
                }
            }
        }

        private static void ExecuteContainerMode(
            ImportRequest request,
            string outputFolder,
            CellConversionContext context,
            ImportReport report)
        {
            Dictionary<string, FieldInfo> containerFields = BuildFieldLookup(request.TargetType);
            if (!containerFields.TryGetValue(request.ContainerListFieldName, out FieldInfo listField))
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Container type '{request.TargetType.Name}' does not have a serializable list field named '{request.ContainerListFieldName}'.");
                return;
            }

            Type elementType = GetListOrArrayElementType(listField.FieldType);
            if (elementType == null)
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Field '{request.ContainerListFieldName}' on '{request.TargetType.Name}' must be a List<T> or T[].");
                return;
            }

            Dictionary<string, FieldInfo> elementFieldLookup = BuildFieldLookup(elementType);
            List<(int colIndex, string colName, FieldInfo field)> activeBindings = ResolveBindings(request.Sheet, request.Mappings, elementFieldLookup, report);

            string containerFileName = SanitizeFileName(string.IsNullOrWhiteSpace(request.ContainerAssetName) ? request.TargetType.Name : request.ContainerAssetName);
            string containerPath = $"{outputFolder}/{containerFileName}.asset";

            ScriptableObject container = AssetDatabase.LoadAssetAtPath(containerPath, request.TargetType) as ScriptableObject;
            bool existed = container != null;

            if (!existed)
            {
                container = ScriptableObject.CreateInstance(request.TargetType);
                container.name = containerFileName;
                AssetDatabase.CreateAsset(container, containerPath);
                report.CreatedCount++;
            }
            else
            {
                report.UpdatedCount++;
            }

            bool elementIsScriptableObject = typeof(ScriptableObject).IsAssignableFrom(elementType);
            if (elementIsScriptableObject)
            {
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(containerPath);
                foreach (UnityEngine.Object sub in subAssets)
                {
                    if (sub != null && sub != container && elementType.IsInstanceOfType(sub))
                        UnityEngine.Object.DestroyImmediate(sub, allowDestroyingAssets: true);
                }
            }

            var items = new List<object>(request.Sheet.RowCount);
            int idColIndex = request.Sheet.GetColumnIndex(request.IdColumnName);

            for (int r = 0; r < request.Sheet.RowCount; r++)
            {
                object rowObj = elementIsScriptableObject
                    ? ScriptableObject.CreateInstance(elementType)
                    : Activator.CreateInstance(elementType);

                if (rowObj is ScriptableObject subSo)
                {
                    string rowName = idColIndex >= 0 ? request.Sheet.GetCell(r, idColIndex) : $"{elementType.Name}_{r + 1:D3}";
                    subSo.name = string.IsNullOrWhiteSpace(rowName) ? $"{elementType.Name}_{r + 1:D3}" : SanitizeFileName(rowName);
                    AssetDatabase.AddObjectToAsset(subSo, container);
                }

                ApplyRowToObject(rowObj, request.Sheet, r, activeBindings, context, report, containerPath);
                items.Add(rowObj);
            }

            if (listField.FieldType.IsArray)
            {
                Array arr = Array.CreateInstance(elementType, items.Count);
                for (int i = 0; i < items.Count; i++)
                    arr.SetValue(items[i], i);
                listField.SetValue(container, arr);
            }
            else
            {
                IList list = (IList)Activator.CreateInstance(listField.FieldType);
                foreach (object item in items)
                    list.Add(item);
                listField.SetValue(container, list);
            }

            EditorUtility.SetDirty(container);
        }

        private static void ApplyRowToObject(
            object target,
            SpreadsheetSheet sheet,
            int rowIndex,
            List<(int colIndex, string colName, FieldInfo field)> bindings,
            CellConversionContext context,
            ImportReport report,
            string assetPath)
        {
            foreach ((int colIndex, string colName, FieldInfo field) in bindings)
            {
                string rawValue = sheet.GetCell(rowIndex, colIndex);
                if (ValueConverterRegistry.TryConvert(rawValue, field.FieldType, context, out object converted, out string error))
                {
                    field.SetValue(target, converted);
                }
                else
                {
                    report.AddMessage(ImportMessageSeverity.Warning, error, rowIndex, colName, assetPath);
                }
            }
        }

        private static Dictionary<string, FieldInfo> BuildFieldLookup(Type type)
        {
            var dict = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
            foreach (SerializableFieldDescriptor desc in FieldMappingUtility.GetSerializableFields(type))
                dict[desc.FieldName] = desc.Field;
            return dict;
        }

        private static List<(int colIndex, string colName, FieldInfo field)> ResolveBindings(
            SpreadsheetSheet sheet,
            List<ColumnFieldMapping> mappings,
            Dictionary<string, FieldInfo> fieldLookup,
            ImportReport report)
        {
            var result = new List<(int, string, FieldInfo)>();
            if (mappings == null)
                return result;

            foreach (ColumnFieldMapping mapping in mappings)
            {
                if (!mapping.Enabled || string.IsNullOrEmpty(mapping.TargetFieldName))
                    continue;

                int colIdx = sheet.GetColumnIndex(mapping.ColumnName);
                if (colIdx < 0)
                {
                    report.AddMessage(ImportMessageSeverity.Warning, $"Mapped column '{mapping.ColumnName}' not found in spreadsheet headers.");
                    continue;
                }

                if (!fieldLookup.TryGetValue(mapping.TargetFieldName, out FieldInfo field))
                {
                    report.AddMessage(ImportMessageSeverity.Warning, $"Mapped field '{mapping.TargetFieldName}' not found on target type.", columnName: mapping.ColumnName);
                    continue;
                }

                result.Add((colIdx, mapping.ColumnName, field));
            }

            return result;
        }

        /// <summary>
        /// Extracts the element <see cref="Type"/> of a 1D array (<c>T[]</c>) or <see cref="List{T}"/> field type.
        /// </summary>
        public static Type GetListOrArrayElementType(Type fieldType)
        {
            if (fieldType == null)
                return null;
            if (fieldType.IsArray && fieldType.GetArrayRank() == 1)
                return fieldType.GetElementType();
            if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>))
                return fieldType.GetGenericArguments()[0];
            return null;
        }

        /// <summary>
        /// Sanitizes a candidate asset filename by delegating to <see cref="ScriptableBatchNaming.SanitizeFileName(string)"/>.
        /// </summary>
        public static string SanitizeFileName(string name)
        {
            return ScriptableBatchNaming.SanitizeFileName(name);
        }

        /// <summary>
        /// Normalizes a Unity folder path to use forward slashes with no trailing slash, defaulting to <c>"Assets"</c> when blank.
        /// </summary>
        public static string NormalizeUnityFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return "Assets";
            return folder.Replace('\\', '/').TrimEnd('/');
        }

        /// <summary>
        /// Creates any missing folder segments along <paramref name="unityFolderPath"/> via <see cref="AssetDatabase.CreateFolder"/>.
        /// </summary>
        public static void EnsureFolderExists(string unityFolderPath)
        {
            string normalized = NormalizeUnityFolder(unityFolderPath);
            if (AssetDatabase.IsValidFolder(normalized))
                return;

            string[] segments = normalized.Split('/');
            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string next = $"{current}/{segments[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, segments[i]);
                current = next;
            }
        }
    }
}
