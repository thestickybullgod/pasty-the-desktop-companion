using Pasty.Core.Context;

namespace Pasty.Core.Tips;

/// <summary>One shortcut or trick, optionally only for one OS.</summary>
public sealed record AppTip(string Text, TipOs Os = TipOs.Any);

/// <summary>
/// Tips for one kind of app, Clippy-style: "It looks like you're {Doing}. Want a tip?"
/// Plugins can add packs for apps Pasty doesn't know (see <see cref="Plugins.IPastyHost.AddAppTips"/>).
/// </summary>
/// <param name="Category">An <see cref="AppClassifier"/> category, or a new one a plugin introduces.</param>
/// <param name="Doing">Finishes "It looks like you're…", e.g. "writing something".</param>
/// <param name="Aliases">Words that pick this pack in <c>/tip word</c>, besides the category itself.</param>
/// <param name="ProcessNames">Process names (no .exe) that belong to this category. Plugins only; can't take over a known app.</param>
public sealed record AppTipPack(
    string Category,
    string Doing,
    IReadOnlyList<AppTip> Tips,
    IReadOnlyList<string>? Aliases = null,
    IReadOnlyList<string>? ProcessNames = null);

/// <summary>
/// All app tip packs: Pasty's own, plus any from plugins. Proactive app tips become ordinary
/// <see cref="TipRule"/>s (one per category), so they share the tip engine's pacing and explanations.
/// </summary>
public sealed class AppTipLibrary
{
    /// <summary>Time one kind of app must stay in front before Pasty offers a tip for it.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(10);
    public const int MaxTipLength = 300;
    public const int MaxTipsPerPack = 60;
    /// <summary>Pseudo-category for tips about the desktop itself, used when no app is known.</summary>
    public const string General = "general";

    private readonly Dictionary<string, AppTipPack> _packs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _random;
    private readonly Dictionary<string, int> _lastAsked = [];

    public AppTipLibrary(Random? random = null)
    {
        _random = random ?? Random.Shared;
        foreach (var pack in BuiltIn) Add(pack);
    }

    public IReadOnlyCollection<AppTipPack> Packs => _packs.Values;

    /// <summary>
    /// Adds a pack, merging with an existing one of the same category. Tips are trimmed, length-limited
    /// and de-duplicated; new process names only map apps Pasty doesn't already know.
    /// </summary>
    public void Add(AppTipPack pack)
    {
        if (string.IsNullOrWhiteSpace(pack.Category) || string.IsNullOrWhiteSpace(pack.Doing))
            throw new ArgumentException("A tip pack needs a category and a description of what the user is doing.", nameof(pack));

        var tips = pack.Tips
            .Where(t => !string.IsNullOrWhiteSpace(t.Text))
            .Select(t => t with { Text = Clip(t.Text.Trim()) })
            .ToList();

        var category = pack.Category.Trim().ToLowerInvariant();
        if (_packs.TryGetValue(category, out var existing))
        {
            pack = existing with
            {
                Tips = existing.Tips.Concat(tips).DistinctBy(t => t.Text).Take(MaxTipsPerPack * 2).ToList(),
                Aliases = [.. existing.Aliases ?? [], .. pack.Aliases ?? []],
            };
        }
        else
        {
            pack = pack with { Category = category, Doing = Clip(pack.Doing.Trim()), Tips = tips.Take(MaxTipsPerPack).ToList() };
        }
        _packs[category] = pack;

        foreach (var process in pack.ProcessNames ?? [])
            AppClassifier.TryRegister(process, category);
    }

    /// <summary>Tips in a category for this OS.</summary>
    public IReadOnlyList<AppTip> TipsFor(string category, TipOs os) =>
        _packs.TryGetValue(category, out var pack)
            ? pack.Tips.Where(t => t.Os == TipOs.Any || t.Os == os).ToList()
            : [];

    /// <summary>One proactive rule per category with tips. Rotates daily, so consecutive days differ.</summary>
    public IEnumerable<TipRule> Rules() => _packs.Values
        .Where(p => p.Category != General)
        .Select(pack => new TipRule(
            "app-" + pack.Category, TipGroup.Habits, TipOs.Any, TimeSpan.FromDays(1),
            i => string.Equals(i.Usage.CurrentApp, pack.Category, StringComparison.OrdinalIgnoreCase)
                 && i.Usage.TimeInCurrentApp >= SettleTime
                 && TipsFor(pack.Category, i.Os).Count > 0,
            i =>
            {
                var tips = TipsFor(pack.Category, i.Os);
                return $"It looks like you're {pack.Doing}. Want a tip? {tips[i.Now.DayOfYear % tips.Count].Text}";
            },
            i => $"The same kind of app has been in front for {(int)i.Usage.TimeInCurrentApp.TotalMinutes} minutes, "
                 + "and I recognised its type from the program's name. I don't know which file or page it is.",
            Reaction: PastyReaction.Smug));

    /// <summary>
    /// The /tip command. <paramref name="args"/> may name an app ("/tip excel"); otherwise the app in
    /// front (only known with app awareness on), otherwise a general desktop tip.
    /// </summary>
    public Utterance Answer(string args, string? currentApp, TipOs os)
    {
        var asked = args.Trim();
        AppTipPack? pack = null;
        if (asked.Length > 0)
        {
            pack = Find(asked);
            if (pack is null)
                return new Utterance($"I don't have tips for \"{asked}\" yet. Try: {string.Join(", ", Topics(os))}.", PastyReaction.Annoyed);
        }
        else if (currentApp is not null)
        {
            _packs.TryGetValue(currentApp, out pack);
        }
        pack ??= _packs[General];

        var tips = TipsFor(pack.Category, os);
        if (tips.Count == 0) pack = _packs[General];
        tips = TipsFor(pack.Category, os);

        // Shuffle-ish: never the same tip twice in a row for a category.
        var index = _random.Next(tips.Count);
        if (tips.Count > 1 && _lastAsked.TryGetValue(pack.Category, out var last) && index == last)
            index = (index + 1) % tips.Count;
        _lastAsked[pack.Category] = index;

        var intro = pack.Category == General ? "" : $"For {pack.Doing}: ";
        return new Utterance(intro + tips[index].Text, PastyReaction.Smug);
    }

    private AppTipPack? Find(string word)
    {
        word = word.ToLowerInvariant();
        return _packs.TryGetValue(word, out var direct)
            ? direct
            : _packs.Values.FirstOrDefault(p => (p.Aliases ?? []).Contains(word, StringComparer.OrdinalIgnoreCase)
                || (p.ProcessNames ?? []).Contains(word, StringComparer.OrdinalIgnoreCase));
    }

    private IEnumerable<string> Topics(TipOs os) => _packs.Values
        .Where(p => TipsFor(p.Category, os).Count > 0)
        .Select(p => (p.Aliases ?? []).FirstOrDefault() ?? p.Category)
        .Order();

    private static string Clip(string text) => text.Length <= MaxTipLength ? text : text[..(MaxTipLength - 1)] + "…";

    // ------------------------------------------------------------------ Pasty's own packs

    public static readonly IReadOnlyList<AppTipPack> BuiltIn =
    [
        new(AppClassifier.Writing, "writing something",
        [
            new("Ctrl+Backspace deletes a whole word at a time. Faster than holding Backspace and regretting it."),
            new("In Word, Shift+F3 cycles the selection through UPPERCASE, lowercase and Capitalize Each Word.", TipOs.Windows),
            new("Pasting text that brings its own fonts along? In Word, Paste → Keep Text Only drops them. (Ctrl+Shift+V does that in browsers, Teams and Slack.)"),
            new("Long document? Use Heading styles, then View → Navigation Pane in Word lets you jump between them and drag sections around.", TipOs.Windows),
            new("Triple-click selects a whole paragraph in most editors."),
            new("Ctrl+H opens Find and Replace. In Word, it can even replace formatting, not just words.", TipOs.Windows),
            new("In Word, Ctrl+Enter starts a new page. Please stop pressing Enter 40 times.", TipOs.Windows),
            new("Win+H starts voice typing in any text box. Talk, and I'll pretend not to listen.", TipOs.Windows),
        ], Aliases: ["word", "writing", "document", "docs", "notepad"]),

        new(AppClassifier.Spreadsheet, "working on a spreadsheet",
        [
            new("Ctrl+; enters today's date in a cell, and Ctrl+Shift+; enters the time."),
            new("Ctrl+Arrow jumps to the edge of your data. Add Shift to select all the way there."),
            new("Ctrl+T turns a range into a table: filters, banded rows, and formulas that fill down by themselves."),
            new("Alt+= adds a SUM of the cells above. Instant accountant."),
            new("Editing a formula? F4 cycles a reference through $A$1, A$1, $A1 and A1. No typing dollar signs."),
            new("Ctrl+` (the key above Tab) shows every formula instead of its result. Great for finding the broken one."),
            new("Ctrl+E is Flash Fill: type one example of the pattern, and Excel fills in the rest of the column."),
        ], Aliases: ["excel", "spreadsheet", "sheets"]),

        new(AppClassifier.Slides, "making slides",
        [
            new("F5 starts the slideshow from the beginning, Shift+F5 from the current slide."),
            new("During a slideshow, press B to black out the screen (W for white). Press it again to come back."),
            new("Ctrl+D duplicates the selected shape, or the selected slide in the slide list."),
            new("Hold Shift while dragging a shape to keep it moving in a straight line."),
            new("Presenter View shows your notes and the next slide on your screen, while the audience sees only the slide."),
        ], Aliases: ["powerpoint", "slides", "presentation"]),

        new(AppClassifier.Code, "coding",
        [
            new("Alt+Up and Alt+Down move the current line in VS Code and Visual Studio. No cut, no paste, no drama."),
            new("In VS Code, Ctrl+P jumps to any file by name, and Ctrl+Shift+P runs any command."),
            new("F2 renames a symbol everywhere it's used in VS Code. In Visual Studio it's Ctrl+R, Ctrl+R."),
            new("In VS Code, Ctrl+D adds the next match to the selection. Multi-cursor editing feels like cheating."),
            new("F12 goes to a definition. In VS Code, Alt+Left takes you back where you were."),
            new("Ctrl+/ comments or uncomments the selected lines in VS Code and most JetBrains IDEs."),
        ], Aliases: ["vscode", "code", "coding", "visualstudio", "ide"]),

        new(AppClassifier.Terminal, "in a terminal",
        [
            new("Ctrl+R searches your command history, in Bash and in PowerShell."),
            new("In Windows Terminal, Alt+Shift+D splits the pane. Two terminals, one window.", TipOs.Windows),
            new("Ctrl+Shift+F searches the scrollback in Windows Terminal.", TipOs.Windows),
            new("In PowerShell, Ctrl+Space lists every completion for what you've typed so far.", TipOs.Windows),
            new("In most Linux terminals, copy and paste are Ctrl+Shift+C and Ctrl+Shift+V. Ctrl+C means stop!", TipOs.Linux),
            new("Typing a long command? Ctrl+A jumps to the start of the line and Ctrl+E to the end, in Bash.", TipOs.Linux),
        ], Aliases: ["terminal", "powershell", "bash", "shell", "cmd"]),

        new(AppClassifier.Browser, "browsing",
        [
            new("Ctrl+Shift+T reopens the tab you just closed. Press it again for the one before."),
            new("Ctrl+L jumps to the address bar, ready to type."),
            new("Ctrl+1 to Ctrl+8 jump to that tab; Ctrl+9 jumps to the last one."),
            new("Middle-click a link to open it in a new tab. Middle-click a tab to close it."),
            new("Ctrl+Shift+N opens a private window in Edge and Chrome (Ctrl+Shift+P in Firefox)."),
            new("Ctrl+F finds text on the page. Give the scroll wheel a rest."),
        ], Aliases: ["browser", "edge", "chrome", "firefox", "web"]),

        new(AppClassifier.Email, "doing email",
        [
            new("Ctrl+R replies and Ctrl+Shift+R replies to all, in Outlook and Thunderbird. Choose wisely."),
            new("Ctrl+Enter sends the message in Outlook and Thunderbird."),
            new("Outlook can send later: look for Schedule send (or Delay Delivery). Write at midnight, arrive at 9."),
            new("Ctrl+Shift+V in Outlook moves the selected message to a folder without dragging."),
        ], Aliases: ["outlook", "email", "mail", "thunderbird"]),

        new(AppClassifier.Chat, "chatting",
        [
            new("Shift+Enter adds a new line without sending, in Teams, Slack and Discord."),
            new("Ctrl+K opens the quick switcher in Slack and Discord: type a channel or person and go."),
            new("In Slack and Discord, Up arrow in an empty message box edits your last message. Typo erased from history."),
        ], Aliases: ["teams", "slack", "discord", "chat"]),

        new(General, "using your computer",
        [
            new("Win+V opens your clipboard history (switch it on the first time). I'd know. I am, spiritually, a clipboard.", TipOs.Windows),
            new("Win+Shift+S takes a screenshot of part of your screen.", TipOs.Windows),
            new("Win+. (period) opens the emoji panel in any text box. It has kaomoji too. (╯°□°)╯", TipOs.Windows),
            new("Win+Left and Win+Right snap a window to half the screen. Win+Z shows more layouts.", TipOs.Windows),
            new("Win+Ctrl+D makes a new virtual desktop; Win+Ctrl+Left/Right moves between them.", TipOs.Windows),
            new("Ctrl+Shift+Esc opens Task Manager directly. No Ctrl+Alt+Del menu needed.", TipOs.Windows),
            new("Win+E opens File Explorer, and Win+L locks your PC on the way to the coffee machine.", TipOs.Windows),
            new("Win+Alt+R starts recording a game or app with the Game Bar (if it's turned on).", TipOs.Windows),
            new("Ctrl+Alt+T opens a terminal on Ubuntu and many other desktops.", TipOs.Linux),
            new("On GNOME, the Super key shows all your windows and lets you search for apps by typing.", TipOs.Linux),
            new("On GNOME, Print Screen opens the screenshot tool: area, window or whole screen.", TipOs.Linux),
            new("Super+Left and Super+Right snap a window to half the screen on most Linux desktops.", TipOs.Linux),
        ], Aliases: ["windows", "general", "desktop", "linux"]),
    ];
}
