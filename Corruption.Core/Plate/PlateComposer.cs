using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Corruption.Core;

/// <param name="TitleId">The equipped title's id, or null. It may be one this version doesn't know, which shows nothing.</param>
/// <param name="Personality">The personality's id, or null when unknown or not sent.</param>
public readonly record struct PlateValues(int Level, double Arousal, int Prestige = 0, string? TitleId = null, string? Personality = null,
    bool OnStage = false, int Born = 0, int Fathered = 0, bool Doubted = false, string Role = "", string Body = "", string StatusTags = "")
{
    /// Shown after a level and stars that <see cref="LevelWatch"/> doesn't believe.
    public const string DoubtMark = "?";

    public string Doubt => Doubted ? DoubtMark : "";

    public Tier Tier => Progression.TierOf(Level);

    public TitleDef? Title => TitleCatalog.Find(TitleId);

    /// The interest line: the body label, role and status tags. Empty when there's nothing to say.
    public string Interest => InterestBook.Line(Body ?? "", Role ?? "", StatusTags ?? "");
}

/// Where the title line goes: just above the plate text, just below the name, or nowhere.
public enum TitlePosition { Above, Below, Off }

/// The title line: its text and colour. It doesn't change with arousal or glow.
public sealed record PlateTitle(string Text, Vector3 Color);

/// The user's three texts, and how they cycle.
public readonly record struct PlateTexts(string Steady, string Act, string Climax, double CycleSeconds, double ClimaxSeconds);

/// What a character is doing, for choosing their text.
public readonly record struct PlateScene(bool InAct, DateTime? LastClimaxUtc);

/// The text over a nameplate, with its colour and, at high arousal, a glowing outline, and the title line if there is
/// one, and the interest line. Empty text means only the other lines show.
public sealed record RenderedPlate(string Text, Vector3 Color, Vector3? Glow, PlateTitle? Title = null, string Interest = "");

public static partial class PlateComposer
{
    /// The stars come last and show nothing before the first prestige.
    public const string DefaultTemplate = "{tier} ♥ Lv. {level} {prestige}";

    /// Every earlier default, so saved settings can move on. Text the user wrote isn't touched.
    private static readonly string[] OldDefaults = ["{tier} ♥{arousal}", "{tier}", "{tier} Lv {level}", "{tier} ♥ {level}", "{tier} ♥ Lv. {level}"];

    public static string UpgradeTemplate(string template) => OldDefaults.Contains(template) ? DefaultTemplate : template;
    public const string DefaultActTemplate = "♥ {arousal}%";
    public const string DefaultClimaxTemplate = "♥ Climaxing ♥";

    public const double GlowFrom = 80;

    private static readonly Vector3 Red = new(0.95f, 0.1f, 0.15f);

    private static readonly string[] KnownTokens = ["tier", "level", "arousal", "arousalBar", "prestige", "title", "personality", "children", "role", "body", "tags"];

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex TokenPattern();

    public static string Render(string template, PlateValues values)
        => TokenPattern().Replace(template, match => match.Groups[1].Value switch
        {
            "tier" => values.Tier.ToString(),
            "level" => values.Level.ToString(CultureInfo.InvariantCulture) + values.Doubt,
            "arousal" => ArousalNumber(values.Arousal).ToString(CultureInfo.InvariantCulture),
            "arousalBar" => ArousalBar(values.Arousal),
            "prestige" => PrestigeRules.Label(values.Prestige) is { Length: > 0 } stars ? stars + values.Doubt : "",
            "title" => values.Title?.Name ?? "",
            // Easygoing is the plain choice, so it shows nothing, like an unknown one.
            "personality" => PersonaCatalog.FindPersonality(values.Personality) is { } p && p.Id != PersonaIds.Easygoing ? p.Name : "",
            "children" => KinTag.Describe(values.Born, values.Fathered),
            "role" => values.Role ?? "",
            "body" => values.Body ?? "",
            "tags" => values.StatusTags ?? "",
            _ => match.Value,
        });

    /// Tokens the template uses that this version doesn't know, so the editor can flag them.
    public static IReadOnlyList<string> UnknownTokens(string template)
        => TokenPattern().Matches(template).Select(m => m.Groups[1].Value)
            .Where(t => !KnownTokens.Contains(t)).Distinct().ToList();

    public static int ArousalNumber(double arousal) => (int)Math.Floor(Math.Clamp(arousal, 0, 100));

    /// Five hearts, one per 20 arousal.
    public static string ArousalBar(double arousal)
    {
        var filled = Math.Clamp(ArousalNumber(arousal) / 20, 0, 5);
        return new StringBuilder().Insert(0, "♥", filled).Insert(filled, "♡", 5 - filled).ToString();
    }

    public static RenderedPlate Compose(string template, PlateValues values, bool forceGlow = false)
    {
        var t = (float)Math.Clamp(values.Arousal / 100, 0, 1);
        // A token that shows nothing, such as the stars before a prestige, leaves no stray space at either end.
        return new RenderedPlate(WithStage(Render(template, values).Trim(), values), Vector3.Lerp(TierColor(values.Tier), Red, t), forceGlow || values.Arousal >= GlowFrom ? Red : null,
            TitleOf(values), values.Interest);
    }

    public const string StageMarker = "On stage";

    /// A performer's text says they're on stage. Only the text carries it, so it goes wherever the text is switched off.
    private static string WithStage(string text, PlateValues values)
        => !values.OnStage ? text : text.Length == 0 ? StageMarker : $"{text} · {StageMarker}";

    /// The title line alone, for a plate whose text is turned off. Null without a known title.
    public static RenderedPlate? TitleOnly(PlateValues values)
        => TitleOf(values) is { } title ? new RenderedPlate("", Vector3.One, null, title) : null;

    /// The interest line's one colour: a soft rose that doesn't change with arousal.
    public static readonly Vector3 InterestColor = new(0.98f, 0.72f, 0.82f);

    public static PlateTitle? TitleOf(PlateValues values) => values.Title is { } title ? new PlateTitle(title.Name, TitleColor(title)) : null;

    private static readonly Vector3 Gold = new(0.98f, 0.76f, 0.28f);
    private static readonly Vector3 StarGold = new(1f, 0.9f, 0.55f);
    private static readonly Vector3 Silver = new(0.82f, 0.85f, 0.93f);
    private static readonly Vector3 Rose = new(0.98f, 0.55f, 0.7f);
    private static readonly Vector3 UnholyRed = new(0.8f, 0.08f, 0.22f);
    private static readonly Vector3 SinnerViolet = new(0.62f, 0.36f, 0.82f);
    private static readonly Vector3 CreatorIce = new(0.55f, 0.95f, 1f);

    /// By source: level titles in their tier's colour, stars pale gold, achievements gold, hidden and moon silver, shop
    /// rose, Sinner its own dusky violet, and Unholy its own deep red.
    public static Vector3 TitleColor(TitleDef title) => title.Source switch
    {
        _ when title.Id == TitleCatalog.Unholy => UnholyRed,
        _ when title.Id == TitleCatalog.Sinner => SinnerViolet,
        TitleSource.Level => TierColor(Progression.TierOf(title.Level)),
        TitleSource.Prestige => StarGold,
        TitleSource.Achievement => Gold,
        TitleSource.Hidden or TitleSource.Moon => Silver,
        TitleSource.Rank => BoardRanks.Color(BoardRanks.TierOfTitle(title.Id)),
        // Nothing else in the plugin is this colour.
        TitleSource.Creator => CreatorIce,
        _ => Rose,
    };

    /// The text showing right now. The steady text alone when arousal means nothing. During an act, or with any arousal
    /// left, it cycles between arousal and the steady text. Just after a climax it cycles between the climax text, which goes first, and arousal.
    public static RenderedPlate ComposeNow(DateTime now, PlateTexts texts, PlateValues values, PlateScene scene)
    {
        var interval = Math.Max(1, texts.CycleSeconds);
        if (scene.LastClimaxUtc is { } climax && (now - climax).TotalSeconds < texts.ClimaxSeconds)
        {
            var showClimax = (long)Math.Floor((now - climax).TotalSeconds / interval) % 2 == 0;
            return showClimax ? Compose(texts.Climax, values, forceGlow: true) : Compose(texts.Act, values);
        }
        if (!scene.InAct && ArousalNumber(values.Arousal) == 0) return Compose(texts.Steady, values);

        var showArousal = (long)Math.Floor(now.Subtract(DateTime.UnixEpoch).TotalSeconds / interval) % 2 == 0;
        return Compose(showArousal ? texts.Act : texts.Steady, values);
    }

    public static Vector3 TierColor(Tier tier) => tier switch
    {
        Tier.Pure => new Vector3(0.95f, 0.95f, 0.98f),
        Tier.Curious => new Vector3(0.98f, 0.8f, 0.9f),
        Tier.Tempted => new Vector3(0.95f, 0.6f, 0.85f),
        Tier.Tainted => new Vector3(0.8f, 0.45f, 0.9f),
        Tier.Corrupted => new Vector3(0.6f, 0.3f, 0.85f),
        Tier.Depraved => new Vector3(0.45f, 0.15f, 0.65f),
        _ => new Vector3(0.3f, 0.05f, 0.35f),
    };
}
