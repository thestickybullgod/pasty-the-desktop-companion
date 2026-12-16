using Pasty.Core.Commands;
using Pasty.Core.Context;
using Pasty.Core.Personality;
using Pasty.Core.Plugins;
using Pasty.Core.Settings;
using Pasty.Core.Tips;

namespace Pasty.Core.Tests;

public class AppTipTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    [Fact]
    public void Every_known_kind_of_app_has_tips_on_windows()
    {
        var library = new AppTipLibrary();
        foreach (var category in new[] { AppClassifier.Writing, AppClassifier.Spreadsheet, AppClassifier.Slides, AppClassifier.Code,
                     AppClassifier.Terminal, AppClassifier.Browser, AppClassifier.Email, AppClassifier.Chat, AppTipLibrary.General })
            Assert.True(library.TipsFor(category, TipOs.Windows).Count >= 3, category);
        Assert.True(library.TipsFor(AppTipLibrary.General, TipOs.Linux).Count >= 3);
    }

    [Fact]
    public void Built_in_tips_are_short_and_unique()
    {
        var all = AppTipLibrary.BuiltIn.SelectMany(p => p.Tips).ToList();
        Assert.All(all, t => Assert.InRange(t.Text.Length, 20, AppTipLibrary.MaxTipLength));
        Assert.Equal(all.Count, all.Select(t => t.Text).Distinct().Count());
    }

    [Fact]
    public void Tips_for_one_os_never_show_on_another()
    {
        var library = new AppTipLibrary();
        Assert.DoesNotContain(library.TipsFor(AppClassifier.Terminal, TipOs.Linux), t => t.Text.Contains("Windows Terminal"));
        Assert.DoesNotContain(library.TipsFor(AppTipLibrary.General, TipOs.Windows), t => t.Text.Contains("GNOME"));
    }

    [Theory]
    [InlineData("excel", "spreadsheet")]
    [InlineData("Word", "writing something")]
    [InlineData("powerpoint", "making slides")]
    [InlineData("code", "coding")]
    public void Slash_tip_can_name_an_app(string asked, string expected)
    {
        var reply = new AppTipLibrary(new Random(1)).Answer(asked, null, TipOs.Windows);
        Assert.Contains(expected, reply.Text);
    }

    [Fact]
    public void Slash_tip_uses_the_app_in_front_or_falls_back_to_general()
    {
        var library = new AppTipLibrary(new Random(1));
        Assert.StartsWith("For working on a spreadsheet:", library.Answer("", AppClassifier.Spreadsheet, TipOs.Windows).Text);

        var general = library.Answer("", null, TipOs.Windows).Text;
        Assert.Contains(general, library.TipsFor(AppTipLibrary.General, TipOs.Windows).Select(t => t.Text));

        // An app Pasty has no pack for (e.g. gaming): general tips, not an error.
        Assert.Contains(library.Answer("", AppClassifier.Gaming, TipOs.Windows).Text,
            library.TipsFor(AppTipLibrary.General, TipOs.Windows).Select(t => t.Text));
    }

    [Fact]
    public void Slash_tip_never_repeats_itself_back_to_back()
    {
        var library = new AppTipLibrary(new Random(7));
        var previous = "";
        for (var i = 0; i < 30; i++)
        {
            var text = library.Answer("excel", null, TipOs.Windows).Text;
            Assert.NotEqual(previous, text);
            previous = text;
        }
    }

    [Fact]
    public void Slash_tip_explains_unknown_topics()
    {
        var reply = new AppTipLibrary().Answer("lawnmower", null, TipOs.Windows);
        Assert.Contains("lawnmower", reply.Text);
        Assert.Contains("excel", reply.Text);
    }

    [Fact]
    public void The_tip_command_is_registered_and_uses_the_app_in_front()
    {
        var registry = new CommandRegistry();
        var plugin = new BuiltInCommandsPlugin(new PersonalityEngine(new PastySettings()), new Random(1),
            new AppTipLibrary(new Random(1)), () => AppClassifier.Browser);
        plugin.Initialize(new Host(registry));
        Assert.True(registry.TryRun("/tip", out var reply));
        Assert.StartsWith("For browsing:", reply.Text);
    }

    [Fact]
    public void App_tips_fire_after_settling_in_and_sound_like_the_paperclip()
    {
        var library = new AppTipLibrary();
        var engine = new TipEngine(new TipBook(null), []);
        engine.AddRules(library.Rules());
        var settings = new PastySettings { TipsEnabled = true };

        var brief = UsageStats.None with { CurrentApp = AppClassifier.Writing, TimeInCurrentApp = TimeSpan.FromMinutes(3) };
        Assert.Null(engine.Next(settings, new TipInputs(SystemSnapshot.Unknown, brief, Now, TipOs.Windows)));

        var settled = brief with { TimeInCurrentApp = TimeSpan.FromMinutes(15) };
        var tip = engine.Next(settings, new TipInputs(SystemSnapshot.Unknown, settled, Now, TipOs.Windows));
        Assert.NotNull(tip);
        Assert.Equal("app-writing", tip.Id);
        Assert.StartsWith("It looks like you're writing something. Want a tip?", tip.Text);
        Assert.Contains("15 minutes", tip.HowIKnew);

        settings.TipsHabits = false;
        Assert.Null(engine.Next(settings, new TipInputs(SystemSnapshot.Unknown, settled, Now, TipOs.Windows)));
    }

    [Fact]
    public void App_tips_rotate_from_day_to_day()
    {
        var rule = new AppTipLibrary().Rules().Single(r => r.Id == "app-spreadsheet");
        var usage = UsageStats.None with { CurrentApp = AppClassifier.Spreadsheet, TimeInCurrentApp = TimeSpan.FromMinutes(20) };
        var today = rule.Text(new TipInputs(SystemSnapshot.Unknown, usage, Now, TipOs.Windows));
        var tomorrow = rule.Text(new TipInputs(SystemSnapshot.Unknown, usage, Now.AddDays(1), TipOs.Windows));
        Assert.NotEqual(today, tomorrow);
    }

    [Fact]
    public void System_tips_outrank_app_tips()
    {
        var engine = new TipEngine(new TipBook(null));
        engine.AddRules(new AppTipLibrary().Rules());
        var usage = UsageStats.None with { CurrentApp = AppClassifier.Code, TimeInCurrentApp = TimeSpan.FromMinutes(20) };
        var tip = engine.Next(new PastySettings { TipsEnabled = true },
            new TipInputs(new SystemSnapshot { Uptime = TimeSpan.FromDays(40) }, usage, Now, TipOs.Windows));
        Assert.Equal("restart", tip?.Id);
    }

    // ------------------------------------------------------------------ plugin packs

    [Fact]
    public void Plugins_can_add_tips_for_new_apps()
    {
        var library = new AppTipLibrary(new Random(2));
        var process = "pastytestpaint" + Guid.NewGuid().ToString("N")[..6];
        library.Add(new AppTipPack("painting", "painting a masterpiece",
            [new AppTip("B picks the brush. Bob Ross would be proud.")], Aliases: ["paint"], ProcessNames: [process + ".exe"]));

        Assert.Equal("painting", AppClassifier.Classify(process));
        Assert.Contains("Bob Ross", library.Answer("paint", null, TipOs.Windows).Text);
        Assert.Contains(library.Rules(), r => r.Id == "app-painting");
    }

    [Fact]
    public void Plugins_cannot_relabel_apps_pasty_already_knows()
    {
        Assert.False(AppClassifier.TryRegister("chrome", "painting"));
        Assert.Equal(AppClassifier.Browser, AppClassifier.Classify("chrome"));
    }

    [Fact]
    public void Plugin_tips_add_to_existing_packs_and_are_tidied()
    {
        var library = new AppTipLibrary();
        var before = library.TipsFor(AppClassifier.Spreadsheet, TipOs.Windows).Count;
        library.Add(new AppTipPack(AppClassifier.Spreadsheet, "ignored for existing packs",
        [
            new AppTip("  Ctrl+Space selects the whole column.  "),
            new AppTip(""),
            new AppTip(new string('x', 1000)),
        ]));
        var tips = library.TipsFor(AppClassifier.Spreadsheet, TipOs.Windows);
        Assert.Equal(before + 2, tips.Count);
        Assert.Contains(tips, t => t.Text == "Ctrl+Space selects the whole column.");
        Assert.All(tips, t => Assert.True(t.Text.Length <= AppTipLibrary.MaxTipLength));
    }

    [Fact]
    public void A_pack_without_a_category_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new AppTipLibrary().Add(new AppTipPack(" ", "x", [new AppTip("A tip that is long enough.")])));
    }

    [Fact]
    public void Hosts_that_predate_tip_packs_still_work()
    {
        // The default interface method keeps older IPastyHost implementations compiling and harmless.
        IPastyHost host = new Host(new CommandRegistry());
        host.AddAppTips(new AppTipPack("x", "y", []));
    }

    private sealed class Host(CommandRegistry commands) : IPastyHost
    {
        public CommandRegistry Commands { get; } = commands;
        public void Say(Utterance utterance) { }
    }
}
