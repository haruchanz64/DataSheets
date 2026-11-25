using System;
using System.Collections.Generic;
using System.IO;
using ScriptableDataToolkit.Editor.Generation;
using ScriptableDataToolkit.Editor.Parsers;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Editor.Profiles
{
    /// <summary>
    /// Reusable <see cref="ScriptableObject"/> asset storing a complete spreadsheet import configuration (source file, parse options, target type, output mode, and column mappings).
    /// </summary>
    [CreateAssetMenu(fileName = "SpreadsheetImportProfile", menuName = "ScriptableDataToolkit/Spreadsheet Import Profile")]
    public sealed class SpreadsheetImportProfile : ScriptableObject
    {
        /// <summary>
        /// Optional Unity project asset reference to the source spreadsheet; takes precedence over <see cref="sourceFilePath"/> when assigned.
        /// </summary>
        [Header("Source")]
        public UnityEngine.Object sourceAsset;

        /// <summary>
        /// Project-relative or absolute path to the source <c>.csv</c>, <c>.tsv</c>, or <c>.xlsx</c> file.
        /// </summary>
        public string sourceFilePath;

        /// <summary>
        /// Worksheet name to load from an <c>.xlsx</c> workbook; empty loads the first worksheet.
        /// </summary>
        public string sheetName;

        /// <summary>
        /// Delimiter, header row, type-hint row, trimming, and comment filtering options.
        /// </summary>
        public SpreadsheetParseOptions parseOptions = new SpreadsheetParseOptions();

        /// <summary>
        /// Assembly-qualified name (or full name) of the target <see cref="ScriptableObject"/> class.
        /// </summary>
        [Header("Target")]
        public string targetTypeAssemblyQualifiedName;

        /// <summary>
        /// Determines whether each row creates a separate asset or populates a list/array field on a single container asset.
        /// </summary>
        public ImportOutputMode outputMode = ImportOutputMode.OneAssetPerRow;

        /// <summary>
        /// Destination Unity project folder (under <c>Assets/</c>) for generated assets.
        /// </summary>
        public string outputFolder = "Assets/GeneratedScriptableObjects";

        /// <summary>
        /// Header name of the column supplying each generated asset's filename; auto-guessed when empty.
        /// </summary>
        public string idColumnName;

        /// <summary>
        /// Optional prefix prepended to generated asset filenames in <see cref="ImportOutputMode.OneAssetPerRow"/> mode.
        /// </summary>
        public string assetNamePrefix = string.Empty;

        /// <summary>
        /// Optional suffix appended to generated asset filenames in <see cref="ImportOutputMode.OneAssetPerRow"/> mode.
        /// </summary>
        public string assetNameSuffix = string.Empty;

        /// <summary>
        /// Filename (without extension) of the container asset in <see cref="ImportOutputMode.SingleContainerAsset"/> mode.
        /// </summary>
        public string containerAssetName = "Database";

        /// <summary>
        /// Serializable <c>List&lt;T&gt;</c> or <c>T[]</c> field name on the container <see cref="ScriptableObject"/> populated in <see cref="ImportOutputMode.SingleContainerAsset"/> mode.
        /// </summary>
        public string containerListFieldName = "items";

        /// <summary>
        /// When <c>true</c>, updates existing assets in place to preserve their Unity GUIDs and references.
        /// </summary>
        [Header("Options")]
        public bool updateExisting = true;

        /// <summary>
        /// When <c>true</c> in <see cref="ImportOutputMode.OneAssetPerRow"/> mode, deletes assets of the target type in <see cref="outputFolder"/> that were not present in the latest import.
        /// </summary>
        public bool deleteOrphans = false;

        /// <summary>
        /// When <c>true</c>, <see cref="SpreadsheetAutoReimporter"/> runs this profile automatically whenever the tracked spreadsheet asset inside <c>Assets/</c> is reimported.
        /// </summary>
        public bool autoReimportOnChange = false;

        /// <summary>
        /// Single-character separator string used to split array, list, and flags-enum cell values. Defaults to <c>"|"</c>.
        /// </summary>
        public string listSeparator = "|";

        /// <summary>
        /// Optional project folders restricting <see cref="AssetDatabase.FindAssets(string, string[])"/> searches when resolving <see cref="UnityEngine.Object"/> references by name.
        /// </summary>
        public string[] assetSearchFolders = Array.Empty<string>();

        /// <summary>
        /// Saved column-to-field mappings; if empty during execution, columns are auto-mapped via <see cref="FieldMappingUtility.AutoMapColumns"/>.
        /// </summary>
        [Header("Column Mappings")]
        public List<ColumnFieldMapping> mappings = new List<ColumnFieldMapping>();

        /// <summary>
        /// Resolves the full filesystem path of the source spreadsheet from <see cref="sourceAsset"/> first, falling back to <see cref="sourceFilePath"/>.
        /// </summary>
        /// <returns>Absolute filesystem path, or <see cref="string.Empty"/> if unconfigured.</returns>
        public string ResolveSourcePath()
        {
            if (sourceAsset != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(sourceAsset);
                if (!string.IsNullOrEmpty(assetPath))
                    return Path.GetFullPath(assetPath);
            }

            if (string.IsNullOrWhiteSpace(sourceFilePath))
                return string.Empty;

            if (Path.IsPathRooted(sourceFilePath))
                return sourceFilePath;

            return Path.GetFullPath(sourceFilePath);
        }

        /// <summary>
        /// Resolves <see cref="targetTypeAssemblyQualifiedName"/> via <see cref="Type.GetType(string)"/> with a fallback scan across discovered <see cref="ScriptableObject"/> types by <see cref="Type.FullName"/>.
        /// </summary>
        /// <returns>Resolved <see cref="Type"/>, or <c>null</c> if the class cannot be found.</returns>
        public Type ResolveTargetType()
        {
            if (string.IsNullOrWhiteSpace(targetTypeAssemblyQualifiedName))
                return null;

            Type type = Type.GetType(targetTypeAssemblyQualifiedName);
            if (type != null)
                return type;

            foreach (Type candidate in FieldMappingUtility.GetAllScriptableObjectTypes())
            {
                if (string.Equals(candidate.FullName, targetTypeAssemblyQualifiedName, StringComparison.Ordinal) ||
                    string.Equals(candidate.AssemblyQualifiedName, targetTypeAssemblyQualifiedName, StringComparison.Ordinal))
                    return candidate;
            }

            return null;
        }

        /// <summary>
        /// Parses the configured spreadsheet and executes <see cref="ScriptableObjectGenerator.Execute"/> using this profile's settings.
        /// </summary>
        /// <returns>An <see cref="ImportReport"/> detailing created, updated, skipped, and deleted assets plus any warnings or errors.</returns>
        public ImportReport ExecuteImport()
        {
            var report = new ImportReport();
            string fullPath = ResolveSourcePath();
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Source spreadsheet not found: '{fullPath}'.");
                return report;
            }

            Type targetType = ResolveTargetType();
            if (targetType == null)
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Target ScriptableObject type could not be resolved: '{targetTypeAssemblyQualifiedName}'.");
                return report;
            }

            SpreadsheetSheet sheet;
            try
            {
                sheet = SpreadsheetLoader.LoadSheet(fullPath, sheetName, parseOptions);
            }
            catch (Exception ex)
            {
                report.AddMessage(ImportMessageSeverity.Error, $"Failed to parse spreadsheet: {ex.Message}");
                return report;
            }

            List<ColumnFieldMapping> effectiveMappings = mappings != null && mappings.Count > 0
                ? mappings
                : FieldMappingUtility.AutoMapColumns(sheet.Headers, targetType);

            char separator = !string.IsNullOrEmpty(listSeparator) ? listSeparator[0] : '|';

            var request = new ImportRequest
            {
                Sheet = sheet,
                TargetType = targetType,
                OutputFolder = outputFolder,
                Mappings = effectiveMappings,
                IdColumnName = string.IsNullOrEmpty(idColumnName)
                    ? FieldMappingUtility.GuessIdColumn(sheet.Headers, targetType)
                    : idColumnName,
                AssetNamePrefix = assetNamePrefix,
                AssetNameSuffix = assetNameSuffix,
                OutputMode = outputMode,
                ContainerAssetName = containerAssetName,
                ContainerListFieldName = containerListFieldName,
                UpdateExisting = updateExisting,
                DeleteOrphans = deleteOrphans,
                ListSeparator = separator,
                AssetSearchFolders = assetSearchFolders
            };

            return ScriptableObjectGenerator.Execute(request);
        }

        /// <summary>
        /// Finds and loads every <see cref="SpreadsheetImportProfile"/> asset in the Unity project.
        /// </summary>
        /// <returns>List of all loaded import profiles.</returns>
        public static List<SpreadsheetImportProfile> FindAllProfiles()
        {
            var profiles = new List<SpreadsheetImportProfile>();
            string[] guids = AssetDatabase.FindAssets($"t:{nameof(SpreadsheetImportProfile)}");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var profile = AssetDatabase.LoadAssetAtPath<SpreadsheetImportProfile>(path);
                if (profile != null)
                    profiles.Add(profile);
            }
            return profiles;
        }
    }
}
