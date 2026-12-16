// Pasty for Word. Reads the document inside Word and reduces it to labels; bridge.js sends only the
// labels to Pasty on this computer. The allow-list here must match WordSignals in Pasty.Core.
"use strict";

const LABELS = {
    "word.letter": "Looks like a letter",
    "word.long-no-headings": "Long document without headings",
    "word.manual-page-breaks": "Empty lines used as a page break",
    "word.fake-headings": "Bold lines used as headings",
    "word.table": "Working in a table",
    "word.words-1000": "Passed 1,000 words",
    "word.words-5000": "Passed 5,000 words",
    "word.words-10000": "Passed 10,000 words",
    "word.track-changes": "Lots of tracked changes",
};
const MILESTONES = [10000, 5000, 1000];

/**
 * The whole judgement, as a pure function of a few facts about the document (so it can be tested
 * without Word). Returns signal ids. Text is looked at here, in Word, and never leaves this function.
 * @param {{paragraphs: {text: string, heading: boolean, bold: boolean, inTable: boolean}[],
 *          selectionInTable: boolean, trackedChanges: number, startWords: number}} doc
 */
function detect(doc) {
    const signals = [];
    const paras = doc.paragraphs;
    const words = paras.reduce((n, p) => n + countWords(p.text), 0);
    const headings = paras.filter((p) => p.heading).length;

    const first = paras.find((p) => p.text.trim().length > 0);
    if (first && /^(dear\s+\S|to whom it may concern)/i.test(first.text.trim())) signals.push("word.letter");

    if (words >= 1500 && headings === 0) signals.push("word.long-no-headings");

    // Five or more empty paragraphs in a row, with writing after them: the Enter-key page break.
    let run = 0;
    for (const p of paras) {
        if (p.inTable) { run = 0; continue; }
        if (p.text.trim() === "") { run++; continue; }
        if (run >= 5) { signals.push("word.manual-page-breaks"); break; }
        run = 0;
    }

    const fakeHeadings = paras.filter((p) => {
        const t = p.text.trim();
        return !p.inTable && p.bold && t.length >= 2 && t.length <= 60 && !/[.!?:;,]$/.test(t);
    }).length;
    if (headings === 0 && fakeHeadings >= 3) signals.push("word.fake-headings");

    if (doc.selectionInTable) signals.push("word.table");

    // Milestones count only when crossed while writing, not when opening a long document.
    const milestone = MILESTONES.find((m) => words >= m && doc.startWords < m);
    if (milestone) signals.push(`word.words-${milestone}`);

    if (doc.trackedChanges >= 20) signals.push("word.track-changes");
    return signals;
}

function countWords(text) {
    const trimmed = text.trim();
    return trimmed === "" ? 0 : trimmed.split(/\s+/).length;
}

if (typeof module !== "undefined") module.exports = { detect, countWords };

// ---------------------------------------------------------------------------- in Word

if (typeof Office !== "undefined") {
    let startWords = null;
    let lastKey = "";

    startPasty({
        host: Office.HostType.Word,
        app: "Word",
        labels: LABELS,
        read: () => Word.run(async (context) => {
            const paragraphs = context.document.body.paragraphs;
            paragraphs.load("items/text,items/styleBuiltIn,items/tableNestingLevel,items/font/bold");
            const table = context.document.getSelection().parentTableOrNullObject;
            table.load("isNullObject");

            let changes = null;
            if (Office.context.requirements.isSetSupported("WordApi", "1.6")) {
                changes = context.document.body.getTrackedChanges();
                changes.load("items");
            }
            await context.sync();

            const facts = paragraphs.items.map((p) => ({
                text: p.text,
                heading: /^Heading[1-9]$/.test(p.styleBuiltIn),
                bold: p.font.bold === true,
                inTable: p.tableNestingLevel > 0,
            }));
            const words = facts.reduce((n, p) => n + countWords(p.text), 0);
            if (startWords === null) startWords = words;

            const key = `${words}:${facts.length}:${!table.isNullObject}:${changes ? changes.items.length : 0}`;
            if (key === lastKey) return null;
            lastKey = key;
            return detect({
                paragraphs: facts,
                selectionInTable: !table.isNullObject,
                trackedChanges: changes ? changes.items.length : 0,
                startWords,
            });
        }),
    });
}
