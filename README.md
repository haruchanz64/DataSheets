# DataSheets

Unity Editor UI Toolkit tool for importing CSV, TSV, and XLSX spreadsheets into `ScriptableObject` assets, generating C# schema classes, batch-editing assets, and exporting existing assets back to CSV.

## Features

- **Spreadsheet parsing (`CsvParser`, `XlsxParser`, `SpreadsheetLoader`):** Reads CSV, TSV, and XLSX files into normalized `SpreadsheetWorkbook` / `SpreadsheetSheet` models.
- **Typed conversion (`ValueConverterRegistry`, `ICellValueConverter`):** Converts spreadsheet cells into Unity primitives, enums, and asset references with structured diagnostics (`ImportReport`).
- **Schema codegen & import (`ScriptableObjectCodeGenerator`, `ScriptableObjectGenerator`):** Generate C# `ScriptableObject` classes from headers or import/update assets directly via `FieldMappingUtility`.
- **Runtime attributes (`DataSheets.Runtime`):** Annotate fields with `[SpreadsheetColumn]`, `[SpreadsheetId]`, and `[SpreadsheetIgnore]`.
- **Profiles & auto-reimport (`SpreadsheetImportProfile`, `SpreadsheetAutoReimporter`):** Persist import settings and automatically re-import assets when spreadsheets change.
- **Batch tools & round-trip export (`ScriptableBatchOperations`, `ScriptableCsvExporter`):** Bulk rename/edit/save assets and export them back to CSV.

## Requirements

- Unity `6000.0` or newer
- Zero external package dependencies

## Installation

### Unity Package Manager (Git URL)

```text
https://github.com/haruchanz64/DataSheets.git
```

### Local package (`Packages/manifest.json`)

```json
{
  "dependencies": {
    "com.haruchanz64.data-sheets": "file:../Plugins/DataSheets"
  },
  "testables": [
    "com.haruchanz64.data-sheets"
  ]
}
```

## Quick start

1. Open **Tools > ScriptableObject Sheets > Data Workbench**.
2. Load a CSV, TSV, or XLSX file (or import the **BasicDataWorkflow** sample from Package Manager to test with `Items.csv` / `Items.xlsx` and `ItemData.cs`).
3. Map columns to fields (or generate a new `ScriptableObject` class) and run import.
4. Save a `SpreadsheetImportProfile` to enable **Tools > ScriptableObject Sheets > Re-import All Profiles** and automatic re-imports.

## Architecture & Codebase Guide

See [Documentation~/ARCHITECTURE.md](Documentation~/ARCHITECTURE.md) for the assembly layout, folder map, import/export pipeline, extension points, and test suite.

## License

MIT — see [LICENSE.md](LICENSE.md).
