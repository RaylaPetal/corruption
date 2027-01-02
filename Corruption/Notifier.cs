using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;

namespace Corruption;

/// Local feedback in the chat log. This only prints on this client: nothing here reaches any chat channel.
public static class Notifier
{
    private const string Tag = "[Corruption] ";

    /// The game's own purple, from its table of text colours.
    private const ushort Purple = 541;

    public static void Info(string text) => Plugin.ChatGui.Print(new XivChatEntry { Message = Tagged(text) });

    public static void Error(string text) => Plugin.ChatGui.Print(new XivChatEntry { Message = Tagged(text), Type = XivChatType.ErrorMessage });

    /// The message with the plugin's name in purple in front, so its lines stand out in the log.
    private static SeString Tagged(string text) => new SeStringBuilder().AddUiForeground(Tag, Purple).AddText(text).Build();
}
