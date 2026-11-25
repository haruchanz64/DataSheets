using System;
using System.IO;
using ScriptableDataToolkit.Editor.Batch;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ScriptableDataToolkit.Tests
{
    public sealed class ScriptableBatchToolTests
    {
        private string _tempAssetFolder;

        [SetUp]
        public void SetUp()
        {
            var folderName = "_SDT_BatchTests_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var guid = AssetDatabase.CreateFolder("Assets", folderName);
            _tempAssetFolder = AssetDatabase.GUIDToAssetPath(guid);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempAssetFolder) && AssetDatabase.IsValidFolder(_tempAssetFolder))
            {
                AssetDatabase.DeleteAsset(_tempAssetFolder);
                AssetDatabase.Refresh();
            }
        }

        [Test]
        public void Naming_SanitizesFormatsAndAppliesRenameRules()
        {
            Assert.AreEqual("Unnamed", ScriptableBatchNaming.SanitizeFileName("   ... "));
            Assert.AreEqual("Sword_Tier_1", ScriptableBatchNaming.SanitizeFileName("Sword/Tier\\1"));
            Assert.AreEqual("Weapon_003", ScriptableBatchNaming.FormatName("{type}_{000}", "Weapon", 3));
            Assert.AreEqual(
                "PRE_IronBlade_V2",
                ScriptableBatchNaming.ApplyRenameRule("IronSword", prefix: "PRE_", suffix: "_V2", findText: "Sword", replaceText: "Blade"));
        }

        [Test]
        public void BatchCreateCloneCopyFieldsExportLoadAndRename_EndToEnd()
        {
            var batch = ScriptableBatchOperations.CreateBatch(typeof(BatchToolTestAsset), 2, "Item_{00}", startIndex: 1);
            Assert.AreEqual(2, batch.Count);
            Assert.AreEqual("Item_01", batch[0].AssetName);
            Assert.AreEqual("Item_02", batch[1].AssetName);

            ((BatchToolTestAsset)batch[0].Instance).power = 99;
            ((BatchToolTestAsset)batch[0].Instance).label = "Relic";
            batch[0].SerializedObject.Update();

            var copied = ScriptableBatchOperations.CopyFieldsFromSource(batch[0], batch);
            Assert.AreEqual(1, copied);
            Assert.AreEqual(99, ((BatchToolTestAsset)batch[1].Instance).power);

            var cloned = ScriptableBatchOperations.CloneWrapper(batch[0], "Item_03");
            Assert.AreEqual("Relic", ((BatchToolTestAsset)cloned.Instance).label);
            batch.Add(cloned);

            var exported = ScriptableBatchExporter.ExportAssets(batch, _tempAssetFolder);
            Assert.AreEqual(3, exported);

            foreach (var wrapper in batch)
            {
                wrapper.Dispose(destroyUnpersistedInstance: false);
            }

            // Load persisted assets back, modify and batch-rename them.
            var loaded = ScriptableBatchOperations.LoadExistingAssets(typeof(BatchToolTestAsset), _tempAssetFolder, includeSubfolders: false);
            Assert.AreEqual(3, loaded.Count);
            Assert.IsTrue(loaded[0].IsExistingAsset);

            loaded[0].AssetName = ScriptableBatchNaming.ApplyRenameRule(loaded[0].AssetName, prefix: "Renamed_");
            var result = ScriptableBatchOperations.ApplyChangesToExistingAssets(loaded);
            Assert.AreEqual(3, result.SavedCount);
            Assert.AreEqual(1, result.RenamedCount);
            Assert.IsTrue(File.Exists(Path.Combine(Directory.GetCurrentDirectory(), _tempAssetFolder, "Renamed_Item_01.asset")));

            foreach (var wrapper in loaded)
            {
                wrapper.Dispose(destroyUnpersistedInstance: false);
            }
        }
    }
}
