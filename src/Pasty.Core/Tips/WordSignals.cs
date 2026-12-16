namespace Pasty.Core.Tips;

/// <summary>
/// The only things the Pasty add-in in Word can tell Pasty. The add-in reads the document inside Word and
/// reduces it to one of these ids; the bridge drops anything else. Each id is a tip rule here.
/// </summary>
public static class WordSignals
{
    public const string Letter = "word.letter";
    public const string LongNoHeadings = "word.long-no-headings";
    public const string ManualPageBreaks = "word.manual-page-breaks";
    public const string FakeHeadings = "word.fake-headings";
    public const string Table = "word.table";
    public const string Words1000 = "word.words-1000";
    public const string Words5000 = "word.words-5000";
    public const string Words10000 = "word.words-10000";
    public const string TrackChanges = "word.track-changes";

    /// <summary>The allow-list. Signals are matched exactly; nothing else is ever accepted.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Letter, LongNoHeadings, ManualPageBreaks, FakeHeadings, Table, Words1000, Words5000, Words10000, TrackChanges,
    };

    public static bool IsAllowed(string? signal) => signal is not null && All.Contains(signal);

    private const string Source = "The Pasty add-in in Word ";
    private const string OnlyLabel = " It sent me just that label; your document never leaves Word.";

    private static TipRule Rule(string id, TimeSpan cooldown, string text, string howIKnew, PastyReaction reaction = PastyReaction.Smug) =>
        new("tip-" + id, TipGroup.Office, TipOs.Any, cooldown,
            i => i.Usage.OfficeSignals?.Contains(id) == true && OfficeSignals.InApp(i, Context.AppClassifier.Writing),
            _ => text,
            _ => Source + howIKnew + OnlyLabel,
            Reaction: reaction);

    public static readonly IReadOnlyList<TipRule> Rules =
    [
        Rule(Letter, TimeSpan.FromDays(3),
            "It looks like you're writing a letter. Would you like help? Mailings → Envelopes can print the address for you, and Mailings → Labels does sticky labels.",
            "saw a greeting at the top of your document, the way letters start."),
        Rule(ManualPageBreaks, TimeSpan.FromDays(7),
            "Pressing Enter until a new page starts? Ctrl+Enter inserts a page break, and it stays put when you edit above it.",
            "saw several empty paragraphs in a row."),
        Rule(LongNoHeadings, TimeSpan.FromDays(7),
            "Long document! Give your section titles Heading 1 and Heading 2 styles and Word can build a table of contents and a Navigation Pane for you.",
            "counted over 1,500 words and no Heading styles."),
        Rule(FakeHeadings, TimeSpan.FromDays(7),
            "Those bold lines look like headings. Apply Home → Styles → Heading 1 instead, and they'll show up in the Navigation Pane and a table of contents.",
            "saw short bold lines and no Heading styles."),
        Rule(TrackChanges, TimeSpan.FromDays(3),
            "That's a lot of tracked changes. Review → Next jumps from one to the next, and Accept or Reject handles them one at a time.",
            "counted 20 or more tracked changes."),
        Rule(Table, TimeSpan.FromDays(7),
            "In a table? Tab moves to the next cell, Shift+Tab goes back, and Tab in the very last cell adds a new row.",
            "noticed your cursor is inside a table."),
        Rule(Words10000, TimeSpan.FromDays(30),
            "10,000 words! That's a novella. I'm genuinely impressed, and I'm hard to impress.",
            "saw your word count pass 10,000 (it sends only the milestone).", PastyReaction.Happy),
        Rule(Words5000, TimeSpan.FromDays(14),
            "5,000 words! Ctrl+S, just in case. Then carry on, you're on a roll.",
            "saw your word count pass 5,000 (it sends only the milestone).", PastyReaction.Happy),
        Rule(Words1000, TimeSpan.FromDays(7),
            "1,000 words! Nice. Ctrl+Shift+G shows your word count anytime.",
            "saw your word count pass 1,000 (it sends only the milestone).", PastyReaction.Happy),
    ];
}
