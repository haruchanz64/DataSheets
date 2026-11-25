using System.Collections.Generic;
using ScriptableDataToolkit.Attributes;
using UnityEngine;

namespace ScriptableDataToolkit.Samples
{
    /// <summary>
    /// Sample item rarity tiers demonstrating case-insensitive enum conversion from spreadsheet cells.
    /// </summary>
    public enum ItemRarity
    {
        /// <summary>Standard everyday item tier.</summary>
        Common,
        /// <summary>Moderately scarce item tier.</summary>
        Uncommon,
        /// <summary>High-value item tier.</summary>
        Rare,
        /// <summary>Very rare item tier.</summary>
        Epic,
        /// <summary>Top-tier unique item rarity.</summary>
        Legendary
    }

    /// <summary>
    /// Sample <see cref="ScriptableObject"/> demonstrating attribute mapping, batch creation, bulk editing,
    /// spreadsheet import (<c>Items.csv</c> / <c>Items.xlsx</c>), and round-trip CSV export.
    /// </summary>
    [CreateAssetMenu(fileName = "ItemData", menuName = "ScriptableDataToolkit/Samples/Item Data")]
    public class ItemData : ScriptableObject
    {
        /// <summary>Unique item identifier used as the generated asset filename.</summary>
        [SpreadsheetId]
        public string id;

        /// <summary>Human-readable name mapped from the <c>"Display Name"</c> spreadsheet column.</summary>
        [SpreadsheetColumn("Display Name")]
        public string displayName;

        /// <summary>Item flavor text or tooltip description.</summary>
        [TextArea(2, 4)]
        public string description;

        /// <summary>Base purchase or sell price in gold.</summary>
        [Min(0)]
        public int goldValue;

        /// <summary>Item weight in inventory units.</summary>
        public float weight;

        /// <summary>Whether multiple copies of the item can occupy one inventory slot.</summary>
        public bool stackable;

        /// <summary>Item rarity tier parsed into <see cref="ItemRarity"/>.</summary>
        public ItemRarity rarity;

        /// <summary>UI icon tint color parsed from a hex or RGBA string.</summary>
        public Color tintColor = Color.white;

        /// <summary>Pipe-delimited category tags (e.g., <c>Weapon|Melee</c>).</summary>
        public List<string> tags = new List<string>();
    }
}
