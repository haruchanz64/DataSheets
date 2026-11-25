using System;
using System.Collections.Generic;
using System.IO;
using ScriptableDataToolkit.Editor.Export;
using ScriptableDataToolkit.Editor.Generation;
using ScriptableDataToolkit.Editor.Parsers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Tests
{
    public sealed class ScriptableCsvExporterTests
    {
        private string _tempSourceFolder;
        private string _tempReimportFolder;
        private string _tempCsvPath;

        [SetUp]
        public void SetUp()
        {
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            _tempSourceFolder = $"Assets/SDT_CsvExportSrc_{id}";
            _tempReimportFolder = $"Assets/SDT_CsvExportDst_{id}";
            _tempCsvPath = Path.Combine(Path.GetTempPath(), $"sdt_roundtrip_{id}.csv");
        }

        [TearDown]
        public void TearDown()
        {
            if (AssetDatabase.IsValidFolder(_tempSourceFolder))
                AssetDatabase.DeleteAsset(_tempSourceFolder);
            if (AssetDatabase.IsValidFolder(_tempReimportFolder))
                AssetDatabase.DeleteAsset(_tempReimportFolder);
            if (File.Exists(_tempCsvPath))
                File.Delete(_tempCsvPath);
        }

        [Test]
        public void ExportToCsvString_RespectsAttributesEscapesRfc4180AndExcludesIgnoredFields()
        {
            var item = ScriptableObject.CreateInstance<TestItemSO>();
            try
            {
                item.id = "blade_01";
                item.displayName = "Iron, \"Long\" Blade";
                item.value = 350;
                item.weight = 4.25f;
                item.stackable = false;
                item.rarity = TestRarity.Epic;
                item.tint = Color.red;
                item.offset = new Vector3(1.5f, 2f, -3.5f);
                item.tags = new List<string> { "Weapon", "Melee", "Rare" };
                item.ignoredField = "SECRET_SHOULD_NOT_APPEAR";

                string csv = ScriptableCsvExporter.ExportToCsvString(new ScriptableObject[] { item });

                StringAssert.Contains("id,Display Name,value,weight,stackable,rarity,tint,offset,tags", csv);
                StringAssert.DoesNotContain("ignoredField", csv);
                StringAssert.DoesNotContain("SECRET_SHOULD_NOT_APPEAR", csv);
                StringAssert.Contains("\"Iron, \"\"Long\"\" Blade\"", csv);
                StringAssert.Contains("#FF0000", csv);
                StringAssert.Contains("Weapon|Melee|Rare", csv);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(item);
            }
        }

        [Test]
        public void RoundTrip_ExportAssetsToCsv_ParseAndReimport_PreservesAllFieldValues()
        {
            ScriptableObjectGenerator.EnsureFolderExists(_tempSourceFolder);

            var sword = ScriptableObject.CreateInstance<TestItemSO>();
            sword.id = "sword_01";
            sword.displayName = "Sun, \"Flame\" Sword";
            sword.value = 1200;
            sword.weight = 3.75f;
            sword.stackable = false;
            sword.rarity = TestRarity.Epic;
            sword.tint = new Color(1f, 0.5f, 0f, 1f);
            sword.offset = new Vector3(1.25f, -2.5f, 4f);
            sword.tags = new List<string> { "Weapon", "Fire", "TwoHanded" };
            AssetDatabase.CreateAsset(sword, $"{_tempSourceFolder}/sword_01.asset");

            var potion = ScriptableObject.CreateInstance<TestItemSO>();
            potion.id = "potion_01";
            potion.displayName = "Elixir\nOf Life";
            potion.value = 75;
            potion.weight = 0.25f;
            potion.stackable = true;
            potion.rarity = TestRarity.Rare;
            potion.tint = Color.green;
            potion.offset = new Vector3(0f, 0.5f, 0f);
            potion.tags = new List<string> { "Consumable", "Healing" };
            AssetDatabase.CreateAsset(potion, $"{_tempSourceFolder}/potion_01.asset");

            AssetDatabase.SaveAssets();

            // 1. Export folder of ScriptableObjects to CSV
            int exportedRows = ScriptableCsvExporter.ExportFolderToCsvFile(
                typeof(TestItemSO),
                _tempSourceFolder,
                _tempCsvPath,
                includeSubfolders: false,
                options: new CsvExportOptions { ListSeparator = '|' });

            Assert.AreEqual(2, exportedRows);
            Assert.IsTrue(File.Exists(_tempCsvPath));

            // 2. Parse exported CSV with CsvParser
            SpreadsheetSheet parsed = CsvParser.ParseFile(_tempCsvPath);
            Assert.AreEqual(2, parsed.RowCount);
            Assert.AreEqual("id", parsed.Headers[0]);
            Assert.AreEqual("Display Name", parsed.Headers[1]);

            // 3. Re-import into a fresh folder using ScriptableObjectGenerator
            var mappings = FieldMappingUtility.AutoMapColumns(parsed.Headers, typeof(TestItemSO));
            string idCol = FieldMappingUtility.GuessIdColumn(parsed.Headers, typeof(TestItemSO));

            ImportReport report = ScriptableObjectGenerator.Execute(new ImportRequest
            {
                Sheet = parsed,
                TargetType = typeof(TestItemSO),
                OutputFolder = _tempReimportFolder,
                Mappings = mappings,
                IdColumnName = idCol,
                ListSeparator = '|',
                UpdateExisting = true
            });

            Assert.AreEqual(2, report.CreatedCount);
            Assert.AreEqual(0, report.ErrorCount);
            Assert.AreEqual(0, report.WarningCount);

            // 4. Verify every field matches original assets
            var reimportedSword = AssetDatabase.LoadAssetAtPath<TestItemSO>($"{_tempReimportFolder}/sword_01.asset");
            Assert.IsNotNull(reimportedSword);
            Assert.AreEqual(sword.id, reimportedSword.id);
            Assert.AreEqual(sword.displayName, reimportedSword.displayName);
            Assert.AreEqual(sword.value, reimportedSword.value);
            Assert.AreEqual(sword.weight, reimportedSword.weight, 0.0001f);
            Assert.AreEqual(sword.stackable, reimportedSword.stackable);
            Assert.AreEqual(sword.rarity, reimportedSword.rarity);
            Assert.AreEqual(sword.offset, reimportedSword.offset);
            Assert.AreEqual(sword.tint.r, reimportedSword.tint.r, 0.01f);
            Assert.AreEqual(sword.tint.g, reimportedSword.tint.g, 0.01f);
            Assert.AreEqual(sword.tint.b, reimportedSword.tint.b, 0.01f);
            CollectionAssert.AreEqual(sword.tags, reimportedSword.tags);

            var reimportedPotion = AssetDatabase.LoadAssetAtPath<TestItemSO>($"{_tempReimportFolder}/potion_01.asset");
            Assert.IsNotNull(reimportedPotion);
            Assert.AreEqual(potion.id, reimportedPotion.id);
            Assert.AreEqual(potion.displayName, reimportedPotion.displayName);
            Assert.AreEqual(potion.value, reimportedPotion.value);
            Assert.AreEqual(potion.weight, reimportedPotion.weight, 0.0001f);
            Assert.AreEqual(potion.stackable, reimportedPotion.stackable);
            Assert.AreEqual(potion.rarity, reimportedPotion.rarity);
            Assert.AreEqual(potion.tint, reimportedPotion.tint);
            Assert.AreEqual(potion.offset, reimportedPotion.offset);
            CollectionAssert.AreEqual(potion.tags, reimportedPotion.tags);
        }
    }
}
