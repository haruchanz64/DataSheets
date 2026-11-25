using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScriptableDataToolkit.Editor.Batch
{
    /// <summary>
    /// Exports in-memory or cloned <see cref="ScriptableWrapper"/> entries as Unity <c>.asset</c> files inside the project.
    /// </summary>
    public static class ScriptableBatchExporter
    {
        /// <summary>
        /// Writes each valid wrapper in <paramref name="items"/> to a unique <c>.asset</c> file inside <paramref name="targetFolder"/>.
        /// </summary>
        /// <param name="items">Wrappers to export; null entries or entries with null instances are skipped.</param>
        /// <param name="targetFolder">Project-relative Unity folder path inside <c>Assets</c> (for example, <c>Assets/Data</c>).</param>
        /// <returns>The number of <c>.asset</c> files created, or <c>0</c> if the inputs are empty or the folder is invalid.</returns>
        public static int ExportAssets(IReadOnlyList<ScriptableWrapper> items, string targetFolder)
        {
            if (items == null || items.Count == 0)
            {
                Debug.LogWarning("[ScriptableDataToolkit] No ScriptableObject entries to export.");
                return 0;
            }

            if (string.IsNullOrWhiteSpace(targetFolder) || !AssetDatabase.IsValidFolder(targetFolder))
            {
                Debug.LogError($"[ScriptableDataToolkit] Invalid target folder: '{targetFolder}'. Please select an existing folder inside Assets.");
                return 0;
            }

            var normalizedFolder = targetFolder.Replace('\\', '/').TrimEnd('/');
            var exportedCount = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var item in items)
                {
                    if (item == null || item.Instance == null)
                    {
                        continue;
                    }

                    item.SerializedObject?.ApplyModifiedPropertiesWithoutUndo();

                    var safeName = SanitizeFileName(item.AssetName);
                    var fullPath = $"{normalizedFolder}/{safeName}.asset";
                    fullPath = AssetDatabase.GenerateUniqueAssetPath(fullPath);

                    // Clone persistent assets so CreateAsset writes a new copy instead of failing on an already-saved asset.
                    var assetToCreate = EditorUtility.IsPersistent(item.Instance)
                        ? Object.Instantiate(item.Instance)
                        : item.Instance;

                    AssetDatabase.CreateAsset(assetToCreate, fullPath);
                    exportedCount++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (exportedCount > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[ScriptableDataToolkit] Exported {exportedCount} ScriptableObject asset(s) to '{normalizedFolder}'.");
            }

            return exportedCount;
        }

        /// <summary>
        /// Sanitizes a candidate asset filename by delegating to <see cref="ScriptableBatchNaming.SanitizeFileName(string)"/>.
        /// </summary>
        /// <param name="name">Raw asset filename without extension.</param>
        /// <returns>A filesystem-safe asset name, or <c>"Unnamed"</c> when the input produces an empty result.</returns>
        public static string SanitizeFileName(string name)
        {
            return ScriptableBatchNaming.SanitizeFileName(name);
        }
    }
}
