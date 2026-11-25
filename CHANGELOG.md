# Changelog

All notable changes to **ScriptableDataToolkit** will be documented in this file.

## [1.0.0] - 2026-11-25

### Added
- Initial unified Unity 6 (`6000.0`) release merging spreadsheet import (`CSV`/`TSV`/`XLSX`), batch creation, cloning, bulk editing, batch renaming, and C# `ScriptableObject` class generation.
- New UI Toolkit **Data Workbench** (`Tools > HaruChanZ64 > Assets > ScriptableDataToolkit > Data Workbench`) with 4 tabs (`Spreadsheet Import`, `Batch Create`, `Bulk Edit & Rename`, `Class Generator`) and seamless workflow handoffs.
- New **SO-to-CSV Round-Trip Export** (`ScriptableCsvExporter`) respecting `[SpreadsheetColumn]`, `[SpreadsheetId]`, and `[SpreadsheetIgnore]` attributes for non-destructive re-importing.
- Reusable `SpreadsheetImportProfile` assets with `SpreadsheetAutoReimporter` (`AssetPostprocessor`) and custom Inspector.
- `BasicDataWorkflow` sample (`ItemData.cs`, `Items.csv`, `Items.xlsx`) and full NUnit EditMode test suite.
