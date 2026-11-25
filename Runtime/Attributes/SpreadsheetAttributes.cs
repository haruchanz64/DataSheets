using System;

namespace ScriptableDataToolkit.Attributes
{
    /// <summary>
    /// Maps a serialized ScriptableObject field to a specific spreadsheet column header name.
    /// Used by both spreadsheet import and CSV round-trip export.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
    public sealed class SpreadsheetColumnAttribute : Attribute
    {
        /// <summary>
        /// Gets the spreadsheet column header name bound to the decorated field.
        /// </summary>
        public string ColumnName { get; }

        /// <summary>
        /// Initializes a new column mapping attribute for the specified header name.
        /// </summary>
        /// <param name="columnName">Exact column header text to match (matched case-insensitively during auto-mapping).</param>
        public SpreadsheetColumnAttribute(string columnName)
        {
            ColumnName = columnName;
        }
    }

    /// <summary>
    /// Marks a field to be ignored during automatic spreadsheet column mapping and CSV export.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
    public sealed class SpreadsheetIgnoreAttribute : Attribute
    {
    }

    /// <summary>
    /// Marks a field as the default identifier used for naming generated ScriptableObject assets.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
    public sealed class SpreadsheetIdAttribute : Attribute
    {
    }
}
