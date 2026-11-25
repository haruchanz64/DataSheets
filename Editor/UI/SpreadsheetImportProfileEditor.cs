using ScriptableDataToolkit.Editor.Generation;
using ScriptableDataToolkit.Editor.Profiles;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Editor.UI
{
    /// <summary>
    /// Custom Inspector for <see cref="SpreadsheetImportProfile"/> adding one-click import execution, Data Workbench launch, and inline summary reporting.
    /// </summary>
    [CustomEditor(typeof(SpreadsheetImportProfile))]
    public sealed class SpreadsheetImportProfileEditor : UnityEditor.Editor
    {
        private ImportReport _lastReport;

        /// <summary>
        /// Draws the default profile fields followed by action buttons and the most recent <see cref="ImportReport"/> summary.
        /// </summary>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(10f);
            var profile = (SpreadsheetImportProfile)target;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Import Now", GUILayout.Height(28f)))
                {
                    _lastReport = profile.ExecuteImport();
                    Debug.Log($"[ScriptableDataToolkit] Profile '{profile.name}': {_lastReport.GetSummaryLine()}");
                }

                if (GUILayout.Button("Open in Data Workbench", GUILayout.Height(28f)))
                {
                    ScriptableDataWorkbenchWindow.OpenWithProfile(profile);
                }
            }

            if (_lastReport != null)
            {
                EditorGUILayout.Space(4f);
                MessageType msgType = _lastReport.ErrorCount > 0
                    ? MessageType.Error
                    : (_lastReport.WarningCount > 0 ? MessageType.Warning : MessageType.Info);
                EditorGUILayout.HelpBox(_lastReport.GetSummaryLine(), msgType);
            }
        }
    }
}
