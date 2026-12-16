// Pasty for Word. Reads the document inside Word, reduces it to labels, and sends only the labels to
// Pasty on this computer. The allow-list here must match WordSignals in Pasty.Core.
"use strict";

// Pasty listens on the first free port of these (must match OfficeBridgePolicy.Ports in Pasty.Core).
const PORTS = [29817, 29818, 29819];
const SCAN_EVERY_MS = 15000;
const RESEND_MS = 10 * 60 * 1000;   // under Pasty's 15-minute memory of Word labels (UsageTracker.OfficeFreshness)
const PING_EVERY_MS = 30000;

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
    const sentAt = new Map();   // signal -> when Pasty last heard it
    let current = [];           // what the document shows right now
    let startWords = null;
    let lastKey = "";
    let paused = localStorage.getItem("pasty.paused") === "1";
    let scanning = false;
    let pasty = null;   // base URL of the Pasty we found, e.g. "http://localhost:29817"

    /** Finds Pasty on one of its ports; remembers the one that answered. */
    async function findPasty() {
        for (const port of PORTS) {
            try {
                const response = await fetch(`http://localhost:${port}/office/ping`);
                if (response.ok) return `http://localhost:${port}`;
            } catch {
                // Not on this port.
            }
        }
        return null;
    }

    Office.onReady(async (info) => {
        if (info.host !== Office.HostType.Word) return;
        wireUi();
        await ping();
        setInterval(ping, PING_EVERY_MS);
        setInterval(scan, SCAN_EVERY_MS);
        scan();
    });

    async function scan() {
        if (paused || scanning) return;
        scanning = true;
        try {
            await Word.run(async (context) => {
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
                if (key !== lastKey) {
                    lastKey = key;
                    current = detect({
                        paragraphs: facts,
                        selectionInTable: !table.isNullObject,
                        trackedChanges: changes ? changes.items.length : 0,
                        startWords,
                    });
                }
                // Re-sent while it still applies, so a Pasty that restarted, or one holding tips back
                // for a while, still knows; Pasty forgets Word labels after 15 minutes.
                for (const signal of current) await send(signal);
            });
        } catch (error) {
            // An API this version of Word lacks, or the document is busy. Try again next time.
            console.debug("Pasty scan skipped:", error);
        } finally {
            scanning = false;
        }
    }

    /** Tells Pasty, again every RESEND_MS while it applies. Pasty decides whether and when to speak. */
    async function send(signal) {
        const last = sentAt.get(signal);
        if (last !== undefined && Date.now() - last < RESEND_MS) return;
        const first = last === undefined;
        sentAt.set(signal, Date.now());
        try {
            pasty ??= await findPasty();
            if (!pasty) throw new Error("Pasty not found");
            const response = await fetch(`${pasty}/office/signal`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ signal }),
            });
            if (!response.ok) throw new Error(`Pasty answered ${response.status}`);
            if (first) showNoticed(signal);
            setConnected(true);
        } catch {
            if (first) sentAt.delete(signal); else sentAt.set(signal, 0);   // try again next scan
            pasty = null;
            setConnected(false);
        }
    }

    async function ping() {
        try {
            if (pasty && (await fetch(`${pasty}/office/ping`)).ok) return setConnected(true);
        } catch {
            // Pasty moved or stopped; look again.
        }
        pasty = await findPasty();
        setConnected(pasty !== null);
    }

    // ------------------------------------------------------------------------ pane

    function wireUi() {
        const startup = document.getElementById("startup");
        Office.addin.getStartupBehavior()
            .then((behavior) => { startup.checked = behavior === Office.StartupBehavior.load; })
            .catch(() => { startup.disabled = true; });
        startup.addEventListener("change", () =>
            Office.addin.setStartupBehavior(startup.checked ? Office.StartupBehavior.load : Office.StartupBehavior.none));

        const pause = document.getElementById("pause");
        const render = () => {
            pause.textContent = paused ? "Resume noticing" : "Pause noticing";
            pause.classList.toggle("paused", paused);
        };
        pause.addEventListener("click", () => {
            paused = !paused;
            localStorage.setItem("pasty.paused", paused ? "1" : "0");
            if (!paused) { lastKey = ""; scan(); }
            render();
        });
        render();
    }

    function setConnected(ok) {
        const status = document.getElementById("connection");
        if (!status) return;
        status.textContent = ok
            ? "Connected to Pasty"
            : "Pasty isn't listening. Start Pasty, then turn on Tips and the Word add-in in its settings.";
        status.className = "status " + (ok ? "ok" : "off");
    }

    function showNoticed(signal) {
        const list = document.getElementById("noticed");
        if (!list) return;
        if (list.querySelector(".muted")) list.innerHTML = "";
        const item = document.createElement("li");
        item.textContent = `${LABELS[signal] ?? signal} (${new Date().toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })})`;
        list.prepend(item);
    }
}
