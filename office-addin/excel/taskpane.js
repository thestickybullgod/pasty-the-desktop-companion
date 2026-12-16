// Pasty for Excel. Reads the active sheet inside Excel and reduces it to labels; ../bridge.js sends only
// the labels to Pasty on this computer. The allow-list here must match ExcelSignals in Pasty.Core.
"use strict";

const LABELS = {
    "excel.no-table": "Lots of data that isn't a table",
    "excel.no-freeze": "Long list with nothing frozen",
    "excel.vlookup": "VLOOKUP in formulas",
    "excel.nested-if": "Several IFs in one formula",
    "excel.merged-cells": "Merged cells",
    "excel.typed-numbers": "Numbers typed into formulas",
    "excel.many-sheets": "Lots of sheets",
};

/** Formulas are only read on sheets up to this size, so a huge sheet never slows Excel down. */
const MAX_CELLS = 20000;

/**
 * The whole judgement, as a pure function of a few facts about the active sheet (so it can be tested
 * without Excel). Returns signal ids. Formulas are looked at here, in Excel, and never leave this function.
 * @param {{rows: number, cols: number, tables: number, frozen: boolean, mergedCells: number,
 *          sheets: number, formulas: string[]}} sheet  formulas in R1C1 form, one per distinct formula
 */
function detect(sheet) {
    const signals = [];
    if (sheet.rows >= 50 && sheet.cols >= 2 && sheet.tables === 0) signals.push("excel.no-table");
    if (sheet.rows >= 40 && !sheet.frozen) signals.push("excel.no-freeze");

    const formulas = sheet.formulas.map(stripFormula);
    if (formulas.some((f) => /\bVLOOKUP\s*\(/.test(f))) signals.push("excel.vlookup");
    if (formulas.some((f) => (f.match(/\bIF\s*\(/g) ?? []).length >= 3)) signals.push("excel.nested-if");
    if (sheet.mergedCells > 0 && sheet.rows >= 10) signals.push("excel.merged-cells");
    if (formulas.filter(hasTypedNumber).length >= 3) signals.push("excel.typed-numbers");

    if (sheet.sheets >= 10) signals.push("excel.many-sheets");
    return signals;
}

/** Upper-cases, and drops text in quotes and R1C1 offsets like R[-100]C, which aren't typed-in numbers. */
function stripFormula(formula) {
    return formula.replace(/"[^"]*"/g, '""').replace(/\[-?\d+\]/g, "").toUpperCase();
}

/** A number of 3+ digits or with a decimal point, right after + - * / ^: =A1*1.08, =B2-250. */
function hasTypedNumber(formula) {
    return /[-+*/^]\s*(\d+\.\d+|\d{3,})(?![\d.]*[A-Z:!$])/.test(formula);
}

if (typeof module !== "undefined") module.exports = { detect, stripFormula, hasTypedNumber };

// ---------------------------------------------------------------------------- in Excel

if (typeof Office !== "undefined") {
    startPasty({
        host: Office.HostType.Excel,
        app: "Excel",
        labels: LABELS,
        read: () => Excel.run(async (context) => {
            const workbook = context.workbook;
            const sheet = workbook.worksheets.getActiveWorksheet();
            const used = sheet.getUsedRangeOrNullObject(true);
            used.load("rowCount,columnCount");
            const tables = sheet.tables.getCount();
            const sheets = workbook.worksheets.getCount();
            const frozen = sheet.freezePanes.getLocationOrNullObject();
            frozen.load("address");
            await context.sync();

            const facts = {
                rows: used.isNullObject ? 0 : used.rowCount,
                cols: used.isNullObject ? 0 : used.columnCount,
                tables: tables.value,
                frozen: !frozen.isNullObject,
                mergedCells: 0,
                sheets: sheets.value,
                formulas: [],
            };
            if (!used.isNullObject && facts.rows * facts.cols <= MAX_CELLS) {
                used.load("formulasR1C1");
                let merged = null;
                if (Office.context.requirements.isSetSupported("ExcelApi", "1.13")) {
                    merged = used.getMergedAreasOrNullObject();
                    merged.load("cellCount");
                }
                await context.sync();
                const distinct = new Set();
                for (const row of used.formulasR1C1)
                    for (const cell of row)
                        if (typeof cell === "string" && cell.startsWith("=")) distinct.add(cell);
                facts.formulas = [...distinct];
                facts.mergedCells = merged && !merged.isNullObject ? merged.cellCount : 0;
            }
            return detect(facts);
        }),
    });
}
