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
    /// Unity <see cref="AssetPostprocessor"/> that watches imported <c>.csv</c>, <c>.tsv</c>, and <c>.xlsx</c> project assets and re-runs matching <see cref="SpreadsheetImportProfile"/> assets whose <see cref="SpreadsheetImportProfile.autoReimportOnChange"/> flag is enabled.
    /// </summary>
    public sealed class SpreadsheetAutoReimporter : AssetPostprocessor
    {
        private static bool _isReimporting;

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (_isReimporting || importedAssets == null || importedAssets.Length == 0)
                return;

            var changedSpreadsheets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string assetPath in importedAssets)
            {
                if (SpreadsheetLoader.IsSupportedFile(assetPath))
                    changedSpreadsheets.Add(Path.GetFullPath(assetPath));
            }

            if (changedSpreadsheets.Count == 0)
                return;

            List<SpreadsheetImportProfile> profiles = SpreadsheetImportProfile.FindAllProfiles();
            var profilesToRun = new List<SpreadsheetImportProfile>();

            foreach (SpreadsheetImportProfile profile in profiles)
            {
                if (!profile.autoReimportOnChange)
                    continue;

                string resolved = profile.ResolveSourcePath();
                if (!string.IsNullOrEmpty(resolved) && changedSpreadsheets.Contains(resolved))
                    profilesToRun.Add(profile);
            }

            if (profilesToRun.Count == 0)
                return;

            EditorApplication.delayCall += () =>
            {
                if (_isReimporting)
                    return;

                try
                {
                    _isReimporting = true;
                    foreach (SpreadsheetImportProfile profile in profilesToRun)
                    {
                        if (profile == null)
                            continue;

                        ImportReport report = profile.ExecuteImport();
                        Debug.Log($"[ScriptableDataToolkit] Auto-reimported profile '{profile.name}': {report.GetSummaryLine()}");
                    }
                }
                finally
                {
                    _isReimporting = false;
                }
            };
        }
    }
}
