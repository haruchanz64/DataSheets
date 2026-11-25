using System;
using System.Collections.Generic;

namespace ScriptableDataToolkit.Editor.Parsers
{
    /// <summary>
    /// Configurable options controlling delimiter detection, header/type-hint row selection, trimming, and comment filtering.
    /// </summary>
    [Serializable]
    public sealed class SpreadsheetParseOptions
    {
        /// <summary>
        /// When <c>true</c>, <see cref="CsvParser"/> inspects the first five lines to pick between comma, semicolon, and tab delimiters.
        /// </summary>
        public bool AutoDetectDelimiter = true;

        /// <summary>
        /// Explicit CSV field delimiter used when <see cref="AutoDetectDelimiter"/> is <c>false</c>, or as the fallback when auto-detection finds no matches.
        /// </summary>
        public char Delimiter = ',';

        /// <summary>
        /// Zero-based row index containing column header names.
        /// </summary>
        public int HeaderRowIndex = 0;

        /// <summary>
        /// Optional zero-based row index containing explicit C# type hints for code generation. Set to <c>-1</c> when no type-hint row is present.
        /// </summary>
        public int TypeHintRowIndex = -1;

        /// <summary>
        /// When <c>true</c>, trims leading and trailing whitespace from headers, type hints, and cell values.
        /// </summary>
        public bool TrimWhitespace = true;

        /// <summary>
        /// When <c>true</c>, omits data rows where every cell is empty after optional trimming.
        /// </summary>
        public bool SkipEmptyRows = true;

        /// <summary>
        /// Prefix marking comment rows to skip when present at the start of the first cell. Set to empty to disable comment filtering.
        /// </summary>
        public string CommentPrefix = "#";

        /// <summary>
        /// Creates a shallow copy of these parse options so callers can modify per-load overrides without mutating saved profiles.
        /// </summary>
        /// <returns>New <see cref="SpreadsheetParseOptions"/> instance with identical field values.</returns>
        public SpreadsheetParseOptions Clone()
        {
            return new SpreadsheetParseOptions
            {
                AutoDetectDelimiter = AutoDetectDelimiter,
                Delimiter = Delimiter,
                HeaderRowIndex = HeaderRowIndex,
                TypeHintRowIndex = TypeHintRowIndex,
                TrimWhitespace = TrimWhitespace,
                SkipEmptyRows = SkipEmptyRows,
                CommentPrefix = CommentPrefix
            };
        }
    }

    /// <summary>
    /// Normalized in-memory representation of a single worksheet with unique column headers, optional type hints, and uniform-width data rows.
    /// </summary>
    public sealed class SpreadsheetSheet
    {
        /// <summary>
        /// Gets the worksheet name (or filename stem for CSV/TSV files).
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the normalized, deduplicated column header names.
        /// </summary>
        public IReadOnlyList<string> Headers { get; }

        /// <summary>
        /// Gets optional per-column type hints parsed from <see cref="SpreadsheetParseOptions.TypeHintRowIndex"/>, or an empty list if unused.
        /// </summary>
        public IReadOnlyList<string> TypeHints { get; }

        /// <summary>
        /// Gets the parsed data rows following the header and optional type-hint rows.
        /// </summary>
        public IReadOnlyList<string[]> Rows { get; }

        /// <summary>
        /// Gets the number of columns in <see cref="Headers"/>.
        /// </summary>
        public int ColumnCount => Headers.Count;

        /// <summary>
        /// Gets the number of data rows in <see cref="Rows"/>.
        /// </summary>
        public int RowCount => Rows.Count;

        /// <summary>
        /// Initializes a normalized worksheet snapshot.
        /// </summary>
        /// <param name="name">Worksheet name; defaults to an empty string when <c>null</c>.</param>
        /// <param name="headers">Column header names; defaults to empty when <c>null</c>.</param>
        /// <param name="typeHints">Optional per-column type hints; defaults to empty when <c>null</c>.</param>
        /// <param name="rows">Data row arrays; defaults to empty when <c>null</c>.</param>
        public SpreadsheetSheet(
            string name,
            IReadOnlyList<string> headers,
            IReadOnlyList<string> typeHints,
            IReadOnlyList<string[]> rows)
        {
            Name = name ?? string.Empty;
            Headers = headers ?? Array.Empty<string>();
            TypeHints = typeHints ?? Array.Empty<string>();
            Rows = rows ?? Array.Empty<string[]>();
        }

        /// <summary>
        /// Finds the zero-based index of a column by case-insensitive header name.
        /// </summary>
        /// <param name="headerName">Header name to look up.</param>
        /// <returns>Zero-based column index, or <c>-1</c> if not found.</returns>
        public int GetColumnIndex(string headerName)
        {
            if (string.IsNullOrEmpty(headerName))
                return -1;

            for (int i = 0; i < Headers.Count; i++)
            {
                if (string.Equals(Headers[i], headerName, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// Safely retrieves the cell text at the given zero-based row and column indices.
        /// </summary>
        /// <param name="rowIndex">Zero-based data row index.</param>
        /// <param name="columnIndex">Zero-based column index.</param>
        /// <returns>Cell text, or <see cref="string.Empty"/> when either index is out of range or the cell is <c>null</c>.</returns>
        public string GetCell(int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= Rows.Count)
                return string.Empty;

            string[] row = Rows[rowIndex];
            if (columnIndex < 0 || columnIndex >= row.Length)
                return string.Empty;

            return row[columnIndex] ?? string.Empty;
        }
    }

    /// <summary>
    /// Collection of one or more parsed <see cref="SpreadsheetSheet"/> instances loaded from a single spreadsheet file.
    /// </summary>
    public sealed class SpreadsheetWorkbook
    {
        /// <summary>
        /// Gets the source file path from which this workbook was loaded.
        /// </summary>
        public string FilePath { get; }

        /// <summary>
        /// Gets the ordered worksheet names as declared in the workbook.
        /// </summary>
        public IReadOnlyList<string> SheetNames { get; }

        /// <summary>
        /// Gets the worksheets keyed by worksheet name.
        /// </summary>
        public IReadOnlyDictionary<string, SpreadsheetSheet> Sheets { get; }

        /// <summary>
        /// Initializes a workbook container.
        /// </summary>
        /// <param name="filePath">Source spreadsheet file path.</param>
        /// <param name="sheetNames">Ordered list of worksheet names.</param>
        /// <param name="sheets">Lookup dictionary mapping worksheet names to parsed sheets.</param>
        public SpreadsheetWorkbook(
            string filePath,
            IReadOnlyList<string> sheetNames,
            IReadOnlyDictionary<string, SpreadsheetSheet> sheets)
        {
            FilePath = filePath ?? string.Empty;
            SheetNames = sheetNames ?? Array.Empty<string>();
            Sheets = sheets ?? new Dictionary<string, SpreadsheetSheet>();
        }

        /// <summary>
        /// Retrieves a worksheet by name, falling back to the first worksheet if <paramref name="name"/> is empty or missing.
        /// </summary>
        /// <param name="name">Worksheet name to look up.</param>
        /// <returns>Matching or first <see cref="SpreadsheetSheet"/>, or <c>null</c> if the workbook has no sheets.</returns>
        public SpreadsheetSheet GetSheet(string name)
        {
            if (!string.IsNullOrEmpty(name) && Sheets.TryGetValue(name, out SpreadsheetSheet sheet))
                return sheet;

            if (SheetNames.Count > 0 && Sheets.TryGetValue(SheetNames[0], out SpreadsheetSheet first))
                return first;

            return null;
        }
    }

    /// <summary>
    /// Converts raw ragged cell grids from CSV or XLSX parsers into rectangular, normalized <see cref="SpreadsheetSheet"/> instances.
    /// </summary>
    internal static class SpreadsheetTableBuilder
    {
        /// <summary>
        /// Builds a <see cref="SpreadsheetSheet"/> by extracting headers, deduplicating column names, trimming trailing empty columns, reading optional type hints, and filtering comment/empty rows.
        /// </summary>
        /// <param name="sheetName">Name assigned to the output sheet.</param>
        /// <param name="rawRows">Raw parsed rows including header and metadata rows.</param>
        /// <param name="options">Parsing options controlling row indices, trimming, and filtering.</param>
        /// <returns>Normalized <see cref="SpreadsheetSheet"/>.</returns>
        public static SpreadsheetSheet BuildSheet(string sheetName, List<List<string>> rawRows, SpreadsheetParseOptions options)
        {
            options ??= new SpreadsheetParseOptions();

            if (rawRows == null || rawRows.Count == 0)
                return new SpreadsheetSheet(sheetName, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string[]>());

            int headerRowIdx = Math.Max(0, options.HeaderRowIndex);
            if (headerRowIdx >= rawRows.Count)
                return new SpreadsheetSheet(sheetName, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string[]>());

            List<string> rawHeaderRow = rawRows[headerRowIdx];
            int columnCount = rawHeaderRow.Count;

            for (int r = headerRowIdx + 1; r < rawRows.Count; r++)
            {
                if (rawRows[r].Count > columnCount)
                    columnCount = rawRows[r].Count;
            }

            while (columnCount > 0 && IsColumnCompletelyEmpty(rawRows, headerRowIdx, columnCount - 1))
                columnCount--;

            string[] headers = new string[columnCount];
            var seenHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < columnCount; c++)
            {
                string raw = c < rawHeaderRow.Count ? rawHeaderRow[c] : string.Empty;
                string cleaned = options.TrimWhitespace ? (raw ?? string.Empty).Trim() : (raw ?? string.Empty);
                if (string.IsNullOrEmpty(cleaned))
                    cleaned = $"Column{c + 1}";

                if (seenHeaders.TryGetValue(cleaned, out int count))
                {
                    seenHeaders[cleaned] = count + 1;
                    cleaned = $"{cleaned}_{count + 1}";
                }
                else
                {
                    seenHeaders[cleaned] = 1;
                }

                headers[c] = cleaned;
            }

            string[] typeHints = Array.Empty<string>();
            if (options.TypeHintRowIndex >= 0 && options.TypeHintRowIndex < rawRows.Count)
            {
                List<string> rawHintRow = rawRows[options.TypeHintRowIndex];
                typeHints = new string[columnCount];
                for (int c = 0; c < columnCount; c++)
                {
                    string raw = c < rawHintRow.Count ? rawHintRow[c] : string.Empty;
                    typeHints[c] = options.TrimWhitespace ? (raw ?? string.Empty).Trim() : (raw ?? string.Empty);
                }
            }

            int startDataRow = Math.Max(headerRowIdx, options.TypeHintRowIndex) + 1;
            var dataRows = new List<string[]>();

            for (int r = startDataRow; r < rawRows.Count; r++)
            {
                List<string> rawRow = rawRows[r];
                if (IsCommentRow(rawRow, options.CommentPrefix))
                    continue;

                string[] normalized = new string[columnCount];
                bool allEmpty = true;
                for (int c = 0; c < columnCount; c++)
                {
                    string val = c < rawRow.Count ? rawRow[c] ?? string.Empty : string.Empty;
                    if (options.TrimWhitespace)
                        val = val.Trim();
                    normalized[c] = val;
                    if (!string.IsNullOrEmpty(val))
                        allEmpty = false;
                }

                if (allEmpty && options.SkipEmptyRows)
                    continue;

                dataRows.Add(normalized);
            }

            return new SpreadsheetSheet(sheetName, headers, typeHints, dataRows);
        }

        private static bool IsColumnCompletelyEmpty(List<List<string>> rawRows, int startRow, int colIndex)
        {
            for (int r = startRow; r < rawRows.Count; r++)
            {
                if (colIndex < rawRows[r].Count && !string.IsNullOrWhiteSpace(rawRows[r][colIndex]))
                    return false;
            }
            return true;
        }

        private static bool IsCommentRow(List<string> row, string commentPrefix)
        {
            if (string.IsNullOrEmpty(commentPrefix) || row == null || row.Count == 0)
                return false;

            string first = row[0];
            return !string.IsNullOrEmpty(first) && first.TrimStart().StartsWith(commentPrefix, StringComparison.Ordinal);
        }
    }
}
