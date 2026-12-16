# Privacy Policy: Pasty the Desktop Companion

*Effective December 15, 2026. Published by Planet Archives.*

Pasty is a desktop companion that runs on your computer. It was designed to work fully offline and to
observe nothing unless you ask it to. This policy explains exactly what Pasty does with information.

## The short version

- **Planet Archives collects nothing.** Pasty has no accounts, analytics, telemetry, ads or tracking,
  and it never sends anything to us.
- **Everything stays on your computer** unless you choose an online AI brain. Then, what you type into
  Pasty's ask box goes to the AI provider you picked.
- **Awareness features and tips are off by default.** If you turn them on, Pasty reduces what it notices to a
  category or a count on the spot and never stores or sends the underlying data. You can pause all of it at
  any time, and a small eye beside Pasty shows whenever it is observing anything.

## What Pasty stores on your computer

| What | Where | Why |
|---|---|---|
| Your settings (position, size, personality, chosen brain, model names) | `settings.json` in Pasty's app data folder | So Pasty remembers your preferences |
| AI API keys, if you add one | Encrypted with Windows DPAPI (Windows) or your desktop keyring (Linux), referenced from settings | So Pasty can use the AI provider you chose |
| Reminders you set | `reminders.json` in the same folder; each one is removed once it has been delivered | So reminders survive a restart |
| Tip history, if you turn tips on: which tips were shown and when, which you snoozed or muted | `tips.json` in the same folder | So tips don't repeat and "Never this tip" sticks. It holds tip names and times only, never what Pasty observed |
| Error and shutdown logs | `pasty-errors.log`, `pasty.log` in the same folder | Troubleshooting; they contain technical details, not your conversations |

These files never leave your computer. Uninstalling Pasty and deleting its app data folder removes them.

## Optional awareness features (off by default)

- **App awareness:** when enabled, Pasty checks which program is in the foreground and reduces its
  process name to a category such as "code editor" or "browser". It never reads window titles or
  content. The category is used only for Pasty's local remarks, unless you also turn on
  *Share context with AI* (below).
- **Clipboard reactions:** when enabled, Pasty notices when you copy text and classifies it in memory
  as a category such as "a link" or "code". The text itself is discarded immediately. It is never
  stored, logged, or sent anywhere, including to AI providers.

## Optional tips (off by default)

When you turn on *Suggest tips for my computer* (Settings → Awareness & privacy), Pasty now and then
suggests a setting or shortcut. Each tip has a **How did you know?** button that names exactly what it
was based on. Tips use only the signal groups you leave on:

- **System health:** free space on your system drive, whether Storage Sense is on (Windows), time since the
  last restart, whether an installed update is waiting for a restart, and how many apps start when you sign
  in (counted from the startup lists; Pasty doesn't record which apps they are).
- **Battery:** battery level, whether you're plugged in, and whether energy saver is on (Windows).
- **Work habits:** how often you switch between *kinds* of app, how long one kind of app has been in front,
  and how many times you copied something, plus whether clipboard history and Do Not Disturb are on.
  These counts come only from app awareness and clipboard reactions (above), so they need those switched on
  too. They cover the last hour, are kept in memory only, and are erased when you switch habits or the
  underlying feature off, or pause observing.

System state is read from operating-system settings and counters every five minutes, only for the
groups you enabled. Pasty never reads files, documents, window titles, web pages or keystrokes for tips,
and tips are never sent to an AI provider or anywhere else. Buttons on a tip only open the relevant
Windows Settings page or folder; Pasty never changes a setting itself. Plugins you enable can add tip text
for apps, but they are never told what you do or which tips are shown.

## Optional Word add-in (off by default)

*Pasty for Word* is a separate, optional add-in for Microsoft Word. When you install it and turn on
*Word add-in* in Pasty's settings:

- **The add-in reads the open document inside Word** to notice its shape: whether it starts with a greeting
  such as "Dear", whether it uses Heading styles, runs of empty lines, short bold lines, whether the cursor is
  in a table, the word count, and the number of tracked changes.
- **It sends Pasty only a label** from a fixed list (for example `word.letter` or `word.words-1000`), to Pasty
  running on the same computer (`localhost`). It never sends document text, titles, file names or authors, and
  Pasty rejects anything that isn't on the list.
- **Nothing goes anywhere else.** The add-in's files are served from GitHub Pages
  (`thestickybullgod.github.io`), and Word loads Microsoft's Office.js library, as for every Office add-in; neither
  receives anything about your document. Planet Archives receives nothing.
- Pasty keeps the labels in memory for 15 minutes, only to decide on a tip. They are never written to disk.
- *Pause noticing* in the add-in's pane, *Pause observing* in Pasty, or switching *Word add-in* off stops it.

## Optional Excel add-in (off by default)

*Pasty for Excel* is a separate, optional add-in for Microsoft Excel. When you install it and turn on
*Excel add-in* in Pasty's settings:

- **The add-in reads the active sheet inside Excel** to notice its shape: how many rows and columns of data it
  has, whether it has a table, frozen panes or merged cells, how many sheets the workbook has, and which functions
  its formulas use (such as VLOOKUP or nested IFs) and whether they contain typed-in numbers. Formulas are only
  read on sheets of up to 20,000 cells.
- **It sends Pasty only a label** from a fixed list (for example `excel.vlookup` or `excel.no-table`), to Pasty
  running on the same computer (`localhost`). It never sends cell values, text, formulas, sheet names, file names
  or authors, and Pasty rejects anything that isn't on the list.
- **It never changes your workbook.** Excel only lets add-ins use its reading commands if they ask for
  "read and write" access, so Excel lists that permission when you install it; the add-in's code only reads.
- **Nothing goes anywhere else.** The add-in is served from GitHub Pages and loads Microsoft's Office.js, as
  described for the Word add-in; neither receives anything about your workbook. Planet Archives receives nothing.
- Pasty keeps the labels in memory for 15 minutes, only to decide on a tip. They are never written to disk.
- *Pause noticing* in the add-in's pane, *Pause observing* in Pasty, or switching *Excel add-in* off stops it.
  Each add-in's labels are used only while its own switch is on.

**Pausing:** *Pause observing* (from Pasty's menu, Settings, the eye beside Pasty, or an optional shortcut)
stops app awareness, clipboard reactions, system checks and the Word and Excel add-in bridge at once, for an hour or until the next
morning, without changing your choices.

## Optional AI brains

Pasty's built-in offline brain sends nothing anywhere. If you choose an AI brain in Settings → Brain:

- **What is sent:** the text you type into Pasty's ask box, the earlier messages of the current
  conversation (so the AI has context), and Pasty's personality instructions. If you turn on
  *Share context with AI*, the current app category (e.g. "spreadsheet") and the time are included too.
- **What is never sent:** clipboard contents, window titles, files, or anything Pasty says on its own
  (idle remarks, pokes, easter eggs, context reactions).
- **Who receives it:** only the provider you selected, under that provider's own privacy policy and terms:
  Anthropic (Claude), GitHub (Copilot / GitHub Models), OpenAI (ChatGPT), Google (Gemini), or the
  endpoint you configure (Custom). **Ollama** runs on your own computer, so nothing leaves it unless you
  point it at another machine.
- **Conversation history** is kept in memory only, for at most 30 minutes of inactivity, and is never
  written to disk.

## Children

Pasty does not knowingly collect information from anyone, including children. Online AI brains are
operated by third parties with their own age requirements; parents can keep Pasty on its offline brain.

## Changes

If this policy changes, the updated version will be published at
https://github.com/thestickybullgod/pasty-the-desktop-companion/blob/main/PRIVACY.md with a new
effective date.

## Contact

Questions about privacy: **support@planetarchives.org**
