# Handoff: publishing Pasty 1.5.0 (GitHub release, repo updates, website)

*Written December 16, 2026, for GitHub Copilot. **Start only when the owner says they're ready.** Read
[HANDOFF-COPILOT.md](HANDOFF-COPILOT.md) first: its section 2 lists what must be finished before 1.5.0 ships,
and its section 6 lists the rules. This note covers publishing.*

Ask the owner before every step that leaves this machine: `git push`, `gh release create`, a website push.

## 0. Before you start: confirm with the owner

1. **Is HANDOFF-COPILOT.md section 2 done?** Items 2.1 (Excel, fixed), 2.2 (Excel manifest validation), 2.3
   (Word tip seen), 2.4 (the two dropdowns checked) and the `read()` timeout. Don't release past an open blocker
   without the owner saying so.
2. **What about 1.4.0 on GitHub?** Tag `v1.4.0` exists, but there's **no GitHub release** for it (Releases stops at
   v1.3.1), and no 1.4.0 zips were ever built. Ask which they want:
   - **(a) Skip it** (the simplest): 1.5.0's release notes also list 1.4.0's changes, under a "Also new since
     1.3.1" heading taken from RELEASE_NOTES.md's 1.4.0 section.
   - **(b) Publish 1.4.0 first**, built from the tag in a separate worktree
     (`git worktree add ../pasty-1.4.0 v1.4.0`, then `pwsh packaging/publish.ps1` there), as its own release, then
     1.5.0.
3. **Has the 1.4.0 Store bundle been uploaded?** (`dist/msix/PastyTheDesktopCompanion_1.4.0.0.msixbundle`.) If
   1.4.0 is still in certification, the owner may want to wait before submitting 1.5.0. Partner Center allows one
   submission in progress at a time.

## 1. Pasty repo: version and notes

Repo `d:\dev\pasty`, branch `main`, remote `origin` = GitHub `thestickybullgod/pasty-the-desktop-companion`.

1. `src/Pasty.Desktop/Pasty.Desktop.csproj`: set `<Version>` and `<InformationalVersion>` to `1.5.0`.
2. `RELEASE_NOTES.md`: rename the top heading "Next release (1.5.0, not yet in the Store)" to
   `# Pasty the Desktop Companion 1.5.0`, and add:
   - **More control over tips:** 1 to 20 a day or Unlimited, and a new *Time between tips* setting (1 minute to
     8 hours).
   - Anything else that landed after this note was written (`git log v1.4.0..HEAD --oneline`).
3. `README.md`: check the feature list mentions both add-ins (it does at handoff) and the new tip settings.
4. `packaging/store/listing.md`: **add both add-ins.** At handoff the listing doesn't mention them. Say they're
   optional and separate (installed in Word/Excel from the manifest URLs), and that only short labels leave
   Office. Keep within the Store's field limits noted in that file.
5. `PRIVACY.md` covers both add-ins. If you change its content, update the effective date at the top.
6. Run the tests: `dotnet test tests/Pasty.Core.Tests` and
   `node --test office-addin/taskpane.test.js office-addin/excel/taskpane.test.js`. All must pass.
7. Commit (`Pasty the Desktop Companion 1.5.0`). **Ask**, then push `main`.

## 2. Build the release files

1. Portable builds: `pwsh packaging/publish.ps1`. It runs the tests, then writes
   `dist/Pasty-1.5.0-win-x64.zip`, `-win-arm64.zip`, `-linux-x64.tar.gz`, `-linux-arm64.tar.gz` and
   `dist/SHA256SUMS.txt` (for 1.5.0 only). Keep the older versions' files in `dist/`.
2. Store bundle: first move the 1.4.0 Store build aside (`dist/msix` → `dist/msix-1.4.0`, following the
   existing `dist/msix-1.x.x` folders; **only after the owner confirms 1.4.0 was uploaded**), then:
   ```
   pwsh packaging/windows/build-msix.ps1 -IdentityName "thestickybullgod.PastytheDesktopCompanion" `
     -Publisher "CN=47EA4080-8E90-45C8-A202-5919E5B3FB1B" -PublisherDisplayName "Planet Archives"
   ```
   Output: `dist/msix/PastyTheDesktopCompanion_1.5.0.0.msixbundle` (unsigned; the Store signs it). The owner
   uploads it in Partner Center → Packages. Neither you nor Claude can.
3. Optional smoke test: `pwsh packaging/windows/build-msix.ps1 -Test` (writes `dist/msix-test`, never touches
   `dist/msix`), then `Add-AppxPackage dist\msix-test\PastyTheDesktopCompanion_1.5.0.0_x64.msix`. The test
   certificate is already trusted on the owner's machine.
4. `dist/` isn't in git. Never commit its files, certificates or `.pfx`/`.cer` files.

## 3. GitHub: tag and release

Follow the earlier releases (`gh release view v1.3.1` shows the format).

1. **Ask**, then tag and push:
   `git tag -a v1.5.0 -m "Pasty the Desktop Companion 1.5.0"` → `git push origin v1.5.0`.
2. **Ask**, then create the release, marked Latest:
   ```
   gh release create v1.5.0 --title "Pasty the Desktop Companion 1.5.0" --notes-file <notes.md> `
     dist/Pasty-1.5.0-win-x64.zip dist/Pasty-1.5.0-win-arm64.zip `
     dist/Pasty-1.5.0-linux-x64.tar.gz dist/Pasty-1.5.0-linux-arm64.tar.gz dist/SHA256SUMS.txt
   ```
   Make `<notes.md>` from RELEASE_NOTES.md's 1.5.0 section (plus 1.4.0's, if the owner chose (a)). Add a short
   "Word and Excel add-ins" paragraph with the two manifest URLs:
   - `https://thestickybullgod.github.io/pasty-the-desktop-companion/office/manifest.xml`
   - `https://thestickybullgod.github.io/pasty-the-desktop-companion/office/excel/manifest.xml`

   and links to `office-addin/README.md` and `office-addin/excel/README.md`. Don't attach the `.msixbundle`:
   it's for the Store only.
3. Check that the release page lists five files, and that the hashes in `SHA256SUMS.txt` match
   `Get-FileHash -Algorithm SHA256` on each file.
4. The add-ins deploy themselves: any push touching `office-addin/` runs the "Office add-ins → GitHub Pages"
   workflow. Check that its latest run is green (`gh run list --workflow office-addin-pages.yml -L 1`).

## 4. Other repo updates to fold in

- `.github/workflows/office-addin-pages.yml`: bump `actions/checkout` and `actions/setup-node` past v4 (the Node 20
  deprecation warning).
- `docs/WORD-ADDIN.md` describes Word only. Add a short section on Excel (shared `bridge.js`, `ExcelSignals`,
  the `ReadWriteDocument` permission and why) or link to `office-addin/excel/README.md`.
- `docs/HANDOFF-COPILOT.md`: mark what's done. Once 1.5.0 is out, delete both handoff notes or move them to
  `docs/archive/`.

## 5. Website: `/pasty.html`

The website is a separate repo: **`D:\planetarchives`** (branch **`master`**, not `main`), remote `origin` =
`//10.10.10.2/zeta_share/planetarchives.git` (the owner's Samba share). It isn't on GitHub, so this part can only
be done on the owner's PC. **Read `D:\planetarchives\CLAUDE.md` first.** It's the site's own rules file, and it
applies to you too. Its rules include: ask before every push; never touch the live server; keep files LF; never
commit the `media` file.

At handoff the page still shows **1.3.1** everywhere. (It was never updated for 1.4.0.)

1. **Version and checksums:** in the "Integrity Verification" card (`id="integrity"`), change the four file names
   and SHA256 values to the 1.5.0 ones from `dist/SHA256SUMS.txt`, and the version in
   `<code data-glance="version">`. The version chip at the top and "Everything in Pasty …" copy their text from
   that element by script, but their HTML also says 1.3.1, so update the fallback text too.
2. **Download instructions:** the "Download from GitHub" card and the Linux `tar -xzf` / `cd` lines name
   `Pasty-1.3.1-…` files. Change them to 1.5.0.
3. **New features:** add the 1.4.0 and 1.5.0 features in the page's existing style (cards, short lines, emoji
   headings): tips for your computer and for the app you're in, `/tip`, pause observing, and **Pasty for Word**
   and **Pasty for Excel** with a "How to add it" link to each add-in's README on GitHub. Keep the privacy point
   prominent: the add-ins send Pasty only a label, never the document. Match `PRIVACY.md`; claim nothing it
   doesn't say.
4. **Leave alone:** the Store card (`id="store"`). Its row's 380px column width was just fixed so the badge fits
   (commit `7587d42`). Also keep the URL `/pasty.html` lowercase and working, because the Store listing links to
   it.
5. If you change `layout.css` or `layout.js`, bump their `?v=` query on **every page** that loads them, because
   Cloudflare caches them. (Changes to `pasty.html` alone don't need this.)
6. Preview locally (open the file, or `python -m http.server` in `D:\planetarchives`). Check desktop and phone
   widths; the Store badge must stay inside its card.
7. Commit on `master`. **Ask**, then `git push origin master`. Pushing doesn't change the live site. The owner
   deploys by SSHing to the server and running `cd /var/www/planetarchives && git status --short && git pull`,
   which also purges Cloudflare for the changed files. You can't do that step. Tell the owner it's ready.

## 6. Done means

- GitHub: release `v1.5.0` is Latest, with five files and correct hashes; `main` and the tag are pushed; the Pages
  workflow is green.
- Store: the owner has `dist/msix/PastyTheDesktopCompanion_1.5.0.0.msixbundle` to upload.
- Website: `pasty.html` shows 1.5.0, the right hashes and the new features; it's pushed to the hub for the owner
  to pull on the server.
- Report back to the owner: what was published, the release URL, the Store bundle path, and the server command to
  run.
