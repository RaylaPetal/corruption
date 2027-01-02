using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Corruption.Core;

/// How a character appears on the leaderboard: their name and world, or an alias with neither.
public readonly record struct BoardIdentity(string? Name, string? World, string? Alias)
{
    public static BoardIdentity Real(string name, string world) => new(name, world, null);
    public static BoardIdentity Aliased(string alias) => new(null, null, alias);

    public bool IsAlias => Alias is not null;

    /// One string for the whole identity, to tell whether what was last accepted still stands.
    public string Shown => Alias ?? $"{Name}@{World}";
}

/// The shapes the relay accepts, checked here first so a bad one is never sent. Kept the same as relay/src/rules.ts.
public static partial class BoardNames
{
    [GeneratedRegex(@"^[A-Za-z][A-Za-z'\-]{1,14} [A-Za-z][A-Za-z'\-]{1,14}$")]
    private static partial Regex NameShape();

    [GeneratedRegex("^[A-Za-z]{2,20}$")]
    private static partial Regex WorldShape();

    [GeneratedRegex("^[A-Za-z0-9_'-]+( [A-Za-z0-9_'-]+)*$")]
    private static partial Regex AliasShape();

    public static bool IsCharacterName(string? name) => name is not null && NameShape().IsMatch(name);
    public static bool IsWorld(string? world) => world is not null && WorldShape().IsMatch(world);
    public const int AliasMin = 3;
    public const int AliasMax = 24;

    /// Words with one space between them. It may look like a full name; the page marks it as an alias.
    public static bool IsAlias(string? alias)
        => alias is not null && alias.Length is >= AliasMin and <= AliasMax && AliasShape().IsMatch(alias);

    /// What's wrong with an alias, in words for the player. Null when it can be sent.
    public static string? AliasProblem(string alias)
    {
        if (alias.Length == 0) return "Type an alias first.";
        if (alias.Length is < AliasMin or > AliasMax) return $"An alias is {AliasMin} to {AliasMax} characters.";
        if (alias.Contains("  ")) return "Use one space between words.";
        return IsAlias(alias) ? null : "An alias can only have letters, digits, spaces, hyphens, underscores and apostrophes.";
    }

    [GeneratedRegex("^[A-Za-z0-9_' -]+$")]
    private static partial Regex SearchShape();

    /// What's wrong with a search, in words for the player. Null when it can be sent.
    public static string? SearchProblem(string text)
    {
        if (text.Length < 2) return "Type at least 2 characters.";
        if (text.Length > AliasMax) return $"A search is at most {AliasMax} characters.";
        return SearchShape().IsMatch(text) ? null : "A search can only have letters, digits, spaces, hyphens, underscores and apostrophes.";
    }

    /// The difficulty a character plays on, as the relay names it. Each has its own boards.
    public const string Normal = "normal";

    public static string DifficultyName(Difficulty difficulty) => difficulty.ToString().ToLowerInvariant();

    /// The entry's identifier. The relay never sees the game's own id for the character.
    public static string CharacterId(ulong contentId)
        => BoardRequest.Sha256Hex("corruption-board:v1:" + contentId.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

/// The text of a request to the relay and what gets signed. Kept the same as relay/src/auth.ts.
public static class BoardRequest
{
    public const string EntryPath = "/v1/entry";
    public const string BoardPath = "/v1/board";
    public const string SearchPath = "/v1/search";
    public const string RankedPath = "/v1/ranked";

    public static string Sha256Hex(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static string KeyId(string x, string y) => Sha256Hex($"P-256:{x}:{y}");

    /// What an install signs: the method, the path, the body's hash and the time in seconds.
    public static string SignedText(string method, string path, string body, long timestamp)
        => string.Join('\n', method.ToUpperInvariant(), path, Sha256Hex(body),
            timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// An entry to create or update. An alias entry carries no name and no world.
    public static string EntryBody(string character, BoardIdentity identity, int prestige, int level, string x, string y,
        long xp = 0, string difficulty = BoardNames.Normal)
        => Write(json =>
        {
            json.WriteString("character", character);
            if (identity.Alias is { } alias) json.WriteString("alias", alias);
            else
            {
                json.WriteString("name", identity.Name);
                json.WriteString("world", identity.World);
            }
            json.WriteNumber("prestige", prestige);
            json.WriteNumber("level", level);
            json.WriteNumber("xp", xp);
            json.WriteString("difficulty", difficulty);
            WriteKey(json, x, y);
        });

    public static string DeleteBody(string character, string x, string y)
        => Write(json =>
        {
            json.WriteString("character", character);
            WriteKey(json, x, y);
        });

    private static void WriteKey(Utf8JsonWriter json, string x, string y)
    {
        json.WriteStartObject("publicKey");
        json.WriteString("x", x);
        json.WriteString("y", y);
        json.WriteEndObject();
    }

    private static string Write(Action<Utf8JsonWriter> fields)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            fields(json);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// An install's key as it's kept on disk. It only guards a leaderboard entry, so it isn't encrypted.
public sealed class BoardKeyFile
{
    public string D { get; set; } = "";
    public string X { get; set; } = "";
    public string Y { get; set; } = "";
}

/// This install's signing key: ECDSA P-256.
public sealed class BoardKey : IDisposable
{
    private readonly ECDsa key;

    private BoardKey(ECDsa key)
    {
        this.key = key;
        var q = key.ExportParameters(false).Q;
        X = Base64Url.EncodeToString(q.X!);
        Y = Base64Url.EncodeToString(q.Y!);
    }

    public string X { get; }
    public string Y { get; }
    public string Id => BoardRequest.KeyId(X, Y);

    public static BoardKey Create() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

    /// Null when the file doesn't hold a usable key.
    public static BoardKey? Import(BoardKeyFile? file)
    {
        if (file is null || file.D.Length == 0) return null;
        try
        {
            var parameters = new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = Base64Url.DecodeFromChars(file.D),
                Q = new ECPoint { X = Base64Url.DecodeFromChars(file.X), Y = Base64Url.DecodeFromChars(file.Y) },
            };
            return new BoardKey(ECDsa.Create(parameters));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    public BoardKeyFile Export()
        => new() { D = Base64Url.EncodeToString(key.ExportParameters(true).D!), X = X, Y = Y };

    /// The signature the relay checks: r and s, 32 bytes each.
    public string Sign(string text)
        => Base64Url.EncodeToString(key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public bool Verify(string text, string signature)
        => key.VerifyData(Encoding.UTF8.GetBytes(text), Base64Url.DecodeFromChars(signature), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    public void Dispose() => key.Dispose();
}
