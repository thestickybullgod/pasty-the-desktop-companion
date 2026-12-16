namespace Pasty.Core.Tips;

/// <summary>
/// The only things the Pasty add-in in Excel can tell Pasty. The add-in reads the active sheet inside Excel
/// and reduces it to one of these ids; the bridge drops anything else. Each id is a tip rule here.
/// </summary>
public static class ExcelSignals
{
    public const string NoTable = "excel.no-table";
    public const string NoFreeze = "excel.no-freeze";
    public const string Vlookup = "excel.vlookup";
    public const string NestedIf = "excel.nested-if";
    public const string MergedCells = "excel.merged-cells";
    public const string TypedNumbers = "excel.typed-numbers";
    public const string ManySheets = "excel.many-sheets";

    /// <summary>The allow-list. Signals are matched exactly; nothing else is ever accepted.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        NoTable, NoFreeze, Vlookup, NestedIf, MergedCells, TypedNumbers, ManySheets,
    };

    public static bool IsAllowed(string? signal) => signal is not null && All.Contains(signal);

    private const string Source = "The Pasty add-in in Excel ";
    private const string OnlyLabel = " It sent me just that label; your numbers never leave Excel.";

    private static TipRule Rule(string id, TimeSpan cooldown, string text, string howIKnew) =>
        new("tip-" + id, TipGroup.Office, TipOs.Any, cooldown,
            i => i.Usage.OfficeSignals?.Contains(id) == true && OfficeSignals.InApp(i, Context.AppClassifier.Spreadsheet),
            _ => text,
            _ => Source + howIKnew + OnlyLabel,
            Reaction: PastyReaction.Smug);

    public static readonly IReadOnlyList<TipRule> Rules =
    [
        Rule(NoTable, TimeSpan.FromDays(7),
            "It looks like you're working with a list. Would you like help? Click inside it and press Ctrl+T: you get filters, banded rows, and formulas that grow with the data.",
            "saw 50 or more rows of data on this sheet and no table."),
        Rule(Vlookup, TimeSpan.FromDays(14),
            "Using VLOOKUP? Try XLOOKUP: it looks left as well as right, and it doesn't break when someone inserts a column.",
            "saw VLOOKUP in this sheet's formulas."),
        Rule(NestedIf, TimeSpan.FromDays(14),
            "That's a lot of IFs in one formula. IFS does the same job with far fewer brackets, and SWITCH is tidier when you're matching exact values.",
            "saw a formula with three or more IFs in it."),
        Rule(NoFreeze, TimeSpan.FromDays(7),
            "Long list! View → Freeze Panes → Freeze Top Row keeps your headings in sight while you scroll.",
            "saw 40 or more rows and no frozen panes."),
        Rule(MergedCells, TimeSpan.FromDays(14),
            "Merged cells get in the way of sorting and filtering. For the same look without merging: Format Cells → Alignment → Horizontal → Center Across Selection.",
            "saw merged cells on this sheet."),
        Rule(TypedNumbers, TimeSpan.FromDays(14),
            "A few formulas have numbers typed into them, like a rate. Put the number in its own cell and point the formulas at it: when it changes, you change one cell.",
            "saw several formulas with numbers typed into them."),
        Rule(ManySheets, TimeSpan.FromDays(30),
            "That's a lot of sheets! Right-click the little arrows at the bottom left to jump straight to any of them.",
            "counted 10 or more sheets in this workbook."),
    ];
}

/// <summary>Labels from either Office add-in, and whether the add-in that sends one is switched on.</summary>
public static class OfficeSignals
{
    public static bool IsAllowed(string? signal) => WordSignals.IsAllowed(signal) || ExcelSignals.IsAllowed(signal);

    /// <summary>
    /// A Word or Excel tip waits until that kind of app is in front, so a label sent just before Excel closed
    /// can't produce an Excel tip in Word. Unknown (app awareness off): don't hold it back.
    /// </summary>
    public static bool InApp(TipInputs inputs, string category) =>
        inputs.Usage.CurrentApp is not { } app || string.Equals(app, category, StringComparison.OrdinalIgnoreCase);

    /// <summary>A label counts only while its own add-in is switched on (and tips are on).</summary>
    public static bool IsSwitchedOn(string signal, Settings.PastySettings settings)
    {
        // Strip leading "-" (gone signal) before checking if the add-in is switched on.
        var id = signal.StartsWith("-") ? signal[1..] : signal;
        return settings.TipsEnabled
            && ((settings.WordAddin && WordSignals.IsAllowed(id)) || (settings.ExcelAddin && ExcelSignals.IsAllowed(id)));
    }
}
