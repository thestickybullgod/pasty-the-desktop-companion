# Design: Pasty for Word

*Status: accepted (Office.js, hosted on GitHub Pages). Echoes the Office Assistant's Word days ("It looks like you're writing a letter")
without breaking Pasty's privacy promise.*

## Goal

While you write in Word, Pasty can tell what *kind* of writing it is (a letter, a long report with no
headings, a table) and offer the right help, in Pasty's voice, through the tips Pasty already has. All of
the reading happens inside Word. Pasty only ever learns a short label, never the text.

## Shape

```text
Word ── Pasty add-in (Office.js, runs inside Word)
          │  reads the document locally, reduces it to a signal id ("word.letter")
          │  POST http://localhost:29817/office/signal  {"signal":"word.letter"}
          ▼
Pasty ── OfficeBridge (loopback only, off unless "Word add-in" is on in Settings)
          │  accepts only signal ids from a fixed list; anything else is dropped
          ▼
        TipEngine: a rule per signal, with the usual pacing, "How did you know?", Not now, Never
```

### Why an Office.js add-in, not a COM/VSTO add-in

| | Office.js (proposed) | COM / VSTO |
|---|---|---|
| Runs in | Word for Windows, Mac and the web | Word for Windows only |
| Install | Office Add-ins store (AppSource) or a manifest | An installer with registry entries, outside the Microsoft Store |
| Language | TypeScript/JavaScript | C# (.NET Framework) |
| Can see | The document, through a sandboxed API | Everything in Word |

Office.js is the smaller, safer and more portable choice. Its cost: the add-in's files must be hosted over
HTTPS (see the decisions below).

### Staying loaded

An add-in normally runs only while its task pane is open. With the shared runtime
(`Office.addin.setStartupBehavior(load)`), the add-in keeps running in the background each time Word opens
a document, once the user ticks "Start with Word" in its pane. The pane itself shows what the add-in
noticed and has a pause button that mirrors Pasty's.

## Signals (computed inside Word, a few seconds after typing stops)

| Signal id | When | Pasty might say |
|---|---|---|
| `word.letter` | First paragraph starts with a greeting ("Dear …", "To whom it may concern") | "It looks like you're writing a letter. Would you like help? Mailings → Envelopes can print the address for you." |
| `word.long-no-headings` | 1,500+ words and no Heading styles | "Long document! Use Heading 1/2 styles and Word builds a table of contents and a navigation pane for free." |
| `word.manual-page-breaks` | 5+ empty paragraphs in a row | "Ctrl+Enter starts a new page. The Enter key thanks you." |
| `word.fake-headings` | Short bold lines used as headings, no Heading styles | "Those bold lines look like headings. Make them Heading styles and they'll show in the navigation pane." |
| `word.table` | The cursor is in a table | "In a table? Tab moves to the next cell, and Tab in the last cell adds a row." |
| `word.word-count` | Crosses 1,000 / 5,000 / 10,000 words | "1,000 words! Ctrl+Shift+G shows your word count anytime." (a celebration, not a tip) |
| `word.track-changes` | Track Changes is on and there are 20+ revisions | "Lots of changes. Review → Next walks through them one by one." |

The add-in sends nothing else: no text, file name, title, author or word list. Word counts are rounded to
the milestone.

## Privacy and security

- **Off by default** in Pasty: Settings → Awareness & privacy → *Word add-in*. The bridge doesn't listen
  until it's on, and it stops when observing is paused.
- **Loopback only** (`localhost`), fixed port, with no remote access.
- **Fixed list of signals.** The bridge ignores unknown ids and any extra fields, and never shows text that
  arrives over the wire. A rogue web page that found the port could at worst trigger one of these tips,
  paced like any other.
- **Origin check:** requests must come from the add-in's own HTTPS origin. Pasty answers the browser's
  private-network preflight only for that origin.
- **"How did you know?"** names the add-in and the signal, e.g. "The Pasty add-in in Word saw a greeting at
  the top of your document. It told me only 'letter'."
- PRIVACY.md gains a section for the add-in; it has its own small privacy statement for AppSource.

## Work

1. **Pasty side** (C#, testable without Word): `OfficeBridge` (HttpListener on localhost, origin check,
   preflight, allow-list), the `TipGroup.Office` group and setting, one `TipRule` per signal, settings card,
   privacy text, tests.
2. **Add-in** (`office-addin/`: manifest.xml, taskpane.html, taskpane.ts): the signal detectors, debounced
   on document changes; the shared runtime and "Start with Word"; a pane with status and pause.
3. **Hosting and distribution:** publish the add-in files over HTTPS, then sideload for testing, then submit
   to AppSource (Partner Center → Office add-ins).

## Decisions

1. **Approach:** Office.js.
2. **Hosting:** GitHub Pages from this repo (`office-addin/`, deployed by a workflow), origin
   `https://thestickybullgod.github.io`.
