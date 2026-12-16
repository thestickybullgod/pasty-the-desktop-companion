using Pasty.Core.Context;

namespace Pasty.Core.Tips;

/// <summary>What the habit tips can see: counts and categories only, from the last hour.</summary>
public sealed record UsageStats(
    int CopiesLastHour,
    int AppSwitchesLast10Minutes,
    int DistinctAppsLast10Minutes,
    string? CurrentApp,
    TimeSpan TimeInCurrentApp,
    IReadOnlyList<string>? OfficeSignals = null)
{
    public static readonly UsageStats None = new(0, 0, 0, null, TimeSpan.Zero);
}

/// <summary>
/// Turns the already-anonymised context signals into a few counters for habit tips. Kept in memory
/// only, holds nothing older than an hour, and holds nothing at all unless habit tips are on
/// (the companion only feeds it then). It sees exactly what <see cref="ContextSignal"/> carries: a
/// category and the time it arrived.
/// </summary>
public sealed class UsageTracker
{
    public static readonly TimeSpan Horizon = TimeSpan.FromHours(1);
    public static readonly TimeSpan SwitchWindow = TimeSpan.FromMinutes(10);

    private readonly List<(DateTime At, string Category)> _switches = [];
    private readonly List<DateTime> _copies = [];
    private readonly Dictionary<string, DateTime> _office = [];
    /// <summary>How long a Word signal stays fresh enough to tip about.</summary>
    public static readonly TimeSpan OfficeFreshness = TimeSpan.FromMinutes(15);
    private string? _currentApp;
    private DateTime _currentSince;

    public void Record(ContextSignal signal, DateTime now)
    {
        Prune(now);
        switch (signal.Kind)
        {
            case ContextKind.ActiveApp:
                _switches.Add((now, signal.Category));
                _currentApp = signal.Category;
                _currentSince = now;
                break;
            case ContextKind.Clipboard:
                _copies.Add(now);
                break;
            case ContextKind.Office:
                // A signal starting with "-" means the label no longer applies; remove it rather than record it.
                if (signal.Category.StartsWith("-"))
                    _office.Remove(signal.Category[1..]);
                else
                    _office[signal.Category] = now;
                break;
        }
    }

    /// <summary>The user stepped away: time in the current app starts over when they're back.</summary>
    public void Returned(DateTime now) => _currentSince = now;

    /// <summary>Drops what a source contributed, e.g. when its consent is withdrawn or observing is paused.</summary>
    public void Forget(bool apps, bool copies, bool office = false, Func<string, bool>? keepOffice = null)
    {
        if (office) _office.Clear();
        else if (keepOffice is not null)
            foreach (var label in _office.Keys.Where(l => !keepOffice(l)).ToList()) _office.Remove(label);
        if (apps)
        {
            _switches.Clear();
            _currentApp = null;
        }
        if (copies) _copies.Clear();
    }

    public UsageStats Snapshot(DateTime now)
    {
        Prune(now);
        var recent = _switches.Where(s => now - s.At <= SwitchWindow).ToList();
        var office = _office.Where(o => now - o.Value <= OfficeFreshness).Select(o => o.Key).ToList();
        return new UsageStats(
            _copies.Count,
            recent.Count,
            recent.Select(s => s.Category).Distinct().Count(),
            _currentApp,
            _currentApp is null ? TimeSpan.Zero : now - _currentSince,
            office.Count == 0 ? null : office);
    }

    private void Prune(DateTime now)
    {
        _switches.RemoveAll(s => now - s.At > Horizon);
        _copies.RemoveAll(c => now - c > Horizon);
        foreach (var stale in _office.Where(o => now - o.Value > OfficeFreshness).Select(o => o.Key).ToList())
            _office.Remove(stale);
    }
}
