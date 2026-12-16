# Architecture

```
src/
  Pasty.Core/           net10.0, no UI, no OS calls: Pasty's mind
    Personality/        lines, shuffle bags, PersonalityEngine (what to say, when)
    Seasons/            SeasonCalendar, Halloween Edition lines
    Animation/          PastyAnimator → PastyPose (procedural, framework-agnostic)
    Brains/             IPastyBrain, OfflineBrain, PastyConversation (routing + fallback)
    Commands/           slash-command registry
    Context/            IContextSource, ContextHub (consent chokepoint), classifiers
    Tips/               TipCatalog (rules as data), TipEngine (pacing), UsageTracker, SystemSnapshot,
                        AppTipLibrary (per-app tip packs, /tip, plugin packs)
    Platform/           IPlatformServices: what the OS must provide
    Plugins/            IPastyPlugin, loader, built-in commands (written as a plugin)
    Settings/           PastySettings, SettingsStore (JSON)
  Pasty.Brains.Claude/  optional AI brain (official Anthropic SDK)
  Pasty.Desktop/        Avalonia UI for Windows + Linux
    Character/          PastyAvatar (vector art), BubbleWindow
    Platform/           WindowsPlatform (Win32), LinuxPlatform (X11/libXss, XDG, libsecret)
    Services/           context sources, presence monitor
    PastyCompanion.cs   composition root: Pasty's "will"
tests/Pasty.Core.Tests  xUnit
packaging/              publish script, Linux installer
assets/                 icons, generated from the artwork by `Pasty --export-icons assets`
```

## Principles

**Offline first.** Everything in Pasty.Core works with no network. An AI brain is an optional
`IPastyBrain`. `PastyConversation` runs slash commands and easter eggs before any brain, and falls back
to `OfflineBrain` if the brain throws.

**Privacy by construction.** All environment awareness goes through `ContextHub`, which starts an
`IContextSource` only while its consent flag is on and stops it when the flag goes off. Sources reduce
raw data to a category (`ContextSignal`) before raising it; nothing downstream sees window titles or
clipboard text. Context reaches an AI brain only if `ShareContextWithAi` is also on, and then only the
app category. `ObservingPausedUntil` stops every source at once, whatever its consent says; the observing
badge on `CharacterWindow` shows whenever a source runs.

**Tips are rules, not surveillance.** A `TipRule` reads a `SystemSnapshot` (OS settings and counters from
`IPlatformServices.GetSystemState`, read only for the consented `TipGroup`s by `SystemStateSource`) and
`UsageStats` (counts that `UsageTracker` derives from the existing context signals, in memory, for an
hour). Unknown values are null and never trigger a tip. `TipEngine` paces them: a daily limit, a minimum
gap that doubles while tips keep being waved away, per-tip cooldowns, "not now" and "never". Only tip ids
and times are persisted (`tips.json`).

**Word add-in.** `office-addin/` is an Office.js add-in served from GitHub Pages. It reduces the document to
ids from `WordSignals` inside Word and POSTs them to `OfficeBridge` (`http://localhost:29817`, with two fallback ports), an
`IContextSource` like the others: consented by `WordAddin` or `ExcelAddin` (each add-in's labels count only while its own switch is on), stopped by pausing. `OfficeBridgePolicy` (in Core,
tested) accepts only the add-in's origin, answers Chromium's private-network preflight, caps bodies at 1 KB and
drops unknown ids. See [WORD-ADDIN.md](WORD-ADDIN.md).

**Cheap enough to run all day.** `PastyAnimator` reports a `RecommendedFps` (8 asleep, 20 idle,
30–40 while active) and the avatar's frame timer follows it; animation stops entirely while hidden.
Presence and context sources poll cheap OS counters every few seconds. Shuffle bags stop repetition;
`PastyCompanion` enforces a minimum gap between unprompted remarks.

**Portable core, thin shell.** UI frameworks and OSes vary; Pasty's behavior doesn't. The animator
produces plain numbers (`PastyPose`), so a new front end only maps the pose onto its own drawing.
OS-specific needs sit behind `IPlatformServices` and degrade to "unknown" rather than failing.

**Spooky, not harmful (seasons).** Seasonal content is data (`HalloweenLines`) plus cosmetic toggles.
It never adds new capabilities, never flashes, and is covered by a test that rejects alarming wording.

## Extending

- **New lines:** add to `Lines` / `HalloweenLines`. Spice 0–2 is gated by the sarcasm slider.
- **New app tip:** add an `AppTip` to the matching pack in `AppTipLibrary.BuiltIn` (tag it with a `TipOs` if
  it's OS-specific). Each pack becomes one proactive rule ("It looks like you're…") plus `/tip` answers.
- **New tip:** add a `TipRule` to `TipCatalog.All` (order is priority) with a `HowIKnew` explanation. If it
  needs new system state, add a nullable field to `SystemSnapshot` and read it in each platform's
  `GetSystemState`, only for the rule's group.
- **New season:** add to `Season`, extend `SeasonCalendar`, add a lines class, and give
  `PastyAvatar.Season` a costume.
- **New brain:** implement `IPastyBrain` and throw `BrainException` with an in-character message for
  expected failures.
- **Plugin:** reference Pasty.Core, implement `IPastyPlugin`, register commands (and optionally tip packs with
  `host.AddAppTips`, which can map new process names but never re-map an app Pasty knows) in `Initialize`, and drop
  the DLL into the plugins folder (`%APPDATA%\Pasty\plugins` or `~/.config/Pasty/plugins`).
- **New OS:** implement `IPlatformServices` and return it from `PlatformServices.Create()`.
