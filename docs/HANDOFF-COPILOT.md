# Handoff: finishing Pasty 1.5.0 (Office add-ins, tip settings, test packaging)

*Written December 16, 2026, for GitHub Copilot taking over from Claude Code. Repo:
`thestickybullgod/pasty-the-desktop-companion` (public). Branch: `main`. Owner: Planet Archives.*

Read this whole note before changing anything. Section 6 lists rules that are easy to break.

## 1. Where things stand

**Released:** v1.4.0 (tag `v1.4.0`, commit `2d40ddc`): tips, app tips, `/tip`, plugin tip packs, first-run moment.
The Store bundle for it is built (`dist/msix/PastyTheDesktopCompanion_1.4.0.0.msixbundle`) but **the owner has not
uploaded it to Partner Center yet**. Only the owner can do that. Don't rebuild or delete it.

**On `main` since v1.4.0 (unreleased, planned as 1.5.0):**

| Commit | What |
|---|---|
| `576df7b` | Pasty for Word (Office.js add-in in `office-addin/`) and the localhost bridge in Pasty |
| `a5ac5b5`, `0dbf3b1` | GitHub Pages workflow fix and a landing page |
| `49a6704`, `7784f9c` | Add-ins re-send labels every 10 min, and at once when Pasty restarts (ping returns a per-run `instance`) |
| `6a0d88d` | Pasty for Excel (`office-addin/excel/`), shared `office-addin/bridge.js`, `ExcelSignals`, `ExcelAddin` setting |
| `9e61b47` | Office tips get their own pacing (10 min after any tip, own daily count); "Open with this document" label |
| `ab9fbfa`, `3889126` | Tips per day: 1–10, 15, 20 or Unlimited (0). Time between tips: 1 min to 8 h (`TipGapMinutes`, default 90) |
| `497f195` | The add-in pane shows why reading the document failed ("Couldn't read this sheet: …") |
| (this commit) | Test MSIX builds go to `dist/msix-test`, so they can't wipe the Store bundle; this note |

Tests at handoff: **195 passed** (`dotnet test tests/Pasty.Core.Tests`), **13 passed** (`node --test
office-addin/taskpane.test.js office-addin/excel/taskpane.test.js`). The Pages deploy is green.

## 2. Open work, in priority order

### 2.1 Bug: Pasty for Excel never sent a label (fixed: confirmed December 16, 2026)

After the fix, Pasty showed `tip-excel.no-freeze` at 05:08 on the owner's machine (from `tips.json`). Left to do: the `read()` timeout below.

The pane showed "Couldn't read this sheet: AccessDenied: You don't have sufficient permissions for this action."
Excel's API (`Excel.run`) refuses add-ins whose manifest asks for `ReadDocument`; Word's doesn't. The Excel
manifest now asks for `ReadWriteDocument` and is version `1.0.1.0`. The code still only reads, and `PRIVACY.md`
and the Excel README explain why Excel shows read-and-write access.

**To confirm:** restart Excel so it re-reads the sideloaded manifest. If Excel still uses the old permission,
clear `%LOCALAPPDATA%\Microsoft\Office\16.0\Wef\` with Office closed. Then, on a sheet with 50+ rows in 2+
columns and no table, the pane should list "Lots of data that isn't a table", and Pasty should show the tip after
about 10 s idle. Separately, a `read()` that hangs would leave `scanning` stuck at `true` in `bridge.js`; a timeout
there is still worth adding.

### 2.2 Validate the Excel manifest

`npx --yes office-addin-manifest validate office-addin/excel/manifest.xml`. The Word manifest passed this
validator. The Excel one (`<Id>f27802d9-af4f-4144-a308-354f5eca1777</Id>`, host `Workbook`, ExcelApi 1.7,
SharedRuntime 1.1) hasn't been run through it yet.

### 2.3 Confirm the Word tip end to end

Labels reach Pasty (the pane listed "Looks like a letter" and "Working in a table"). Once, the tip was shown and
timed out unseen, and later pacing held it back. Re-test with the installed test build (§4): new blank document,
type "Dear Sam," plus a sentence, stay idle about 30 s, and expect the letter tip in Pasty's bubble.

### 2.4 Check the two new tip settings on screen

Settings → Awareness & privacy → Tips: the "Tips per day" dropdown (1–10, 15, 20, Unlimited) and "Time between
tips" (1 min … 8 h) have unit tests but nobody has seen them rendered. Also: opening Settings with
`Pasty.exe --settings` while Pasty runs can leave the window behind other windows. Consider activating it.

### 2.5 Ship 1.5.0 (after 2.1–2.4)

1. Bump `<Version>` and `<InformationalVersion>` in `src/Pasty.Desktop/Pasty.Desktop.csproj` to `1.5.0`.
2. `RELEASE_NOTES.md`: rename "Next release (1.5.0, not yet in the Store)" to "Pasty the Desktop Companion
   1.5.0", and add the tip-settings change (more per-day choices, Unlimited, Time between tips).
3. Portable builds: `pwsh packaging/publish.ps1` → `dist/Pasty-1.5.0-{win,linux}-{x64,arm64}.{zip,tar.gz}` and
   `SHA256SUMS.txt`. (No 1.4.0 zips were ever built. If the owner wants them, build them from the `v1.4.0` tag in a
   separate worktree, not from `main`.)
4. Store bundle, into `dist/msix` (move the 1.4.0 one to `dist/msix-1.4.0` first if it's still there, following
   the existing `msix-1.x.x` folders):
   ```
   pwsh packaging/windows/build-msix.ps1 -IdentityName "thestickybullgod.PastytheDesktopCompanion" `
     -Publisher "CN=47EA4080-8E90-45C8-A202-5919E5B3FB1B" -PublisherDisplayName "Planet Archives"
   ```
5. Commit, then tag `v1.5.0` (annotated) and push the tag. The owner uploads the bundle in Partner Center.
6. `PRIVACY.md` already covers both add-ins. **The Store listing (`packaging/store/listing.md`) doesn't mention
   either add-in yet**: add them (what they do, that they're optional and separate, that only labels leave Office).
   Re-read both against what shipped, and update `PRIVACY.md`'s effective date if its content changes.

### 2.6 Nice to have

- `.github/workflows/office-addin-pages.yml`: bump `actions/checkout` and `actions/setup-node` past v4 to clear the
  Node 20 deprecation warning.
- AppSource submission for both add-ins (today they're sideloaded from GitHub Pages).
- Build warning `AVLN3001` on `SettingsWindow.axaml` (no public parameterless constructor). It's harmless today;
  fix it if Avalonia's runtime loader is ever needed.

## 3. How the pieces fit

- **Pasty.Core** has no UI and no OS calls. Tips: `src/Pasty.Core/Tips/` (`TipCatalog`, `TipEngine` pacing,
  `UsageTracker`, `WordSignals`, `ExcelSignals` + `OfficeSignals`, `OfficeBridgePolicy`).
- **Bridge:** `src/Pasty.Desktop/Services/OfficeBridge.cs` is an `HttpListener` on `http://localhost:29817`
  (29818/29819 if it's taken). All decisions live in `OfficeBridgePolicy.Decide` (tested): the origin must be
  `https://thestickybullgod.github.io` (or `https://localhost:3000` for dev), bodies are 1 KB at most, and only
  allow-listed ids are accepted. `GET /office/ping` returns `{"pasty":true,"instance":"<12 hex>"}`.
- **Add-ins:** `office-addin/bridge.js` (shared: find Pasty, send labels, pane UI), `office-addin/taskpane.js`
  (Word detector), `office-addin/excel/taskpane.js` (Excel detector). They're published by
  `.github/workflows/office-addin-pages.yml` to `https://thestickybullgod.github.io/pasty-the-desktop-companion/office/`
  and `…/office/excel/`. Tests are excluded from the site.
- **Gating:** `TipEngine.EnabledGroups` turns on `TipGroup.Office` if `WordAddin || ExcelAddin`;
  `OfficeSignals.IsSwitchedOn` makes each add-in's labels count only while its own switch is on (checked in
  `PastyCompanion.OnContextSignal` and when forgetting).
- **Pacing:** `TipEngine.Next`. General tips follow `TipsPerDay` (0 means unlimited) and
  `GapFor(ChosenGap(settings))`, which doubles after 2 ignored tips, capped at 24 h. Office tips have their own
  daily count and wait `min(chosen gap, 10 min)`. Each rule also has its own cooldown of days.

## 4. Test packaging (fixed in this commit)

The 1.4.0 Store bundle is **unsigned on purpose** (the Store signs it), so installing it locally fails with
0x800B010A. For local testing:

```
pwsh packaging/windows/build-msix.ps1 -Test          # x64 by default; writes dist/msix-test
# once per machine, elevated:
Import-Certificate -FilePath dist\msix-test\PastyLocalTest.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Add-AppxPackage dist\msix-test\PastyTheDesktopCompanion_1.5.0.0_x64.msix   # version follows the csproj
```

The test package's identity is `PastyTheDesktopCompanion.LocalTest`, published by `CN=Pasty Local Test`, so it
installs beside the Store app. Close other copies of Pasty before testing: only one can own the hotkeys and the
bridge port. The signing certificate is created in `Cert:\CurrentUser\My` (expires 2027-12-16). It is never
exported with its private key, and must never be committed.

## 5. State of the owner's test machine (December 16, 2026)

- **Installed:** `PastyTheDesktopCompanion.LocalTest` 1.4.0.0, built from `main` at `497f195`. It includes
  everything in §1. Remove it with `Get-AppxPackage PastyTheDesktopCompanion.LocalTest | Remove-AppxPackage`.
- **Trusted:** `CN=Pasty Local Test` (thumbprint `EA52E4B0…F67F`) in `LocalMachine\TrustedPeople`. Remove it from
  an elevated prompt with `Remove-Item Cert:\LocalMachine\TrustedPeople\EA52E4B079372F9A345FF954E0FC151E6530F67F`.
- **Sideloaded add-ins:** `HKCU\Software\Microsoft\Office\16.0\WEF\Developer` has two values pointing at
  `D:\dev\pasty\office-addin\manifest.xml` (Word, id `2a8a2c3b-…1007`) and
  `D:\dev\pasty\office-addin\excel\manifest.xml` (Excel, id `f27802d9-…1777`). Delete the values to remove them.
- **Pasty settings** (`%APPDATA%\Pasty\settings.json`): Tips on, Word add-in on, Excel add-in on, Unlimited tips,
  1 min between tips (the owner's choices while testing). `tips.json` was edited by hand during testing to clear
  pacing.

## 6. Rules to keep

- **Privacy is the product.** The add-ins send only ids from a fixed allow-list, never text, values, formulas or
  names. Pasty keeps them in memory for 15 minutes only. Any new label needs an entry in `WordSignals` or
  `ExcelSignals`, a matching `LABELS` entry in the JS, a rule with a "How did you know?" text, a row in the
  add-in's README, and coverage in `PRIVACY.md`. `WordAddinTests` and `ExcelAddinTests` fail if the JS and C# lists
  drift apart, and so does the ports test.
- **Don't widen** `OfficeBridgePolicy.AllowedOrigins`, the 1 KB body cap, or the localhost-only listener.
- `dist/` isn't tracked. Never delete `dist/msix` or older `dist/msix-1.x.x` folders. Never commit `.pfx`, `.cer`
  or anything from a certificate store.
- Pasty.Core stays free of UI and OS calls; put new logic there with tests, and keep Desktop thin.
- Writing style in UI text and docs: plain, short, friendly. Pasty is a bit smug and never nags.
