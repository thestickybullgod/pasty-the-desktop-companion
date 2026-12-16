// Shared by Pasty for Word and Pasty for Excel. Finds Pasty on this computer, sends it labels (never
// content), and runs the pane: connection status, what was noticed, Start with Office, Pause.
"use strict";

// Pasty listens on the first free port of these (must match OfficeBridgePolicy.Ports in Pasty.Core).
const PORTS = [29817, 29818, 29819];
const SCAN_EVERY_MS = 15000;
const RESEND_MS = 10 * 60 * 1000;   // under Pasty's 15-minute memory of Office labels (UsageTracker.OfficeFreshness)
const PING_EVERY_MS = 30000;

/**
 * Starts an add-in.
 * @param {{host: string, app: string, labels: Record<string, string>, read: () => Promise<string[] | null>}} addin
 *   read() looks at the document inside Office and returns the labels that apply now, or null for "unchanged".
 */
function startPasty(addin) {
    const sentAt = new Map();   // label -> when Pasty last heard it
    const listed = new Set();   // labels already in the pane's "What I noticed"
    const pauseKey = addin.app === "Word" ? "pasty.paused" : `pasty.paused.${addin.app.toLowerCase()}`;
    let paused = localStorage.getItem(pauseKey) === "1";
    let current = [];           // the labels that apply right now
    let scanning = false;
    let pasty = null;           // base URL of the Pasty we found, e.g. "http://localhost:29817"
    let instance = null;        // which run of Pasty that is; new each time Pasty starts

    /** Pings Pasty at a base URL. True if it answered; a restarted Pasty gets every label again. */
    async function checkIn(base) {
        const response = await fetch(`${base}/office/ping`);
        if (!response.ok) return false;
        const answer = await response.json().catch(() => ({}));
        if (answer.instance && instance && answer.instance !== instance) {
            sentAt.clear();     // this Pasty has never heard them
            setTimeout(scan, 0);
        }
        instance = answer.instance ?? instance;
        return true;
    }

    /** Finds Pasty on one of its ports; remembers the one that answered. */
    async function findPasty() {
        for (const port of PORTS) {
            try {
                if (await checkIn(`http://localhost:${port}`)) return `http://localhost:${port}`;
            } catch {
                // Not on this port.
            }
        }
        return null;
    }

    Office.onReady(async (info) => {
        if (info.host !== addin.host) return;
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
            const found = await addin.read();
            if (found) {
                current = found;
                // Labels that no longer apply: tell Pasty they're gone, then leave the pane.
                for (const label of [...listed]) {
                    if (!found.includes(label)) {
                        if (sentAt.has(label)) await sendGone(label);   // only if Pasty had heard it
                        unlist(label);
                        sentAt.delete(label);
                    }
                }
            }
            showProblem(null);
            // Re-sent while it still applies, so a Pasty that restarted, or one holding tips back
            // for a while, still knows.
            for (const label of current) await send(label);
        } catch (error) {
            // An API this version of Office lacks, or the document is busy. Try again next time.
            console.debug("Pasty scan skipped:", error);
            showProblem(error);
        } finally {
            scanning = false;
        }
    }

    /** Tells Pasty, again every RESEND_MS while it applies. Pasty decides whether and when to speak. */
    async function send(label) {
        const last = sentAt.get(label);
        if (last !== undefined && Date.now() - last < RESEND_MS) return;
        const first = last === undefined;
        sentAt.set(label, Date.now());
        try {
            pasty ??= await findPasty();
            if (!pasty) throw new Error("Pasty not found");
            const response = await fetch(`${pasty}/office/signal`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ signal: label }),
            });
            if (!response.ok) throw new Error(`Pasty answered ${response.status}`);
            showNoticed(label);
            setConnected(true);
        } catch {
            if (first) sentAt.delete(label); else sentAt.set(label, 0);   // try again next scan
            pasty = null;
            setConnected(false);
        }
    }

    /** Tells Pasty a label no longer applies. Swallows failures: Pasty forgets after 15 minutes anyway. */
    async function sendGone(label) {
        try {
            pasty ??= await findPasty();
            if (!pasty) return;
            await fetch(`${pasty}/office/signal`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ signal: label, gone: true }),
            });
        } catch {
            // Pasty might be gone or busy; it'll forget on its own.
        }
    }

    async function ping() {
        try {
            if (pasty && (await checkIn(pasty))) return setConnected(true);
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
        pause.addEventListener("click", async () => {
            paused = !paused;
            localStorage.setItem(pauseKey, paused ? "1" : "0");
            if (paused) {
                // Send "gone" for all current labels so Pasty stops considering them.
                for (const label of listed) await sendGone(label);
            } else {
                scan();
            }
            render();
        });
        render();
    }

    function setConnected(ok) {
        const status = document.getElementById("connection");
        if (!status) return;
        status.textContent = ok
            ? "Connected to Pasty"
            : `Pasty isn't listening. Start Pasty, then turn on Tips and the ${addin.app} add-in in its settings.`;
        status.className = "status " + (ok ? "ok" : "off");
    }

    /** Shows why the last look at the document failed (an Office API error), or clears it. */
    function showProblem(error) {
        let note = document.getElementById("problem");
        if (!error) { if (note) note.remove(); return; }
        if (!note) {
            note = document.createElement("p");
            note.id = "problem";
            note.className = "small muted";
            document.getElementById("noticed")?.after(note);
        }
        const code = error.code ? `${error.code}: ` : "";
        const where = error.debugInfo?.errorLocation ? ` (${error.debugInfo.errorLocation})` : "";
        note.textContent = `Couldn't read this ${addin.app === "Word" ? "document" : "sheet"}: ${code}${error.message ?? error}${where}`;
    }

    function unlist(label) {
        listed.delete(label);
        document.querySelector(`#noticed li[data-label="${label}"]`)?.remove();
        const list = document.getElementById("noticed");
        if (list && !list.children.length)
            list.innerHTML = `<li class="muted">Nothing right now. Keep ${addin.app === "Word" ? "writing" : "working"}!</li>`;
    }

    function showNoticed(label) {
        const list = document.getElementById("noticed");
        if (!list || listed.has(label)) return;
        listed.add(label);
        if (list.querySelector(".muted")) list.innerHTML = "";
        const item = document.createElement("li");
        item.dataset.label = label;
        item.textContent = `${addin.labels[label] ?? label} (${new Date().toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })})`;
        list.prepend(item);
    }
}
