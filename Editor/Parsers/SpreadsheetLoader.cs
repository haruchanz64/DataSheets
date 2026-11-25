using System;
using System.Collections.Generic;
using System.IO;

namespace ScriptableDataToolkit.Editor.Parsers
{
    /// <summary>
    /// Unified entry point for loading <c>.csv</c>, <c>.tsv</c>, and <c>.xlsx</c> files into <see cref="SpreadsheetWorkbook"/> and <see cref="SpreadsheetSheet"/> instances.
    /// </summary>
    public static class SpreadsheetLoader
    {
        /// <summary>
        /// Checks whether <paramref name="filePath"/> has a supported spreadsheet extension (<c>.csv</c>, <c>.tsv</c>, or <c>.xlsx</c>).
        /// </summary>
        /// <param name="filePath">Asset or filesystem path to inspect.</param>
        /// <returns><c>true</c> if the file extension is supported; otherwise <c>false</c>.</returns>
        public static bool IsSupportedFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return false;

            string ext = Path.GetExtension(filePath);
            return string.Equals(ext, ".csv", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".tsv", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".xlsx", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns whether <paramref name="filePath"/> has the <c>.xlsx</c> extension.
        /// </summary>
        /// <param name="filePath">Asset or filesystem path to inspect.</param>
        /// <returns><c>true</c> for <c>.xlsx</c> paths; otherwise <c>false</c>.</returns>
        public static bool IsXlsx(string filePath)
        {
            return !string.IsNullOrEmpty(filePath) &&
                   string.Equals(Path.GetExtension(filePath), ".xlsx", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Lists worksheet names in an <c>.xlsx</c> workbook, or returns a single-element list containing the filename stem for CSV/TSV files.
        /// </summary>
        /// <param name="filePath">Full path to the spreadsheet file on disk.</param>
        /// <returns>Ordered list of worksheet names available in the file.</returns>
        public static List<string> GetSheetNames(string filePath)
        {
            if (IsXlsx(filePath))
                return XlsxParser.GetSheetNames(filePath);

            return new List<string> { Path.GetFileNameWithoutExtension(filePath) };
        }

        /// <summary>
        /// Loads all worksheets from a <c>.csv</c>, <c>.tsv</c>, or <c>.xlsx</c> file into a <see cref="SpreadsheetWorkbook"/>.
        /// Forces tab delimiting for <c>.tsv</c> files regardless of <see cref="SpreadsheetParseOptions.AutoDetectDelimiter"/>.
        /// </summary>
        /// <param name="filePath">Full path to the spreadsheet file on disk.</param>
        /// <param name="options">Optional parsing options; uses defaults when <c>null</c>.</param>
        /// <returns>Parsed workbook containing one sheet for CSV/TSV or all worksheets for XLSX.</returns>
        public static SpreadsheetWorkbook LoadWorkbook(string filePath, SpreadsheetParseOptions options = null)
        {
            if (IsXlsx(filePath))
                return XlsxParser.ParseWorkbook(filePath, options);

            SpreadsheetParseOptions effective = options?.Clone() ?? new SpreadsheetParseOptions();
            if (string.Equals(Path.GetExtension(filePath), ".tsv", StringComparison.OrdinalIgnoreCase))
            {
                effective.AutoDetectDelimiter = false;
                effective.Delimiter = '\t';
            }

            SpreadsheetSheet sheet = CsvParser.ParseFile(filePath, effective);
            var sheets = new Dictionary<string, SpreadsheetSheet>(StringComparer.OrdinalIgnoreCase)
            {
                [sheet.Name] = sheet
            };
            return new SpreadsheetWorkbook(filePath, new[] { sheet.Name }, sheets);
        }

        /// <summary>
        /// Loads a single worksheet from a <c>.csv</c>, <c>.tsv</c>, or <c>.xlsx</c> file.
        /// Forces tab delimiting for <c>.tsv</c> files and falls back to the first worksheet when <paramref name="sheetName"/> is <c>null</c> or not found.
        /// </summary>
        /// <param name="filePath">Full path to the spreadsheet file on disk.</param>
        /// <param name="sheetName">Worksheet name for <c>.xlsx</c> files (ignored for CSV/TSV); <c>null</c> loads the first sheet.</param>
        /// <param name="options">Optional parsing options; uses defaults when <c>null</c>.</param>
        /// <returns>Parsed <see cref="SpreadsheetSheet"/>.</returns>
        public static SpreadsheetSheet LoadSheet(string filePath, string sheetName = null, SpreadsheetParseOptions options = null)
        {
            if (IsXlsx(filePath))
                return XlsxParser.ParseSheet(filePath, sheetName, options);

            SpreadsheetParseOptions effective = options?.Clone() ?? new SpreadsheetParseOptions();
            if (string.Equals(Path.GetExtension(filePath), ".tsv", StringComparison.OrdinalIgnoreCase))
            {
                effective.AutoDetectDelimiter = false;
                effective.Delimiter = '\t';
            }

            return CsvParser.ParseFile(filePath, effective);
        }
    }
}
