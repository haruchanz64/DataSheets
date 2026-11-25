using System;
using System.Globalization;

namespace ScriptableDataToolkit.Editor.Conversion
{
    /// <summary>
    /// Shared settings passed into built-in and custom cell value converters during import.
    /// </summary>
    public sealed class CellConversionContext
    {
        /// <summary>
        /// Delimiter character used to split array, list, and flags-enum cell values. Defaults to <c>'|'</c>.
        /// </summary>
        public char ListSeparator { get; set; } = '|';

        /// <summary>
        /// Optional Unity project folders (e.g., <c>Assets/Art</c>) restricting <c>AssetDatabase.FindAssets</c> lookups for object references.
        /// </summary>
        public string[] AssetSearchFolders { get; set; }

        /// <summary>
        /// Culture used when parsing numeric, vector, color, and date values. Defaults to <see cref="CultureInfo.InvariantCulture"/>.
        /// </summary>
        public CultureInfo Culture { get; set; } = CultureInfo.InvariantCulture;
    }

    /// <summary>
    /// Implement this interface in any Editor assembly to register a custom
    /// spreadsheet-cell-to-C#-type converter. Discovered automatically via UnityEditor.TypeCache.
    /// </summary>
    public interface ICellValueConverter
    {
        /// <summary>
        /// Returns whether this converter handles values targeting <paramref name="targetType"/>.
        /// </summary>
        /// <param name="targetType">Field or element type requested by the importer.</param>
        /// <returns><c>true</c> if this converter should handle <paramref name="targetType"/>; otherwise <c>false</c>.</returns>
        bool CanConvert(Type targetType);

        /// <summary>
        /// Attempts to parse a raw spreadsheet cell string into an instance of <paramref name="targetType"/>.
        /// </summary>
        /// <param name="rawValue">Raw cell text from the spreadsheet (may be empty or <c>null</c>).</param>
        /// <param name="targetType">Target CLR type to produce.</param>
        /// <param name="context">Active conversion settings such as list separator, asset search folders, and culture.</param>
        /// <param name="result">Converted value on success, or <c>null</c> / default on failure.</param>
        /// <param name="error">Human-readable failure message when conversion returns <c>false</c>; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> when conversion succeeded; otherwise <c>false</c>.</returns>
        bool TryConvert(string rawValue, Type targetType, CellConversionContext context, out object result, out string error);
    }
}
