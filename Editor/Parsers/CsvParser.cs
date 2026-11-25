using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ScriptableDataToolkit.Editor.Parsers
{
    /// <summary>
    /// RFC 4180 compliant CSV/TSV parser with delimiter auto-detection,
    /// quoted fields, escaped quotes, embedded newlines, and UTF-8 BOM handling.
    /// </summary>
    public static class CsvParser
    {
        private static readonly char[] CandidateDelimiters = { ',', ';', '\t' };

        /// <summary>
        /// Reads a UTF-8 CSV or TSV file from disk and parses it into a <see cref="SpreadsheetSheet"/> named after the file stem.
        /// </summary>
        /// <param name="filePath">Full path to the CSV/TSV file.</param>
        /// <param name="options">Optional parsing options; uses defaults when <c>null</c>.</param>
        /// <returns>Parsed sheet containing headers, optional type hints, and data rows.</returns>
        public static SpreadsheetSheet ParseFile(string filePath, SpreadsheetParseOptions options = null)
        {
            if (string.IsNullOrEmpty(filePath))
                throw new ArgumentException("File path cannot be null or empty.", nameof(filePath));
            if (!File.Exists(filePath))
                throw new FileNotFoundException($"CSV file not found: {filePath}", filePath);

            string content = File.ReadAllText(filePath, Encoding.UTF8);
            string sheetName = Path.GetFileNameWithoutExtension(filePath);
            return ParseString(content, sheetName, options);
        }

        /// <summary>
        /// Parses raw CSV/TSV text into a <see cref="SpreadsheetSheet"/>, stripping any leading UTF-8 BOM.
        /// </summary>
        /// <param name="csvContent">Raw delimited text content.</param>
        /// <param name="sheetName">Logical name assigned to the resulting sheet.</param>
        /// <param name="options">Optional parsing options; uses defaults when <c>null</c>.</param>
        /// <returns>Parsed sheet, or an empty sheet when <paramref name="csvContent"/> is null or empty.</returns>
        public static SpreadsheetSheet ParseString(string csvContent, string sheetName = "Sheet1", SpreadsheetParseOptions options = null)
        {
            options ??= new SpreadsheetParseOptions();
            if (string.IsNullOrEmpty(csvContent))
                return new SpreadsheetSheet(sheetName, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string[]>());

            if (csvContent[0] == '\uFEFF')
                csvContent = csvContent.Substring(1);

            char delimiter = options.AutoDetectDelimiter
                ? DetectDelimiter(csvContent, options.Delimiter)
                : options.Delimiter;

            List<List<string>> rawRows = ParseRawRows(csvContent, delimiter);
            return SpreadsheetTableBuilder.BuildSheet(sheetName, rawRows, options);
        }

        /// <summary>
        /// Scores candidate delimiters (<c>','</c>, <c>';'</c>, <c>'\t'</c>) across up to the first five lines outside quotes and returns the best match.
        /// </summary>
        /// <param name="content">Raw CSV/TSV text to sample.</param>
        /// <param name="fallback">Delimiter returned when <paramref name="content"/> is empty or contains no candidate delimiters.</param>
        /// <returns>Highest-scoring delimiter character, or <paramref name="fallback"/>.</returns>
        public static char DetectDelimiter(string content, char fallback = ',')
        {
            if (string.IsNullOrEmpty(content))
                return fallback;

            int bestScore = 0;
            char bestDelimiter = fallback;

            foreach (char candidate in CandidateDelimiters)
            {
                int lineCount = 0;
                int totalDelims = 0;
                bool inQuotes = false;
                int currentLineDelims = 0;
                int consistentLines = 0;
                int firstLineDelims = -1;

                for (int i = 0; i < content.Length && lineCount < 5; i++)
                {
                    char ch = content[i];
                    if (ch == '"')
                    {
                        if (inQuotes && i + 1 < content.Length && content[i + 1] == '"')
                        {
                            i++;
                        }
                        else
                        {
                            inQuotes = !inQuotes;
                        }
                    }
                    else if (!inQuotes && ch == candidate)
                    {
                        currentLineDelims++;
                    }
                    else if (!inQuotes && (ch == '\n' || ch == '\r'))
                    {
                        if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                            i++;

                        if (currentLineDelims > 0)
                        {
                            if (firstLineDelims < 0)
                                firstLineDelims = currentLineDelims;
                            if (currentLineDelims == firstLineDelims)
                                consistentLines++;

                            totalDelims += currentLineDelims;
                        }
                        currentLineDelims = 0;
                        lineCount++;
                    }
                }

                if (currentLineDelims > 0)
                {
                    if (firstLineDelims < 0)
                        firstLineDelims = currentLineDelims;
                    if (currentLineDelims == firstLineDelims)
                        consistentLines++;
                    totalDelims += currentLineDelims;
                }

                int score = totalDelims + (consistentLines * 2);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDelimiter = candidate;
                }
            }

            return bestDelimiter;
        }

        /// <summary>
        /// Tokenizes RFC 4180 delimited text into raw string rows, preserving embedded newlines and unescaping doubled quotes inside quoted fields.
        /// </summary>
        /// <param name="content">Raw delimited text content.</param>
        /// <param name="delimiter">Field separator character.</param>
        /// <returns>List of raw rows prior to header extraction, trimming, or comment filtering.</returns>
        public static List<List<string>> ParseRawRows(string content, char delimiter)
        {
            var rows = new List<List<string>>();
            var currentRow = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            int length = content.Length;

            for (int i = 0; i < length; i++)
            {
                char ch = content[i];

                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < length && content[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(ch);
                    }
                }
                else
                {
                    if (ch == '"' && field.Length == 0)
                    {
                        inQuotes = true;
                    }
                    else if (ch == delimiter)
                    {
                        currentRow.Add(field.ToString());
                        field.Clear();
                    }
                    else if (ch == '\r' || ch == '\n')
                    {
                        if (ch == '\r' && i + 1 < length && content[i + 1] == '\n')
                            i++;

                        currentRow.Add(field.ToString());
                        field.Clear();
                        rows.Add(currentRow);
                        currentRow = new List<string>();
                    }
                    else
                    {
                        field.Append(ch);
                    }
                }
            }

            if (field.Length > 0 || currentRow.Count > 0)
            {
                currentRow.Add(field.ToString());
                rows.Add(currentRow);
            }

            return rows;
        }
    }
}
