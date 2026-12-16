# Pasty for Excel

An add-in for Microsoft Excel that lets Pasty offer help that fits your spreadsheet: "It looks like you're
working with a list", XLOOKUP instead of VLOOKUP, frozen headings, and more.

**Your numbers never leave Excel.** The add-in reads the sheet you're on inside Excel and sends Pasty, running
on the same computer, only a short label such as `excel.vlookup`. Never values, text, formulas, sheet names or
file names. See [PRIVACY.md](../../PRIVACY.md).

Excel will say the add-in can read and change your workbook: Excel's API refuses add-ins that ask only to read
(`AccessDenied`), so the manifest asks for `ReadWriteDocument`. The add-in's code never writes anything.

## Set up

1. **In Pasty:** right-click Pasty → Settings → Awareness & privacy. Turn on **Suggest tips for my computer**,
   then **Excel add-in**.
2. **In Excel:** add the add-in from its manifest:
   `https://thestickybullgod.github.io/pasty-the-desktop-companion/office/excel/manifest.xml`
   - **Excel on the web, or Excel for Windows/Mac with a Microsoft 365 account:** Home → Add-ins → More Add-ins
     → My Add-ins → Upload My Add-in, then choose the downloaded `manifest.xml`.
   - **Excel for Windows without that option:** put `manifest.xml` in a shared folder, add the folder's network
     path under File → Options → Trust Center → Trust Center Settings → Trusted Add-in Catalogs (tick
     "Show in Menu"), restart Excel, then Home → Add-ins → Shared Folder.
3. Click **Pasty** on the Home tab (or find it under Home → **Add-ins** the first time). The pane should say
   **Connected to Pasty**. Tick **Open with this workbook** so it keeps noticing whenever
   that workbook opens, even with the pane closed (Office keeps this per saved workbook).

## What it notices

On the active sheet; formulas are only read on sheets up to 20,000 cells.

| Label | When |
|---|---|
| `excel.no-table` | 50+ rows and 2+ columns of data, and no table on the sheet |
| `excel.no-freeze` | 40+ rows and no frozen panes |
| `excel.vlookup` | A formula uses VLOOKUP |
| `excel.nested-if` | A formula has three or more IFs |
| `excel.merged-cells` | Merged cells on a sheet with 10+ rows |
| `excel.typed-numbers` | Three or more different formulas with a typed-in number like `*1.08` or `-250` |
| `excel.many-sheets` | 10 or more sheets in the workbook |

Each label is sent when it first applies, then every 10 minutes while it still does. Pasty decides whether and
when to say anything, with the same limits as its other tips.

## For developers

The add-in shares `../bridge.js` (finding Pasty, sending labels, the pane) with the Word add-in; `taskpane.js`
here holds only the detector. Tests: `node --test office-addin/excel/taskpane.test.js`. The label list must
match `ExcelSignals` in Pasty.Core; `ExcelAddinTests` checks it.
