// Tests for the Excel add-in's detector. Run: node --test office-addin/excel/taskpane.test.js
"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { detect, hasTypedNumber, stripFormula } = require("./taskpane.js");

const sheet = (facts) => ({ rows: 5, cols: 3, tables: 0, frozen: false, mergedCells: 0, sheets: 1, formulas: [], ...facts });

test("a small, tidy sheet says nothing", () => {
    assert.deepEqual(detect(sheet({})), []);
});

test("a long list that isn't a table, with nothing frozen", () => {
    assert.deepEqual(detect(sheet({ rows: 60 })), ["excel.no-table", "excel.no-freeze"]);
    assert.deepEqual(detect(sheet({ rows: 60, tables: 1, frozen: true })), []);
    assert.deepEqual(detect(sheet({ rows: 60, cols: 1, frozen: true })), []);   // one column is a list, not a table
});

test("VLOOKUP and nested IFs, but not inside quoted text", () => {
    assert.deepEqual(detect(sheet({ formulas: ["=VLOOKUP(RC1,Prices!C1:C2,2,FALSE)"] })), ["excel.vlookup"]);
    assert.deepEqual(detect(sheet({ formulas: ['="VLOOKUP("&RC1'] })), []);
    assert.deepEqual(detect(sheet({ formulas: ['=IF(RC1>90,"A",IF(RC1>80,"B",IF(RC1>70,"C","F")))'] })), ["excel.nested-if"]);
    assert.deepEqual(detect(sheet({ formulas: ['=IF(RC1>90,"A",IF(RC1>80,"B","F"))'] })), []);
});

test("merged cells only matter on a sheet with some data", () => {
    assert.deepEqual(detect(sheet({ rows: 12, mergedCells: 4 })), ["excel.merged-cells"]);
    assert.deepEqual(detect(sheet({ rows: 3, mergedCells: 4 })), []);
});

test("typed-in numbers: rates and amounts, not references, offsets or small counts", () => {
    for (const f of ["=RC2*1.08", "=RC2-250", "=SUM(R2C2:R10C2)/1000"]) assert.ok(hasTypedNumber(stripFormula(f)), f);
    for (const f of ["=RC2+1", "=R100C2*2", "=R[-100]C+RC[-200]", '="Order 1234"&RC1', "=DATE(2024,1,1)", "=SUM(R2C2:R100C2)"])
        assert.ok(!hasTypedNumber(stripFormula(f)), f);
    assert.deepEqual(detect(sheet({ formulas: ["=RC2*1.08", "=RC3*1.08", "=RC4-250"] })), ["excel.typed-numbers"]);
    assert.deepEqual(detect(sheet({ formulas: ["=RC2*1.08", "=RC3*1.08"] })), []);   // two is a coincidence
});

test("lots of sheets", () => {
    assert.deepEqual(detect(sheet({ sheets: 12 })), ["excel.many-sheets"]);
});
