using System.Collections.Generic;
using Haru.DataSheets.Attributes;
using UnityEngine;

namespace Haru.DataSheets.Tests
{
    public enum TestRarity
    {
        Common,
        Rare,
        Epic
    }

    public sealed class TestItemSO : ScriptableObject
    {
        [SpreadsheetId]
        public string id;
        [SpreadsheetColumn("Display Name")]
        public string displayName;
        public int value;
        public float weight;
        public bool stackable;
        public TestRarity rarity;
        public Color tint;
        public Vector3 offset;
        public List<string> tags;
        [SpreadsheetIgnore]
        public string ignoredField = "ShouldNotExport";
    }
}
