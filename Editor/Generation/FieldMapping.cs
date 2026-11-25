using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using ScriptableDataToolkit.Attributes;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Editor.Generation
{
    /// <summary>
    /// Serializable binding between a spreadsheet column header and a target serialized C# field name.
    /// </summary>
    [Serializable]
    public sealed class ColumnFieldMapping
    {
        /// <summary>
        /// Spreadsheet column header name.
        /// </summary>
        public string ColumnName;

        /// <summary>
        /// Target serialized field name on the destination <see cref="ScriptableObject"/> or container element type.
        /// </summary>
        public string TargetFieldName;

        /// <summary>
        /// Whether this column mapping is applied during import.
        /// </summary>
        public bool Enabled = true;

        /// <summary>
        /// Initializes an empty column-to-field mapping for Unity serialization.
        /// </summary>
        public ColumnFieldMapping() { }

        /// <summary>
        /// Initializes a column-to-field mapping with the specified header, target field, and enabled flag.
        /// </summary>
        /// <param name="columnName">Spreadsheet column header name.</param>
        /// <param name="targetFieldName">Serialized C# field name to populate.</param>
        /// <param name="enabled">Whether the mapping is active during import.</param>
        public ColumnFieldMapping(string columnName, string targetFieldName, bool enabled = true)
        {
            ColumnName = columnName;
            TargetFieldName = targetFieldName;
            Enabled = enabled;
        }
    }

    /// <summary>
    /// Metadata describing a single Unity-serializable field discovered on a target type along with its spreadsheet attribute annotations.
    /// </summary>
    public sealed class SerializableFieldDescriptor
    {
        /// <summary>
        /// Gets the underlying reflected <see cref="FieldInfo"/>.
        /// </summary>
        public FieldInfo Field { get; }

        /// <summary>
        /// Gets the declared C# field name.
        /// </summary>
        public string FieldName => Field.Name;

        /// <summary>
        /// Gets the CLR type of the field.
        /// </summary>
        public Type FieldType => Field.FieldType;

        /// <summary>
        /// Gets the explicit header name from <see cref="SpreadsheetColumnAttribute"/>, or <c>null</c> if undecorated.
        /// </summary>
        public string ExplicitColumnName { get; }

        /// <summary>
        /// Gets whether the field is decorated with <see cref="SpreadsheetIdAttribute"/>.
        /// </summary>
        public bool IsIdField { get; }

        /// <summary>
        /// Initializes a descriptor for a reflected serializable field.
        /// </summary>
        /// <param name="field">Reflected field metadata.</param>
        /// <param name="explicitColumnName">Optional header override from <see cref="SpreadsheetColumnAttribute"/>.</param>
        /// <param name="isIdField"><c>true</c> if marked with <see cref="SpreadsheetIdAttribute"/>.</param>
        public SerializableFieldDescriptor(FieldInfo field, string explicitColumnName, bool isIdField)
        {
            Field = field;
            ExplicitColumnName = explicitColumnName;
            IsIdField = isIdField;
        }
    }

    /// <summary>
    /// Reflection and heuristic utilities for discovering project <see cref="ScriptableObject"/> types, inspecting serializable fields, auto-mapping columns, and guessing ID columns.
    /// </summary>
    public static class FieldMappingUtility
    {
        /// <summary>
        /// Returns all concrete, non-generic user <see cref="ScriptableObject"/> types discovered via <see cref="TypeCache"/>, excluding Unity built-in namespaces, internal toolkit editor types, and editor/window classes.
        /// </summary>
        /// <returns>Alphabetically sorted list of candidate <see cref="ScriptableObject"/> types.</returns>
        public static List<Type> GetAllScriptableObjectTypes()
        {
            var result = new List<Type>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<ScriptableObject>())
            {
                if (type.IsAbstract || type.IsGenericType || type.IsInterface)
                    continue;
                if (typeof(EditorWindow).IsAssignableFrom(type) || typeof(UnityEditor.Editor).IsAssignableFrom(type))
                    continue;

                string ns = type.Namespace ?? string.Empty;
                if (ns.StartsWith("UnityEditor", StringComparison.Ordinal) ||
                    ns.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                    ns.StartsWith("Unity.", StringComparison.Ordinal) ||
                    ns.StartsWith("TMPro", StringComparison.Ordinal) ||
                    ns.StartsWith("ScriptableDataToolkit.Editor", StringComparison.Ordinal))
                    continue;

                result.Add(type);
            }

            result.Sort((a, b) => string.Compare(a.FullName, b.FullName, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        /// <summary>
        /// Collects all Unity-serializable instance fields from base classes down to <paramref name="targetType"/>, skipping <see cref="NonSerializedAttribute"/>, <see cref="SpreadsheetIgnoreAttribute"/>, static, const, and readonly fields.
        /// </summary>
        /// <param name="targetType">Class or struct type to inspect.</param>
        /// <returns>Ordered list of serializable field descriptors, or an empty list when <paramref name="targetType"/> is <c>null</c>.</returns>
        public static List<SerializableFieldDescriptor> GetSerializableFields(Type targetType)
        {
            var result = new List<SerializableFieldDescriptor>();
            if (targetType == null)
                return result;

            var hierarchy = new Stack<Type>();
            Type current = targetType;
            while (current != null && current != typeof(ScriptableObject) && current != typeof(UnityEngine.Object) && current != typeof(object))
            {
                hierarchy.Push(current);
                current = current.BaseType;
            }

            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            while (hierarchy.Count > 0)
            {
                Type layer = hierarchy.Pop();
                foreach (FieldInfo field in layer.GetFields(flags))
                {
                    if (field.IsStatic || field.IsInitOnly || field.IsLiteral)
                        continue;
                    if (field.GetCustomAttribute<NonSerializedAttribute>() != null)
                        continue;
                    if (field.GetCustomAttribute<SpreadsheetIgnoreAttribute>() != null)
                        continue;

                    bool isSerializable = field.IsPublic || field.GetCustomAttribute<SerializeField>() != null;
                    if (!isSerializable)
                        continue;

                    if (!seenNames.Add(field.Name))
                        continue;

                    var colAttr = field.GetCustomAttribute<SpreadsheetColumnAttribute>();
                    bool isId = field.GetCustomAttribute<SpreadsheetIdAttribute>() != null;

                    result.Add(new SerializableFieldDescriptor(field, colAttr?.ColumnName, isId));
                }
            }

            return result;
        }

        /// <summary>
        /// Automatically matches spreadsheet headers to serializable fields on <paramref name="targetType"/> by explicit <see cref="SpreadsheetColumnAttribute"/>, exact case-insensitive name, or normalized alphanumeric name.
        /// </summary>
        /// <param name="headers">Spreadsheet column headers.</param>
        /// <param name="targetType">Destination type whose fields are matched.</param>
        /// <returns>One <see cref="ColumnFieldMapping"/> per header; unmatched columns are included with <see cref="ColumnFieldMapping.Enabled"/> set to <c>false</c>.</returns>
        public static List<ColumnFieldMapping> AutoMapColumns(IReadOnlyList<string> headers, Type targetType)
        {
            var mappings = new List<ColumnFieldMapping>();
            if (headers == null || headers.Count == 0)
                return mappings;

            List<SerializableFieldDescriptor> fields = GetSerializableFields(targetType);

            foreach (string header in headers)
            {
                SerializableFieldDescriptor match = FindBestFieldMatch(header, fields);
                mappings.Add(new ColumnFieldMapping(
                    header,
                    match?.FieldName ?? string.Empty,
                    enabled: match != null));
            }

            return mappings;
        }

        /// <summary>
        /// Selects the best ID column header for asset naming by checking <see cref="SpreadsheetIdAttribute"/> fields first, then common ID header names, and finally falling back to the first header.
        /// </summary>
        /// <param name="headers">Spreadsheet column headers.</param>
        /// <param name="targetType">Optional destination type to inspect for <see cref="SpreadsheetIdAttribute"/>.</param>
        /// <returns>Selected header name, or <see cref="string.Empty"/> when <paramref name="headers"/> is empty.</returns>
        public static string GuessIdColumn(IReadOnlyList<string> headers, Type targetType)
        {
            if (headers == null || headers.Count == 0)
                return string.Empty;

            if (targetType != null)
            {
                List<SerializableFieldDescriptor> fields = GetSerializableFields(targetType);
                foreach (SerializableFieldDescriptor field in fields)
                {
                    if (!field.IsIdField)
                        continue;

                    foreach (string header in headers)
                    {
                        if (!string.IsNullOrEmpty(field.ExplicitColumnName) &&
                            string.Equals(header, field.ExplicitColumnName, StringComparison.OrdinalIgnoreCase))
                            return header;

                        if (string.Equals(NormalizeName(header), NormalizeName(field.FieldName), StringComparison.Ordinal))
                            return header;
                    }
                }
            }

            string[] commonIdNames = { "id", "key", "assetname", "name", "code", "slug" };
            foreach (string candidate in commonIdNames)
            {
                foreach (string header in headers)
                {
                    if (string.Equals(NormalizeName(header), candidate, StringComparison.Ordinal))
                        return header;
                }
            }

            return headers[0];
        }

        private static SerializableFieldDescriptor FindBestFieldMatch(string header, List<SerializableFieldDescriptor> fields)
        {
            if (string.IsNullOrWhiteSpace(header) || fields == null || fields.Count == 0)
                return null;

            foreach (SerializableFieldDescriptor f in fields)
            {
                if (!string.IsNullOrEmpty(f.ExplicitColumnName) &&
                    string.Equals(f.ExplicitColumnName, header, StringComparison.OrdinalIgnoreCase))
                    return f;
            }

            foreach (SerializableFieldDescriptor f in fields)
            {
                if (string.Equals(f.FieldName, header, StringComparison.OrdinalIgnoreCase))
                    return f;
            }

            string normalizedHeader = NormalizeName(header);
            foreach (SerializableFieldDescriptor f in fields)
            {
                if (string.Equals(NormalizeName(f.FieldName), normalizedHeader, StringComparison.Ordinal))
                    return f;
            }

            return null;
        }

        /// <summary>
        /// Normalizes a header or field identifier by stripping leading <c>m_</c> or <c>_</c> prefixes and retaining only lowercase alphanumeric characters.
        /// </summary>
        /// <param name="raw">Raw header or field name.</param>
        /// <returns>Normalized comparison key.</returns>
        public static string NormalizeName(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("m_", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(2);
            else if (trimmed.StartsWith("_", StringComparison.Ordinal))
                trimmed = trimmed.Substring(1);

            var sb = new StringBuilder(trimmed.Length);
            foreach (char ch in trimmed)
            {
                if (char.IsLetterOrDigit(ch))
                    sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }
    }
}
