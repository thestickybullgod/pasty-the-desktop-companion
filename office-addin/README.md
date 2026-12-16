# Pasty for Word

(Looking for Excel? See [excel/README.md](excel/README.md).)

An add-in for Microsoft Word that lets Pasty offer help that fits what you're writing: "It looks like
you're writing a letter", tips for long documents, tables and tracked changes, and a cheer at 1,000 words.

**Your text never leaves Word.** The add-in reads the document inside Word and sends Pasty, running on the
same computer, only a short label such as `word.letter`. See [the design](../docs/WORD-ADDIN.md) and
[PRIVACY.md](../PRIVACY.md).

## Set up

1. **In Pasty:** right-click Pasty → Settings → Awareness & privacy. Turn on **Suggest tips for my computer**,
   then **Word add-in**.
2. **In Word:** add the add-in from its manifest:
   `https://thestickybullgod.github.io/pasty-the-desktop-companion/office/manifest.xml`
   - **Word on the web, or Word for Windows/Mac with a Microsoft 365 account:** Home → Add-ins → More Add-ins
     → My Add-ins → Upload My Add-in, then choose the downloaded `manifest.xml`.
   - **Word for Windows without that option:** put `manifest.xml` in a shared folder, add the folder's network
     path under File → Options → Trust Center → Trust Center Settings → Trusted Add-in Catalogs (tick
     "Show in Menu"), restart Word, then Home → Add-ins → Shared Folder.
3. Click **Pasty** on the Home tab. In newer versions of Word it may only be listed under
   Home → **Add-ins** until you open it once. The pane should say **Connected to Pasty**. Tick **Open with this document** so it
   keeps noticing whenever that document opens, even with the pane closed. Office keeps this setting per
   document, and only for saved documents.

## What it notices

| Label | When |
|---|---|
| `word.letter` | The first paragraph starts "Dear …" or "To whom it may concern" |
| `word.long-no-headings` | 1,500+ words and no Heading styles |
| `word.manual-page-breaks` | Five or more empty paragraphs in a row, with writing after them |
| `word.fake-headings` | Three or more short bold lines, and no Heading styles |
| `word.table` | The cursor is in a table |
| `word.words-1000`, `-5000`, `-10000` | The word count passes a milestone while you write |
| `word.track-changes` | 20 or more tracked changes |

Each label is sent when it first applies, then every 10 minutes while it still does. Pasty decides whether and when to say anything, with the
same limits as its other tips, and its "How did you know?" button names the label. Use **Pause noticing** in the
pane, or pause observing in Pasty, to stop it.

## Development

- `node --test office-addin/taskpane.test.js` runs the detection tests (no Word needed).
- Pasty accepts requests only from `https://thestickybullgod.github.io` and `https://localhost:3000` (Office's
  local dev server), on `http://localhost:29817` (or 29818, 29819 if that port is taken). The signal list in `taskpane.js` must match `WordSignals` in
  Pasty.Core; a test checks this.
- Pushing changes here to `main` deploys to GitHub Pages
  ([workflow](../.github/workflows/office-addin-pages.yml)).
