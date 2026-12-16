// Run with: node --test office-addin/taskpane.test.js
"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { detect } = require("./taskpane.js");

const p = (text, extra = {}) => ({ text, heading: false, bold: false, inTable: false, ...extra });
const doc = (paragraphs, extra = {}) => ({ paragraphs, selectionInTable: false, trackedChanges: 0, startWords: 0, ...extra });
const words = (n) => Array(n).fill("word").join(" ");

test("a letter starts with a greeting", () => {
    assert.ok(detect(doc([p(""), p("Dear Ms. Rivera,"), p("Thank you for…")])).includes("word.letter"));
    assert.ok(detect(doc([p("To whom it may concern:")])).includes("word.letter"));
    assert.ok(!detect(doc([p("Dearly beloved, we are gathered")])).includes("word.letter"));
    assert.ok(!detect(doc([p("Meeting notes"), p("Dear Ms. Rivera said hi")])).includes("word.letter"));
});

test("long documents without headings", () => {
    assert.ok(detect(doc([p(words(1600))])).includes("word.long-no-headings"));
    assert.ok(!detect(doc([p("Intro", { heading: true }), p(words(1600))])).includes("word.long-no-headings"));
    assert.ok(!detect(doc([p(words(800))])).includes("word.long-no-headings"));
});

test("enter-key page breaks need writing after them", () => {
    const blanks = Array(6).fill(0).map(() => p(""));
    assert.ok(detect(doc([p("Chapter one"), ...blanks, p("Chapter two")])).includes("word.manual-page-breaks"));
    assert.ok(!detect(doc([p("The end"), ...blanks])).includes("word.manual-page-breaks"));
    assert.ok(!detect(doc([p("a"), p(""), p(""), p("b")])).includes("word.manual-page-breaks"));
});

test("bold lines used as headings", () => {
    const fake = [p("Introduction", { bold: true }), p(words(50)), p("Method", { bold: true }), p(words(50)), p("Results", { bold: true })];
    assert.ok(detect(doc(fake)).includes("word.fake-headings"));
    assert.ok(!detect(doc([...fake, p("Real", { heading: true })])).includes("word.fake-headings"));
    // Bold sentences aren't headings.
    assert.ok(!detect(doc([p("Note this.", { bold: true }), p("And this.", { bold: true }), p("Also this.", { bold: true })])).includes("word.fake-headings"));
});

test("tables and tracked changes", () => {
    assert.ok(detect(doc([p("x")], { selectionInTable: true })).includes("word.table"));
    assert.ok(detect(doc([p("x")], { trackedChanges: 25 })).includes("word.track-changes"));
    assert.ok(!detect(doc([p("x")], { trackedChanges: 3 })).includes("word.track-changes"));
});

test("word milestones only when crossed during the session", () => {
    assert.deepStrictEqual(detect(doc([p(words(1200))], { startWords: 900 })).filter((s) => s.startsWith("word.words")), ["word.words-1000"]);
    assert.deepStrictEqual(detect(doc([p(words(5200))], { startWords: 900 })).filter((s) => s.startsWith("word.words")), ["word.words-5000"]);
    assert.deepStrictEqual(detect(doc([p(words(1200))], { startWords: 1100 })).filter((s) => s.startsWith("word.words")), []);
});

test("only known labels ever come out", () => {
    const known = new Set(["word.letter", "word.long-no-headings", "word.manual-page-breaks", "word.fake-headings", "word.table",
        "word.words-1000", "word.words-5000", "word.words-10000", "word.track-changes"]);
    const everything = doc([p("Dear Sam,"), p(words(12000)), ...Array(6).fill(0).map(() => p("")), p("Hi", { bold: true }),
        p("Yo", { bold: true }), p("Ok", { bold: true })], { selectionInTable: true, trackedChanges: 99 });
    for (const signal of detect(everything)) assert.ok(known.has(signal), signal);
});
