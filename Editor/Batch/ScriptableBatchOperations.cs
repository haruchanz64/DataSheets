using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScriptableDataToolkit.Editor.Batch
{
    /// <summary>
    /// Summary counts returned by <see cref="ScriptableBatchOperations.ApplyChangesToExistingAssets"/>.
    /// </summary>
    public readonly struct BulkSaveResult
    {
        /// <summary>
        /// Number of persistent assets whose serialized modifications were applied and marked dirty.
        /// </summary>
        public int SavedCount { get; }

        /// <summary>
        /// Number of persistent assets successfully renamed on disk via <see cref="AssetDatabase.RenameAsset"/>.
        /// </summary>
        public int RenamedCount { get; }

        /// <summary>
        /// Initializes a new <see cref="BulkSaveResult"/> with the given save and rename counts.
        /// </summary>
        /// <param name="savedCount">Number of persistent assets saved.</param>
        /// <param name="renamedCount">Number of persistent assets renamed.</param>
        public BulkSaveResult(int savedCount, int renamedCount)
        {
            SavedCount = savedCount;
            RenamedCount = renamedCount;
        }
    }

    /// <summary>
    /// Batch creation, cloning, field propagation, loading, and in-place saving/renaming of ScriptableObject assets.
    /// </summary>
    public static class ScriptableBatchOperations
    {
        /// <summary>
        /// Instantiates <paramref name="count"/> unpersisted <see cref="ScriptableObject"/> drafts wrapped in <see cref="ScriptableWrapper"/> instances.
        /// </summary>
        /// <param name="targetType">Concrete subclass of <see cref="ScriptableObject"/> to instantiate.</param>
        /// <param name="count">Number of draft entries to create; values less than or equal to zero return an empty list.</param>
        /// <param name="nameTemplate">Token template passed to <see cref="ScriptableBatchNaming.FormatName"/>.</param>
        /// <param name="startIndex">Starting index for template numbering.</param>
        /// <returns>List of newly created in-memory wrappers. Callers are responsible for disposing each wrapper.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="targetType"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="targetType"/> is abstract or does not inherit from <see cref="ScriptableObject"/>.</exception>
        public static List<ScriptableWrapper> CreateBatch(
            Type targetType,
            int count,
            string nameTemplate = "{type}_{00}",
            int startIndex = 1)
        {
            if (targetType == null)
                throw new ArgumentNullException(nameof(targetType));

            if (!targetType.IsSubclassOf(typeof(ScriptableObject)) || targetType.IsAbstract)
                throw new ArgumentException($"Type '{targetType.FullName}' is not a concrete ScriptableObject.", nameof(targetType));

            var results = new List<ScriptableWrapper>(Math.Max(0, count));
            for (var i = 0; i < count; i++)
            {
                var instance = ScriptableObject.CreateInstance(targetType);
                if (instance == null) continue;

                var assetName = ScriptableBatchNaming.FormatName(nameTemplate, targetType.Name, startIndex + i);
                results.Add(new ScriptableWrapper(instance, assetName));
            }

            return results;
        }

        /// <summary>
        /// Flushes pending serialized edits on <paramref name="source"/> and creates an unpersisted deep clone wrapped in a new <see cref="ScriptableWrapper"/>.
        /// </summary>
        /// <param name="source">Source wrapper to clone.</param>
        /// <param name="newName">Target filename for the clone; defaults to <c>&lt;source.AssetName&gt;_Copy</c> when null or whitespace.</param>
        /// <returns>A new unpersisted <see cref="ScriptableWrapper"/> holding the cloned instance.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or its <see cref="ScriptableWrapper.Instance"/> is null.</exception>
        public static ScriptableWrapper CloneWrapper(ScriptableWrapper source, string newName)
        {
            if (source == null || source.Instance == null)
                throw new ArgumentNullException(nameof(source));

            source.SerializedObject?.ApplyModifiedPropertiesWithoutUndo();
            var clone = Object.Instantiate(source.Instance);
            var safeName = string.IsNullOrWhiteSpace(newName)
                ? ScriptableBatchNaming.SanitizeFileName(source.AssetName + "_Copy")
                : ScriptableBatchNaming.SanitizeFileName(newName);

            return new ScriptableWrapper(clone, safeName);
        }

        /// <summary>
        /// Copies all serialized field values from <paramref name="source"/> to every other matching-type wrapper in <paramref name="targets"/>, preserving each target's <see cref="Object.name"/>.
        /// Records Undo state on each updated target and marks persistent targets dirty.
        /// </summary>
        /// <param name="source">Source wrapper providing serialized field values.</param>
        /// <param name="targets">Candidate destination wrappers; null entries, <paramref name="source"/> itself, and mismatched runtime types are skipped.</param>
        /// <returns>The number of target wrappers updated.</returns>
        public static int CopyFieldsFromSource(ScriptableWrapper source, IReadOnlyList<ScriptableWrapper> targets)
        {
            if (source == null || source.Instance == null || targets == null)
                return 0;

            source.SerializedObject?.ApplyModifiedPropertiesWithoutUndo();
            var updated = 0;

            foreach (var target in targets)
            {
                if (target == null || target == source || target.Instance == null) continue;
                if (target.Instance.GetType() != source.Instance.GetType()) continue;

                // Preserve Unity's internal object name because CopySerialized overwrites m_Name.
                var preservedName = target.Instance.name;
                Undo.RecordObject(target.Instance, "Apply Batch Fields");
                EditorUtility.CopySerialized(source.Instance, target.Instance);
                target.Instance.name = preservedName;
                target.SerializedObject?.Update();

                if (EditorUtility.IsPersistent(target.Instance))
                {
                    EditorUtility.SetDirty(target.Instance);
                }

                updated++;
            }

            return updated;
        }

        /// <summary>
        /// Loads existing <see cref="ScriptableObject"/> assets assignable to <paramref name="targetType"/> from a project folder, sorted case-insensitively by filename.
        /// </summary>
        /// <param name="targetType">Base or concrete <see cref="ScriptableObject"/> type to query.</param>
        /// <param name="folderPath">Project-relative Unity folder path inside <c>Assets</c>.</param>
        /// <param name="includeSubfolders">When <c>true</c>, includes assets in nested directories; when <c>false</c>, restricts results to direct children of <paramref name="folderPath"/>.</param>
        /// <returns>Sorted list of wrappers referencing the loaded persistent assets, or an empty list if inputs are invalid.</returns>
        public static List<ScriptableWrapper> LoadExistingAssets(
            Type targetType,
            string folderPath,
            bool includeSubfolders = true)
        {
            var wrappers = new List<ScriptableWrapper>();
            if (targetType == null || string.IsNullOrWhiteSpace(folderPath) || !AssetDatabase.IsValidFolder(folderPath))
            {
                return wrappers;
            }

            var normalizedFolder = folderPath.Replace('\\', '/').TrimEnd('/');
            // Query t:ScriptableObject instead of t:{targetType.Name} because Unity's type index
            // can miss ScriptableObjects whose class name does not match their .cs filename or subclasses.
            var guids = AssetDatabase.FindAssets("t:ScriptableObject", new[] { normalizedFolder });

            foreach (var guid in guids)
            {
                var assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(assetPath)) continue;

                if (!includeSubfolders)
                {
                    var parentDir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/').TrimEnd('/');
                    if (!string.Equals(parentDir, normalizedFolder, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                var mainType = AssetDatabase.GetMainAssetTypeAtPath(assetPath);
                if (mainType != null && mainType != typeof(ScriptableObject) && !targetType.IsAssignableFrom(mainType))
                    continue;

                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
                if (asset == null || !targetType.IsAssignableFrom(asset.GetType()))
                    continue;

                var fileName = Path.GetFileNameWithoutExtension(assetPath);
                wrappers.Add(new ScriptableWrapper(asset, fileName, assetPath));
            }

            wrappers.Sort((a, b) => string.Compare(a.AssetName, b.AssetName, StringComparison.OrdinalIgnoreCase));
            return wrappers;
        }

        /// <summary>
        /// Applies serialized edits and pending filename changes to all persistent assets in <paramref name="items"/>, then saves and refreshes the <see cref="AssetDatabase"/>.
        /// Non-persistent entries are ignored.
        /// </summary>
        /// <param name="items">Wrappers referencing loaded project assets.</param>
        /// <returns>A <see cref="BulkSaveResult"/> containing the counts of saved and successfully renamed assets.</returns>
        public static BulkSaveResult ApplyChangesToExistingAssets(IReadOnlyList<ScriptableWrapper> items)
        {
            if (items == null || items.Count == 0)
            {
                return new BulkSaveResult(0, 0);
            }

            var savedCount = 0;
            var renamedCount = 0;

            foreach (var item in items)
            {
                if (item == null || item.Instance == null || !EditorUtility.IsPersistent(item.Instance))
                    continue;

                item.SerializedObject?.ApplyModifiedProperties();
                EditorUtility.SetDirty(item.Instance);
                savedCount++;

                var currentPath = AssetDatabase.GetAssetPath(item.Instance);
                if (string.IsNullOrEmpty(currentPath)) continue;

                var currentName = Path.GetFileNameWithoutExtension(currentPath);
                var desiredName = ScriptableBatchNaming.SanitizeFileName(item.AssetName);

                if (!string.Equals(currentName, desiredName, StringComparison.Ordinal))
                {
                    var error = AssetDatabase.RenameAsset(currentPath, desiredName);
                    if (string.IsNullOrEmpty(error))
                    {
                        item.SourceAssetPath = AssetDatabase.GetAssetPath(item.Instance);
                        item.AssetName = Path.GetFileNameWithoutExtension(item.SourceAssetPath);
                        renamedCount++;
                    }
                    else
                    {
                        Debug.LogWarning($"[ScriptableDataToolkit] Could not rename '{currentPath}' to '{desiredName}': {error}");
                    }
                }
            }

            if (savedCount > 0 || renamedCount > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            return new BulkSaveResult(savedCount, renamedCount);
        }

        /// <summary>
        /// Validates that a <see cref="MonoScript"/> defines a concrete, non-generic <see cref="ScriptableObject"/> that is neither an <see cref="UnityEditor.Editor"/> nor an <see cref="EditorWindow"/>.
        /// </summary>
        /// <param name="script">Script asset selected by the user.</param>
        /// <param name="validType">Receives the validated runtime <see cref="Type"/> when returning <c>true</c>; otherwise null.</param>
        /// <param name="errorMessage">Receives a human-readable validation error when returning <c>false</c>; otherwise null.</param>
        /// <returns><c>true</c> if the script can be instantiated as a project asset; otherwise <c>false</c>.</returns>
        public static bool TryGetValidScriptableObjectType(MonoScript script, out Type validType, out string errorMessage)
        {
            validType = null;
            errorMessage = null;

            if (script == null)
            {
                errorMessage = "Selected script is null.";
                return false;
            }

            var candidateType = script.GetClass();
            if (candidateType == null || !candidateType.IsSubclassOf(typeof(ScriptableObject)))
            {
                errorMessage = "Selected script must extend ScriptableObject.";
                return false;
            }

            if (candidateType.IsAbstract)
            {
                errorMessage = "Selected ScriptableObject class is abstract and cannot be instantiated.";
                return false;
            }

            if (candidateType.IsGenericTypeDefinition || candidateType.ContainsGenericParameters)
            {
                errorMessage = "Selected ScriptableObject class is generic and cannot be instantiated.";
                return false;
            }

            if (typeof(EditorWindow).IsAssignableFrom(candidateType) || typeof(UnityEditor.Editor).IsAssignableFrom(candidateType))
            {
                errorMessage = "Editor and EditorWindow scripts cannot be exported as ScriptableObject assets.";
                return false;
            }

            validType = candidateType;
            return true;
        }
    }
}
