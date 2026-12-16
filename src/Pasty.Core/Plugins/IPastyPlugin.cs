using Pasty.Core.Commands;
using Pasty.Core.Tips;

namespace Pasty.Core.Plugins;

/// <summary>
/// The extension point. A plugin is a class with a parameterless constructor implementing this
/// interface, in a DLL dropped into %APPDATA%\Pasty\plugins (loaded only if the user enables plugins).
/// </summary>
public interface IPastyPlugin
{
    string Id { get; }
    string DisplayName { get; }
    void Initialize(IPastyHost host);
}

/// <summary>What Pasty exposes to plugins. Deliberately small: no settings, no context sources, no secrets, no observations.</summary>
public interface IPastyHost
{
    CommandRegistry Commands { get; }

    /// <summary>Make Pasty say something. Safe to call from any thread.</summary>
    void Say(Utterance utterance);

    /// <summary>
    /// Adds tips for an app, shown by <c>/tip</c> and (if the user has tips and app awareness on) when that
    /// kind of app has been in front for a while. Use a new category plus <see cref="AppTipPack.ProcessNames"/>
    /// for apps Pasty doesn't know (e.g. "photoshop"), or an existing category to add to Pasty's own tips.
    /// Call from <see cref="IPastyPlugin.Initialize"/>. Plugins only supply text; they never learn what the user does.
    /// </summary>
    void AddAppTips(AppTipPack pack) { }
}
