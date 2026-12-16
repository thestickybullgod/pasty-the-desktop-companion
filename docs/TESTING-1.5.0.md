# Pasty 1.5.0 Testing Guide

## Pre-Testing Setup

Install the test build (x64):
```powsh
# Trust the test signing certificate (run once, elevated PowerShell):
Import-Certificate -FilePath dist\msix-test\PastyLocalTest.cer `
  -CertStoreLocation Cert:\LocalMachine\TrustedPeople

# Install the test package
Add-AppxPackage dist\msix-test\PastyTheDesktopCompanion_1.5.0.0_x64.msix
```

**Close all Pasty and Office windows before installing.**

---

## 1. Excel Add-in Testing (New Feature)

### 1.1 Setup
1. Open Excel and create a new blank workbook
2. Add data to a sheet: 50+ rows in 2+ columns, **no table**
3. In Pasty Settings → Awareness & privacy → turn on **Excel add-in**

### 1.2 Test Cases
- **Sheet with no table:** Add-in pane should list "Lots of data that isn't a table" ✓
- **Frozen panes:** Create a frozen header, pane should show "Frozen header" ✓
- **VLOOKUP:** Add a VLOOKUP formula, pane should show "VLOOKUP" ✓
- **Merged cells:** Merge some cells, pane should show "Merged cells" ✓
- **Many sheets:** Add 15+ sheets to the workbook, pane should show "Many sheets" ✓

### 1.3 Pasty Tips
- After ~10s idle, Pasty should suggest a tip related to what the add-in detected
- Example: "It looks like you're using VLOOKUP. Here's a faster way…"
- Tip should appear even if other tips were shown recently (Office tips have separate pacing)

### 1.4 Troubleshooting
If the pane shows "Couldn't read this sheet: AccessDenied":
- Restart Excel completely (close all windows)
- Clear `%LOCALAPPDATA%\Microsoft\Office\16.0\Wef\`
- Reinstall the test package

---

## 2. Word Add-in Testing (Existing Feature)

### 2.1 Setup
1. Open Word and create a new blank document
2. In Pasty Settings → Awareness & privacy → turn on **Word add-in** (should already be on)

### 2.2 Test Cases
- **Letter format:** Type "Dear Sam," and a sentence, stay idle ~30s
  - Add-in pane should show "Looks like a letter"
  - Pasty should suggest a letter-writing tip
- **Table:** Insert a table, pane should show "In a table"
- **Tracked changes:** Turn on Track Changes and make an edit, pane should show "Tracked changes"
- **Long document:** Paste ~5000 words, pane should show "Long document" and word count

### 2.3 Confirm No Regression
- Tips still appear
- Add-in pane updates as you edit
- No crashes or errors

---

## 3. New Tip Pacing Settings

### 3.1 Tips Per Day
1. Open Pasty Settings → Awareness & privacy → Tips
2. Find **"Tips per day"** dropdown
3. Test changing it: 1, 5, 10, 15, 20, Unlimited
   - Each value should stick after closing/reopening Settings ✓
   - Tips should respect the daily limit (turn tips on with low limit and trigger multiple tips)

### 3.2 Time Between Tips
1. Find **"Time between tips"** slider
2. Test changing it: 1 min, 15 min, 90 min (default), 4 h, 8 h
   - Slider should update smoothly ✓
   - Value should persist ✓
   - Tips should wait this long before appearing again

### 3.3 Integration
- Change tips per day to "3" and time to "1 min"
- Trigger 4 tips quickly (using `/tip` or waiting for them)
- Confirm:
  - Only 3 tips shown per day
  - New tips wait 1 min after the previous one

---

## 4. Office Tips Pacing (New)

Office tips have **separate pacing** from regular tips:
1. Set regular tips to "10 per day" and "1 min between"
2. Set Office tips per day to "2" (edit `settings.json` directly):
   ```json
   "OfficeAddinTipsPerDay": 2
   ```
3. Trigger an Office tip (e.g., "Lots of data that isn't a table" in Excel)
4. Trigger a regular computer tip (e.g., Storage Sense off)
5. Confirm:
   - You can see both tips
   - Office tip doesn't count against the regular daily limit
   - Each has its own cooldown (Office tips wait 10 min after any tip; regular tips wait 1 min)

---

## 5. Settings UI Polish

1. **Settings window opens consistently** - Run `Pasty.exe --settings` while Pasty is running
   - Window should appear in front (not behind other windows)
2. **Responsive UI** - Change settings, they should apply immediately
3. **No crashes** - Trigger all UI interactions without errors

---

## 6. Final Checks

- [ ] No crashes during any test
- [ ] All Office labels appear in add-in panes
- [ ] Tips appear for both Office and regular signals
- [ ] New settings persist after restart
- [ ] Add-ins don't send any document content (only fixed label IDs)
- [ ] Both add-ins can be turned off independently

---

## Uninstall Test Build

```powsh
Get-AppxPackage PastyTheDesktopCompanion.LocalTest | Remove-AppxPackage

# Optional: remove the certificate
# Remove-Item Cert:\LocalMachine\TrustedPeople\<thumbprint>
```

---

## If Issues Found

Document:
- **What you did** (steps to reproduce)
- **What happened** (error, wrong behavior)
- **What you expected**
- **Screenshot** if relevant

Then either fix in `main` branch and rebuild, or note as a known issue.
