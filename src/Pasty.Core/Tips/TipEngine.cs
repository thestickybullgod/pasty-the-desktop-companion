using System.Text.Json;
using Pasty.Core.Settings;

namespace Pasty.Core.Tips;

/// <summary>
/// What Pasty remembers about tips between runs: which it has shown and when, which you've snoozed or
/// muted, and how many in a row you've waved away. Tip ids and times only; no observations.
/// </summary>
public sealed class TipBook
{
    private readonly string? _path;
    private State _state = new();

    public sealed class State
    {
        public Dictionary<string, DateTime> LastShown { get; set; } = [];
        public Dictionary<string, DateTime> SnoozedUntil { get; set; } = [];
        public HashSet<string> Muted { get; set; } = [];
        public List<DateTime> RecentShows { get; set; } = [];
        public int IgnoredInARow { get; set; }
    }

    public TipBook(string? path)
    {
        _path = path;
        try
        {
            if (path is not null && File.Exists(path))
                _state = JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A broken file only means tips may repeat a little sooner.
        }
    }

    public State Data => _state;

    public IReadOnlyCollection<string> Muted => _state.Muted;

    public void Save()
    {
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still works for this session.
        }
    }
}

/// <summary>
/// Decides whether a tip is due, and which. Keeps tips rare: a daily limit, a minimum gap that
/// grows when tips keep getting waved away, a cooldown per tip, "not now" and "never this tip".
/// Pure logic: the caller supplies the inputs and decides when it's a good moment to ask.
/// </summary>
public sealed class TipEngine
{
    /// <summary>Minimum time between any two tips while the user is engaging with them.</summary>
    public static readonly TimeSpan BaseGap = TimeSpan.FromMinutes(90);
    public static readonly TimeSpan MaxGap = TimeSpan.FromHours(24);
    /// <summary>
    /// Word and Excel tips were invited (the add-in is installed and its pane opened), so they follow any tip
    /// after this, without the backing-off gap; each still has a cooldown of days, and they have their own daily limit.
    /// </summary>
    public static readonly TimeSpan OfficeGap = TimeSpan.FromMinutes(10);
    /// <summary>"Not now" puts a tip away for this long.</summary>
    public static readonly TimeSpan NotNowSnooze = TimeSpan.FromDays(3);
    /// <summary>Tips waved away in a row before the gap starts doubling.</summary>
    public const int PatienceBeforeBackoff = 2;

    private readonly TipBook _book;
    private readonly List<TipRule> _rules;

    public TipEngine(TipBook book, IReadOnlyList<TipRule>? rules = null)
    {
        _book = book;
        _rules = [.. rules ?? TipCatalog.All];
    }

    public IReadOnlyList<TipRule> Rules => _rules;

    /// <summary>Adds rules after the existing ones (lower priority). A rule whose id is already present replaces it.</summary>
    public void AddRules(IEnumerable<TipRule> rules)
    {
        foreach (var rule in rules)
        {
            var existing = _rules.FindIndex(r => r.Id == rule.Id);
            if (existing >= 0) _rules[existing] = rule;
            else _rules.Add(rule);
        }
    }

    /// <summary>Which signal groups the user allows tips to use.</summary>
    public static TipGroup EnabledGroups(PastySettings settings) =>
        !settings.TipsEnabled ? TipGroup.None
            : (settings.TipsSystemHealth ? TipGroup.SystemHealth : 0)
            | (settings.TipsPower ? TipGroup.Power : 0)
            | (settings.TipsHabits ? TipGroup.Habits : 0)
            | (settings.WordAddin || settings.ExcelAddin ? TipGroup.Office : 0);

    /// <summary>The current gap between tips at the default spacing.</summary>
    public TimeSpan CurrentGap => GapFor(BaseGap);

    /// <summary>The chosen time between tips, kept between 5 minutes and a day.</summary>
    public static TimeSpan ChosenGap(PastySettings settings) =>
        TimeSpan.FromMinutes(Math.Clamp(settings.TipGapMinutes, 5, 24 * 60));

    /// <summary>The current gap: the chosen one, doubling for each tip waved away past the first couple.</summary>
    public TimeSpan GapFor(TimeSpan chosen)
    {
        var extra = Math.Max(0, _book.Data.IgnoredInARow - PatienceBeforeBackoff);
        var gap = chosen * Math.Pow(2, Math.Min(extra, 8));
        return gap > MaxGap ? MaxGap : gap;
    }

    public int ShownToday(DateTime now) => _book.Data.RecentShows.Count(t => t.Date == now.Date);

    /// <summary>The next tip worth showing, or null. Doesn't record anything; call <see cref="Shown"/> once it's on screen.</summary>
    public Tip? Next(PastySettings settings, TipInputs inputs)
    {
        var groups = EnabledGroups(settings);
        if (groups == TipGroup.None) return null;

        var now = inputs.Now;
        var data = _book.Data;
        var perDay = settings.TipsPerDay <= 0 ? int.MaxValue : settings.TipsPerDay;   // 0: unlimited
        var sinceLast = data.RecentShows.Count > 0 ? now - data.RecentShows.Max() : TimeSpan.MaxValue;
        var officeShownToday = data.LastShown.Count(s => s.Value.Date == now.Date && _rules.Any(r => r.Id == s.Key && r.Group == TipGroup.Office));
        var chosen = ChosenGap(settings);
        var generalOpen = ShownToday(now) - officeShownToday < perDay && sinceLast >= GapFor(chosen);
        var officeOpen = officeShownToday < perDay && sinceLast >= (chosen < OfficeGap ? chosen : OfficeGap);
        if (!generalOpen && !officeOpen) return null;

        foreach (var rule in _rules)
        {
            if ((groups & rule.Group) == 0) continue;
            if (!(rule.Group == TipGroup.Office ? officeOpen : generalOpen)) continue;
            if (rule.Os != TipOs.Any && rule.Os != inputs.Os) continue;
            if (data.Muted.Contains(rule.Id)) continue;
            if (data.SnoozedUntil.TryGetValue(rule.Id, out var snoozed) && now < snoozed) continue;
            if (data.LastShown.TryGetValue(rule.Id, out var last) && now - last < rule.Cooldown) continue;

            try
            {
                if (!rule.When(inputs)) continue;
                var target = rule.Action?.TargetFor(inputs.Os);
                return new Tip(rule, rule.Text(inputs), rule.HowIKnew(inputs),
                    target is null ? null : rule.Action!.Label, target);
            }
            catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or ArgumentException or KeyNotFoundException)
            {
                // A rule that can't make sense of the inputs just stays quiet.
            }
        }
        return null;
    }

    public void Shown(Tip tip, DateTime now)
    {
        var data = _book.Data;
        data.LastShown[tip.Id] = now;
        data.RecentShows.Add(now);
        data.RecentShows.RemoveAll(t => now - t > TimeSpan.FromDays(2));
        _book.Save();
    }

    /// <summary>The user acted on a tip or asked how Pasty knew: tips are welcome, so the gap resets.</summary>
    public void Engaged()
    {
        _book.Data.IgnoredInARow = 0;
        _book.Save();
    }

    /// <summary>The tip was closed or timed out without a reaction.</summary>
    public void Ignored()
    {
        _book.Data.IgnoredInARow++;
        _book.Save();
    }

    public void NotNow(string id, DateTime now)
    {
        _book.Data.SnoozedUntil[id] = now + NotNowSnooze;
        _book.Data.IgnoredInARow++;
        _book.Save();
    }

    public void Never(string id)
    {
        _book.Data.Muted.Add(id);
        _book.Data.IgnoredInARow++;
        _book.Save();
    }

    /// <summary>Settings → "Bring back muted tips".</summary>
    public void UnmuteAll()
    {
        _book.Data.Muted.Clear();
        _book.Data.SnoozedUntil.Clear();
        _book.Data.IgnoredInARow = 0;
        _book.Save();
    }

    public int MutedCount => _book.Data.Muted.Count;
}
