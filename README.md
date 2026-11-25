# ScriptableDataToolkit

Unified **Unity 6 (`6000.0+`)** zero-dependency Editor toolkit for end-to-end `ScriptableObject` data workflows — combining spreadsheet importing (`.csv`, `.tsv`, `.xlsx`), batch creation, cloning, bulk editing, batch renaming, C# class generation, and **SO-to-CSV round-trip export** in one modern UI Toolkit Data Workbench.

## Features

- **Spreadsheet Import (`.csv`, `.tsv`, `.xlsx`)**
  - Zero-dependency RFC 4180 CSV/TSV parser (delimiter auto-detection, quoted fields, escaped quotes, embedded newlines, UTF-8 BOM, comment rows, optional type-hint rows).
  - Zero-dependency pure C# OpenXML `.xlsx` parser (multi-sheet workbooks, shared strings, inline strings, booleans, numbers, Excel 1900/1904 date serials, cached formulas, sparse cells).
  - Automatic and manual column-to-field mapping with `[SpreadsheetColumn]`, `[SpreadsheetId]`, and `[SpreadsheetIgnore]` runtime attributes.
  - Extensible `ICellValueConverter` registry (primitives, `Nullable<T>`, enums & `[Flags]`, `Vector2/3/4`, `Vector2Int/3Int`, `Color/Color32`, `DateTime`, `Guid`, `T[]`, `List<T>`, and `UnityEngine.Object` asset resolution by path, GUID, `Resources`, or `AssetDatabase`).
  - Non-destructive `OneAssetPerRow` updates (preserving Unity GUIDs and scene/prefab references), optional orphan cleanup, and `SingleContainerAsset` database mode.
  - Reusable `SpreadsheetImportProfile` assets with optional `AssetPostprocessor` auto-reimport on file change.
- **Batch Create**
  - Create 1 or N in-memory `ScriptableObject` drafts with tokenized naming (`{type}`, `{index}`, `{00}`, `{000}`, `{name}`).
  - Edit serialized properties directly in cards, `Clone` entries, `Copy to All`, and export `.asset` files in one batch.
- **Bulk Edit & Rename + Round-Trip CSV Export**
  - Load existing `ScriptableObject` assets from any `Assets/` folder (with optional subfolders and live search).
  - Batch rename via Prefix, Suffix, Find/Replace, or Pattern Renumbering.
  - Propagate fields with `Copy to All`, ping assets, and commit edits with `Save & Rename All`.
  - **Export Loaded to CSV...**: Export any folder or loaded set of `ScriptableObject` assets to clean RFC 4180 CSV respecting `[SpreadsheetColumn]`, `[SpreadsheetId]`, and `[SpreadsheetIgnore]` for non-destructive round-tripping.
- **Class Generator**
  - Infer C# field types directly from loaded spreadsheets and generate ready-to-use `ScriptableObject` (and optional container database) `.cs` files.
- **Seamless Tab Handoffs**
  - Jump straight from Spreadsheet Import or Batch Create into Bulk Edit & Rename, or open an exported CSV directly in Spreadsheet Import.

## Quick Start

1. Open the workbench via **Tools > HaruChanZ64 > Assets > ScriptableDataToolkit > Data Workbench** (or right-click any `.csv`, `.tsv`, `.xlsx`, `ScriptableObject` `.cs` script, or `SpreadsheetImportProfile` in Project and choose **ScriptableDataToolkit > Open in Data Workbench...**).
2. Import the **Basic Data Workflow** sample from Unity Package Manager (`Samples~/BasicDataWorkflow`) for a ready-to-use `ItemData` class plus `Items.csv` and `Items.xlsx`.

## License

MIT License — see [LICENSE.md](LICENSE.md).
