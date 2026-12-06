using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DataSheets.Editor
{
    /// <summary>
    /// Auto-opening Quick Start Guide shown once when the package is first added to a Unity project,
    /// and always accessible from <c>Tools/ScriptableObject Sheets/Quick Start Guide</c>.
    /// </summary>
    [InitializeOnLoad]
    public sealed class QuickStartGuideWindow : EditorWindow
    {
        private const string PackageId = "com.haruchanz64.scriptableobject-sheets";
        private const string PrimaryMenuPath = "Tools/ScriptableObject Sheets/Data Workbench";
        private static string ShownPrefKey => $"HaruChanZ64.QuickStartShown.{PackageId}.{Application.dataPath.GetHashCode()}";

        static QuickStartGuideWindow()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            if (!EditorPrefs.GetBool(ShownPrefKey, false))
            {
                EditorApplication.delayCall += () =>
                {
                    if (!EditorPrefs.GetBool(ShownPrefKey, false))
                    {
                        EditorPrefs.SetBool(ShownPrefKey, true);
                        OpenWindow();
                    }
                };
            }
        }

        [MenuItem("Tools/ScriptableObject Sheets/Quick Start Guide", false, 156)]
        public static void OpenWindow()
        {
            var window = GetWindow<QuickStartGuideWindow>(true, "ScriptableObject Sheets — Quick Start");
            window.minSize = new Vector2(460f, 340f);
            window.maxSize = new Vector2(640f, 520f);
            window.Show();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.paddingTop = 14;
            root.style.paddingBottom = 14;
            root.style.paddingLeft = 16;
            root.style.paddingRight = 16;

            var title = new Label("ScriptableObject Sheets — Quick Start Guide");
            title.style.fontSize = 16;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 4;
            root.Add(title);

            var sub = new Label("Unity Editor UI Toolkit tool for importing CSV/TSV/XLSX spreadsheets into ScriptableObjects, bulk editing, C# generation, and round-trip export.");
            sub.style.whiteSpace = WhiteSpace.Normal;
            sub.style.marginBottom = 12;
            sub.style.opacity = 0.8f;
            root.Add(sub);

            var scroll = new ScrollView { style = { flexGrow = 1 } };
            string[] steps =
            {
                "1. Open Tools > ScriptableObject Sheets > Data Workbench (or right-click a CSV/XLSX in Project > Assets > ScriptableObject Sheets > Open in Data Workbench...).",
                "2. Map columns to ScriptableObject fields or generate a new C# ScriptableObject class from headers.",
                "3. Import rows to batch-create/update assets, or edit inline and export back to CSV.",
                "4. Use Tools > ScriptableObject Sheets > Re-import All Profiles to refresh all configured sheets at once."
            };

            for (int i = 0; i < steps.Length; i++)
            {
                var lbl = new Label(steps[i]);
                lbl.style.whiteSpace = WhiteSpace.Normal;
                lbl.style.marginBottom = 8;
                scroll.Add(lbl);
            }

            root.Add(scroll);

            var actions = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 10 } };
            var openPrimary = new Button(() =>
            {
                EditorApplication.ExecuteMenuItem(PrimaryMenuPath);
                Close();
            })
            {
                text = "Open Data Workbench",
                style = { flexGrow = 1, height = 28 }
            };

            var openReadme = new Button(() =>
            {
                TextAsset readme = AssetDatabase.LoadAssetAtPath<TextAsset>($"Packages/{PackageId}/README.md");
                if (readme != null)
                {
                    AssetDatabase.OpenAsset(readme);
                }
            })
            {
                text = "Open README",
                style = { width = 120, height = 28, marginLeft = 6 }
            };

            actions.Add(openPrimary);
            actions.Add(openReadme);
            root.Add(actions);

            var dontShow = new Toggle("Don't show automatically again for this project")
            {
                value = EditorPrefs.GetBool(ShownPrefKey, true),
                style = { marginTop = 8 }
            };
            dontShow.RegisterValueChangedCallback(evt => EditorPrefs.SetBool(ShownPrefKey, evt.newValue));
            root.Add(dontShow);
        }
    }
}