using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ScriptableDataToolkit.Editor.Batch;
using ScriptableDataToolkit.Editor.Generation;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Editor.Export
{
    /// <summary>
    /// Configurable options controlling RFC 4180 CSV export from <see cref="ScriptableObject"/> assets.
    /// </summary>
    [Serializable]
    public sealed class CsvExportOptions
    {
        /// <summary>CSV field separator character. Defaults to <c>','</c>.</summary>
        public char Delimiter = ',';

        /// <summary>Separator character used when joining 1D arrays, <see cref="List{T}"/> values, and <see cref="FlagsAttribute"/> enums. Defaults to <c>'|'</c>.</summary>
        public char ListSeparator = '|';

        /// <summary>When <c>true</c>, writes the column header row as the first line. Defaults to <c>true</c>.</summary>
        public bool IncludeHeaderRow = true;

        /// <summary>When <c>true</c>, prefers <see cref="Attributes.SpreadsheetColumnAttribute.ColumnName"/> over the raw C# field name for column headers. Defaults to <c>true</c>.</summary>
        public bool UseExplicitColumnNames = true;

        /// <summary>When <c>true</c>, places fields decorated with <see cref="Attributes.SpreadsheetIdAttribute"/> ahead of other columns. Defaults to <c>true</c>.</summary>
        public bool PutIdColumnFirst = true;

        /// <summary>When <c>true</c>, prepends an <c>AssetName</c> column containing each asset's Unity object name. Defaults to <c>false</c>.</summary>
        public bool IncludeAssetNameColumn = false;

        /// <summary>Culture used when formatting numeric, vector, color, and date values. Defaults to <see cref="CultureInfo.InvariantCulture"/>.</summary>
        public CultureInfo Culture = CultureInfo.InvariantCulture;
    }

    /// <summary>
    /// Exports <see cref="ScriptableObject"/> assets to RFC 4180 CSV respecting <see cref="Attributes.SpreadsheetColumnAttribute"/>,
    /// <see cref="Attributes.SpreadsheetIdAttribute"/>, and <see cref="Attributes.SpreadsheetIgnoreAttribute"/> so exported files can be
    /// re-imported non-destructively via <see cref="ScriptableObjectGenerator"/>.
    /// </summary>
    public static class ScriptableCsvExporter
    {
        /// <summary>
        /// Exports a list of <see cref="ScriptableObject"/> instances (inferring the schema from the first non-null asset) to an RFC 4180 CSV string.
        /// </summary>
        /// <param name="assets">Assets to export.</param>
        /// <param name="options">Optional export settings; uses defaults when <c>null</c>.</param>
        /// <returns>CSV text, or <see cref="string.Empty"/> if <paramref name="assets"/> contains no valid instances.</returns>
        public static string ExportToCsvString(IReadOnlyList<ScriptableObject> assets, CsvExportOptions options = null)
        {
            if (assets == null || assets.Count == 0)
                return string.Empty;

            Type inferredType = null;
            for (int i = 0; i < assets.Count; i++)
            {
                if (assets[i] != null)
                {
                    inferredType = assets[i].GetType();
                    break;
                }
            }

            if (inferredType == null)
                return string.Empty;

            return ExportToCsvString(inferredType, assets, options);
        }

        /// <summary>
        /// Exports a list of <see cref="ScriptableObject"/> instances matching <paramref name="targetType"/> to an RFC 4180 CSV string.
        /// </summary>
        /// <param name="targetType">Schema type whose serializable fields define the exported columns.</param>
        /// <param name="assets">Assets to serialize as CSV rows.</param>
        /// <param name="options">Optional export settings; uses defaults when <c>null</c>.</param>
        /// <returns>CSV text, or <see cref="string.Empty"/> when <paramref name="targetType"/> is <c>null</c> or has no exportable fields.</returns>
        public static string ExportToCsvString(Type targetType, IReadOnlyList<ScriptableObject> assets, CsvExportOptions options = null)
        {
            if (targetType == null)
                return string.Empty;

            options ??= new CsvExportOptions();
            List<SerializableFieldDescriptor> fields = GetOrderedExportFields(targetType, options);
            if (fields.Count == 0 && !options.IncludeAssetNameColumn)
                return string.Empty;

            var sb = new StringBuilder();
            char delimiter = options.Delimiter;

            if (options.IncludeHeaderRow)
            {
                bool firstCol = true;
                if (options.IncludeAssetNameColumn)
                {
                    sb.Append(EscapeCsvField("AssetName", delimiter));
                    firstCol = false;
                }

                for (int c = 0; c < fields.Count; c++)
                {
                    if (!firstCol)
                        sb.Append(delimiter);
                    firstCol = false;

                    string header = options.UseExplicitColumnNames && !string.IsNullOrEmpty(fields[c].ExplicitColumnName)
                        ? fields[c].ExplicitColumnName
                        : fields[c].FieldName;
                    sb.Append(EscapeCsvField(header, delimiter));
                }

                sb.Append('\n');
            }

            if (assets != null)
            {
                for (int r = 0; r < assets.Count; r++)
                {
                    ScriptableObject asset = assets[r];
                    if (asset == null || !targetType.IsAssignableFrom(asset.GetType()))
                        continue;

                    bool firstCol = true;
                    if (options.IncludeAssetNameColumn)
                    {
                        sb.Append(EscapeCsvField(asset.name ?? string.Empty, delimiter));
                        firstCol = false;
                    }

                    for (int c = 0; c < fields.Count; c++)
                    {
                        if (!firstCol)
                            sb.Append(delimiter);
                        firstCol = false;

                        object rawValue = fields[c].Field.GetValue(asset);
                        string formatted = FormatCellValue(rawValue, fields[c].FieldType, options);
                        sb.Append(EscapeCsvField(formatted, delimiter));
                    }

                    sb.Append('\n');
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Writes <paramref name="assets"/> to a UTF-8 (without BOM) CSV file at <paramref name="filePath"/>.
        /// </summary>
        /// <param name="assets">Assets to export.</param>
        /// <param name="filePath">Destination filesystem path.</param>
        /// <param name="options">Optional export settings.</param>
        /// <returns>Number of asset rows written.</returns>
        public static int ExportToCsvFile(IReadOnlyList<ScriptableObject> assets, string filePath, CsvExportOptions options = null)
        {
            if (assets == null || assets.Count == 0 || string.IsNullOrWhiteSpace(filePath))
                return 0;

            Type inferredType = null;
            for (int i = 0; i < assets.Count; i++)
            {
                if (assets[i] != null)
                {
                    inferredType = assets[i].GetType();
                    break;
                }
            }

            return inferredType != null ? ExportToCsvFile(inferredType, assets, filePath, options) : 0;
        }

        /// <summary>
        /// Writes matching <paramref name="assets"/> of <paramref name="targetType"/> to a UTF-8 (without BOM) CSV file at <paramref name="filePath"/>.
        /// </summary>
        /// <param name="targetType">Schema type defining the CSV columns.</param>
        /// <param name="assets">Assets to export.</param>
        /// <param name="filePath">Destination filesystem path.</param>
        /// <param name="options">Optional export settings.</param>
        /// <returns>Number of asset rows written.</returns>
        public static int ExportToCsvFile(Type targetType, IReadOnlyList<ScriptableObject> assets, string filePath, CsvExportOptions options = null)
        {
            if (targetType == null || assets == null || string.IsNullOrWhiteSpace(filePath))
                return 0;

            int exportedRows = 0;
            for (int i = 0; i < assets.Count; i++)
            {
                if (assets[i] != null && targetType.IsAssignableFrom(assets[i].GetType()))
                    exportedRows++;
            }

            string csv = ExportToCsvString(targetType, assets, options);
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(filePath, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return exportedRows;
        }

        /// <summary>
        /// Loads all <see cref="ScriptableObject"/> assets of <paramref name="targetType"/> from <paramref name="sourceFolder"/> and exports them to a CSV file.
        /// </summary>
        /// <param name="targetType">Target <see cref="ScriptableObject"/> type to export.</param>
        /// <param name="sourceFolder">Project-relative Unity folder path inside <c>Assets</c>.</param>
        /// <param name="filePath">Destination CSV file path on disk.</param>
        /// <param name="includeSubfolders">Whether to include nested subdirectories.</param>
        /// <param name="options">Optional CSV export settings.</param>
        /// <returns>Number of exported asset rows.</returns>
        public static int ExportFolderToCsvFile(
            Type targetType,
            string sourceFolder,
            string filePath,
            bool includeSubfolders = true,
            CsvExportOptions options = null)
        {
            List<ScriptableWrapper> wrappers = ScriptableBatchOperations.LoadExistingAssets(targetType, sourceFolder, includeSubfolders);
            try
            {
                var assets = new List<ScriptableObject>(wrappers.Count);
                for (int i = 0; i < wrappers.Count; i++)
                {
                    if (wrappers[i]?.Instance != null)
                        assets.Add(wrappers[i].Instance);
                }

                return ExportToCsvFile(targetType, assets, filePath, options);
            }
            finally
            {
                for (int i = 0; i < wrappers.Count; i++)
                    wrappers[i]?.Dispose(destroyUnpersistedInstance: false);
            }
        }

        /// <summary>
        /// Formats a single field value into a round-trip compatible cell string understood by <see cref="Conversion.ValueConverterRegistry"/>.
        /// </summary>
        /// <param name="value">Field value retrieved via reflection.</param>
        /// <param name="fieldType">Declared CLR field type.</param>
        /// <param name="options">Optional export settings.</param>
        /// <returns>Formatted unescaped cell text.</returns>
        public static string FormatCellValue(object value, Type fieldType, CsvExportOptions options = null)
        {
            options ??= new CsvExportOptions();
            CultureInfo culture = options.Culture ?? CultureInfo.InvariantCulture;

            if (value == null)
                return string.Empty;

            Type effectiveType = Nullable.GetUnderlyingType(fieldType) ?? fieldType ?? value.GetType();

            if (effectiveType == typeof(string))
                return value as string ?? string.Empty;

            if (typeof(UnityEngine.Object).IsAssignableFrom(effectiveType))
            {
                var unityObj = value as UnityEngine.Object;
                if (unityObj == null)
                    return string.Empty;

                string assetPath = AssetDatabase.GetAssetPath(unityObj);
                return !string.IsNullOrEmpty(assetPath) ? assetPath : unityObj.name;
            }

            if (effectiveType.IsArray && effectiveType.GetArrayRank() == 1)
            {
                return FormatCollection((IEnumerable)value, effectiveType.GetElementType(), options);
            }

            if (effectiveType.IsGenericType && effectiveType.GetGenericTypeDefinition() == typeof(List<>))
            {
                return FormatCollection((IEnumerable)value, effectiveType.GetGenericArguments()[0], options);
            }

            if (effectiveType.IsEnum)
            {
                string rawEnum = value.ToString();
                if (effectiveType.GetCustomAttribute<FlagsAttribute>() != null && rawEnum.IndexOf(',') >= 0)
                {
                    string[] parts = rawEnum.Split(',');
                    for (int i = 0; i < parts.Length; i++)
                        parts[i] = parts[i].Trim();
                    return string.Join(options.ListSeparator.ToString(), parts);
                }
                return rawEnum;
            }

            if (effectiveType == typeof(bool))
                return (bool)value ? "true" : "false";

            if (effectiveType == typeof(float))
                return ((float)value).ToString("G", culture);

            if (effectiveType == typeof(double))
                return ((double)value).ToString("G", culture);

            if (effectiveType == typeof(decimal))
                return ((decimal)value).ToString("G", culture);

            if (effectiveType == typeof(DateTime))
            {
                var dt = (DateTime)value;
                return dt.TimeOfDay == TimeSpan.Zero
                    ? dt.ToString("yyyy-MM-dd", culture)
                    : dt.ToString("yyyy-MM-dd HH:mm:ss", culture);
            }

            if (effectiveType == typeof(Guid))
                return ((Guid)value).ToString("D");

            if (effectiveType == typeof(Vector2))
            {
                var v = (Vector2)value;
                return $"{v.x.ToString("G", culture)},{v.y.ToString("G", culture)}";
            }

            if (effectiveType == typeof(Vector3))
            {
                var v = (Vector3)value;
                return $"{v.x.ToString("G", culture)},{v.y.ToString("G", culture)},{v.z.ToString("G", culture)}";
            }

            if (effectiveType == typeof(Vector4))
            {
                var v = (Vector4)value;
                return $"{v.x.ToString("G", culture)},{v.y.ToString("G", culture)},{v.z.ToString("G", culture)},{v.w.ToString("G", culture)}";
            }

            if (effectiveType == typeof(Vector2Int))
            {
                var v = (Vector2Int)value;
                return $"{v.x.ToString(culture)},{v.y.ToString(culture)}";
            }

            if (effectiveType == typeof(Vector3Int))
            {
                var v = (Vector3Int)value;
                return $"{v.x.ToString(culture)},{v.y.ToString(culture)},{v.z.ToString(culture)}";
            }

            if (effectiveType == typeof(Color))
            {
                return FormatColor((Color)value, culture);
            }

            if (effectiveType == typeof(Color32))
            {
                var c32 = (Color32)value;
                return c32.a == 255
                    ? $"#{c32.r:X2}{c32.g:X2}{c32.b:X2}"
                    : $"#{c32.r:X2}{c32.g:X2}{c32.b:X2}{c32.a:X2}";
            }

            if (value is IFormattable formattable)
                return formattable.ToString(null, culture);

            return value.ToString() ?? string.Empty;
        }

        /// <summary>
        /// Escapes a single CSV field according to RFC 4180, wrapping in double quotes and doubling embedded quotes when required.
        /// </summary>
        /// <param name="value">Raw field string.</param>
        /// <param name="delimiter">Active CSV column delimiter.</param>
        /// <returns>RFC 4180 compliant field string.</returns>
        public static string EscapeCsvField(string value, char delimiter = ',')
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            bool needsQuotes = value.IndexOf(delimiter) >= 0 ||
                               value.IndexOf('"') >= 0 ||
                               value.IndexOf('\n') >= 0 ||
                               value.IndexOf('\r') >= 0;

            if (!needsQuotes)
                return value;

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string FormatCollection(IEnumerable items, Type elementType, CsvExportOptions options)
        {
            if (items == null)
                return string.Empty;

            var parts = new List<string>();
            foreach (object item in items)
            {
                parts.Add(FormatCellValue(item, elementType, options));
            }
            return string.Join(options.ListSeparator.ToString(), parts);
        }

        private static string FormatColor(Color c, CultureInfo culture)
        {
            bool isHdr = c.r < 0f || c.g < 0f || c.b < 0f || c.a < 0f ||
                         c.r > 1f || c.g > 1f || c.b > 1f || c.a > 1f;
            if (isHdr)
            {
                return $"{c.r.ToString("G", culture)},{c.g.ToString("G", culture)},{c.b.ToString("G", culture)},{c.a.ToString("G", culture)}";
            }

            return Mathf.Approximately(c.a, 1f)
                ? "#" + ColorUtility.ToHtmlStringRGB(c)
                : "#" + ColorUtility.ToHtmlStringRGBA(c);
        }

        private static List<SerializableFieldDescriptor> GetOrderedExportFields(Type targetType, CsvExportOptions options)
        {
            List<SerializableFieldDescriptor> allFields = FieldMappingUtility.GetSerializableFields(targetType);
            if (!options.PutIdColumnFirst || allFields.Count <= 1)
                return allFields;

            var ordered = new List<SerializableFieldDescriptor>(allFields.Count);
            for (int i = 0; i < allFields.Count; i++)
            {
                if (allFields[i].IsIdField)
                    ordered.Add(allFields[i]);
            }
            for (int i = 0; i < allFields.Count; i++)
            {
                if (!allFields[i].IsIdField)
                    ordered.Add(allFields[i]);
            }
            return ordered;
        }
    }
}
