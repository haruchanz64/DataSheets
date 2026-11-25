using System;
using System.IO;
using System.Text;

namespace ScriptableDataToolkit.Editor.Batch
{
    /// <summary>
    /// Shared naming, templating, batch-rename, and filename sanitization utilities for both batch operations and spreadsheet imports.
    /// </summary>
    public static class ScriptableBatchNaming
    {
        /// <summary>
        /// Formats an asset name by expanding <c>{type}</c>, <c>{name}</c>, <c>{000}</c>, <c>{00}</c>, and <c>{index}</c> tokens and sanitizing the result.
        /// </summary>
        /// <param name="template">Naming pattern containing optional tokens; falls back to <c>{type}_{index}</c> when null or whitespace.</param>
        /// <param name="typeName">ScriptableObject type name substituted for <c>{type}</c>; defaults to <c>"Asset"</c> when blank.</param>
        /// <param name="index">Numeric sequence index substituted for <c>{index}</c>, <c>{00}</c>, and <c>{000}</c>.</param>
        /// <param name="existingName">Current asset name substituted for <c>{name}</c>; falls back to <paramref name="typeName"/> when blank.</param>
        /// <returns>A sanitized filename derived from the expanded template.</returns>
        public static string FormatName(string template, string typeName, int index, string existingName = null)
        {
            var safeType = string.IsNullOrWhiteSpace(typeName) ? "Asset" : typeName.Trim();
            var safeExisting = string.IsNullOrWhiteSpace(existingName) ? safeType : existingName.Trim();

            if (string.IsNullOrWhiteSpace(template))
            {
                return SanitizeFileName($"{safeType}_{index}");
            }

            var formatted = template
                .Replace("{type}", safeType)
                .Replace("{name}", safeExisting)
                .Replace("{000}", index.ToString("000"))
                .Replace("{00}", index.ToString("00"))
                .Replace("{index}", index.ToString());

            return SanitizeFileName(formatted);
        }

        /// <summary>
        /// Transforms an existing asset name by applying literal find/replace, optional idempotent prefix and suffix, and filename sanitization.
        /// </summary>
        /// <param name="currentName">Original asset name without extension.</param>
        /// <param name="prefix">Optional prefix prepended only if the name does not already start with it (ordinal match).</param>
        /// <param name="suffix">Optional suffix appended only if the name does not already end with it (ordinal match).</param>
        /// <param name="findText">Optional substring to replace before adding prefix or suffix.</param>
        /// <param name="replaceText">Replacement text for <paramref name="findText"/>; treated as empty string when null.</param>
        /// <returns>The transformed and sanitized asset filename.</returns>
        public static string ApplyRenameRule(
            string currentName,
            string prefix = null,
            string suffix = null,
            string findText = null,
            string replaceText = null)
        {
            var result = currentName ?? string.Empty;

            if (!string.IsNullOrEmpty(findText))
            {
                result = result.Replace(findText, replaceText ?? string.Empty);
            }

            if (!string.IsNullOrEmpty(prefix) && !result.StartsWith(prefix, StringComparison.Ordinal))
            {
                result = prefix + result;
            }

            if (!string.IsNullOrEmpty(suffix) && !result.EndsWith(suffix, StringComparison.Ordinal))
            {
                result += suffix;
            }

            return SanitizeFileName(result);
        }

        /// <summary>
        /// Converts a raw string into a filesystem-safe Unity asset filename without extension.
        /// Replaces path separators and OS-invalid filename characters with underscores and trims leading or trailing dots and spaces.
        /// </summary>
        /// <param name="name">Candidate filename to sanitize.</param>
        /// <returns>A safe filename, or <c>"Unnamed"</c> when the sanitized result is empty.</returns>
        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Unnamed";
            }

            var invalidChars = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);

            foreach (var ch in name.Trim())
            {
                if (ch == '/' || ch == '\\' || Array.IndexOf(invalidChars, ch) >= 0)
                {
                    builder.Append('_');
                }
                else
                {
                    builder.Append(ch);
                }
            }

            var sanitized = builder.ToString().Trim('.', ' ');
            return string.IsNullOrWhiteSpace(sanitized) ? "Unnamed" : sanitized;
        }
    }
}
