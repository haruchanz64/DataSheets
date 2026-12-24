# DataSheets Architecture

`DataSheets` (`com.haruchanz64.data-sheets`) imports CSV, TSV, and XLSX spreadsheets into Unity `ScriptableObject` assets, supports batch creation and bulk editing, generates C# schema classes, and round-trips assets back to CSV.

## Assembly & Dependency Graph

```mermaid
flowchart TD
    Runtime["DataSheets.Runtime"]
    Editor["DataSheets.Editor (Editor-only)"]
    Tests["DataSheets.Editor.Tests (Editor-only)"]

    Editor --> Runtime
    Tests --> Runtime
    Tests --> Editor
```

| Assembly | Root Namespace | Platforms | References |
| --- | --- | --- | --- |
| `DataSheets.Runtime` | `DataSheets.Runtime` | All | None |
| `DataSheets.Editor` | `DataSheets.Editor` | `Editor` | `DataSheets.Runtime` |
| `DataSheets.Editor.Tests` | `DataSheets.Tests` | `Editor` | `UnityEngine.TestRunner`, `UnityEditor.TestRunner`, `DataSheets.Runtime`, `DataSheets.Editor` |

## Folder & Namespace Map

| Path | Responsibility |
| --- | --- |
| `Runtime/Attributes/` | Field attributes (`SpreadsheetColumnAttribute`, `SpreadsheetIgnoreAttribute`, `SpreadsheetIdAttribute`) usable on runtime `ScriptableObject` schemas. |
| `Editor/Parsers/` | Spreadsheet readers (`CsvParser`, `XlsxParser`, `SpreadsheetLoader`) producing normalized `SpreadsheetWorkbook` / `SpreadsheetSheet` models. |
| `Editor/Conversion/` | Typed cell conversion pipeline (`ICellValueConverter`, `CellConversionContext`, `ValueConverterRegistry`). |
| `Editor/Generation/` | Column-to-field mapping (`FieldMappingUtility`), C# class generation (`ScriptableObjectCodeGenerator`), and asset import/update execution (`ScriptableObjectGenerator`). |
| `Editor/Batch/` | Batch rename, wrapper inspection, bulk save, and export helpers (`ScriptableBatchOperations`, `ScriptableBatchExporter`, `ScriptableBatchNaming`, `ScriptableWrapper`). |
| `Editor/Export/` | Round-trip export (`ScriptableCsvExporter`, `CsvExportOptions`). |
| `Editor/Profiles/` | Saved import configs (`SpreadsheetImportProfile`) and `AssetPostprocessor` auto-reimport (`SpreadsheetAutoReimporter`). |
| `Editor/UI/` | UI Toolkit workbench (`ScriptableDataWorkbenchWindow`), `SpreadsheetImportProfileEditor`, and `QuickStartGuideWindow`. |
| `Samples~/BasicDataWorkflow/` | Sample `ItemData.cs` schema with `Items.csv` and `Items.xlsx`. |
| `Tests/Editor/` | `CsvParserTests`, `XlsxParserTests`, `ValueConverterAndGeneratorTests`, `ScriptableBatchToolTests`, `ScriptableCsvExporterTests`. |

## Core Execution Flow

1. `SpreadsheetLoader` selects `CsvParser` or `XlsxParser` based on file extension and parses the file into a `SpreadsheetWorkbook` with header rows and cell values.
2. `FieldMappingUtility` pairs spreadsheet columns to target `ScriptableObject` fields (honoring `SpreadsheetColumnAttribute`, `SpreadsheetIgnoreAttribute`, and `SpreadsheetIdAttribute`).
3. `ScriptableObjectGenerator` runs each cell through `ValueConverterRegistry` (`ICellValueConverter` implementations) and creates or updates assets according to `ImportOutputMode`, collecting diagnostics in `ImportReport`.
4. Optional `SpreadsheetImportProfile` assets persist column mappings and trigger `SpreadsheetAutoReimporter` when the source spreadsheet changes on disk.
5. `ScriptableCsvExporter` reverses the mapping to write existing assets back to CSV.

## Extension Points

- Implement `ICellValueConverter` and register it with `ValueConverterRegistry` to support custom structs, asset references, or enum aliases.
- Annotate `ScriptableObject` fields with `[SpreadsheetColumn]`, `[SpreadsheetId]`, and `[SpreadsheetIgnore]` to decouple spreadsheet headers from C# field names.

## Editor Tooling & Tests

- **Menu items:** `Tools/ScriptableObject Sheets/Data Workbench`, `Tools/ScriptableObject Sheets/Re-import All Profiles`, `Assets/ScriptableObject Sheets/Open in Data Workbench...`.
- **Tests:** `CsvParserTests`, `XlsxParserTests`, `ValueConverterAndGeneratorTests`, `ScriptableBatchToolTests`, `ScriptableCsvExporterTests`.
