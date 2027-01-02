using System;
using System.Buffers.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Corruption.Core;

/// One character's backup on the relay, as this PC knows it. Saved with the settings.
public sealed class BackupState
{
    /// The code, grouped as the player sees it. Whoever has it can read and replace the backup.
    public string Code { get; set; } = "";

    /// When the backup was last stored. Default before it ever was.
    public DateTime UploadedUtc { get; set; }

    /// The standing that was stored then. A save that's behind it isn't stored by itself: that's what a lost save
    /// looks like, and the backup is the copy worth keeping.
    public int UploadedPrestige { get; set; }
    public int UploadedLevel { get; set; }

    /// What the save looked like when it was stored, from <see cref="MarkOf"/>. Empty before that was kept.
    public string UploadedMark { get; set; } = "";

    /// Stored again this often while the character is played.
    public static readonly TimeSpan Every = TimeSpan.FromHours(24);

    /// And this often when nothing has changed, so a backup in use never reaches the age the relay deletes at.
    public static readonly TimeSpan EveryUnchanged = TimeSpan.FromDays(7);

    /// A few numbers that move whenever the character is played: enough to tell that nothing happened since.
    public static string MarkOf(CharacterSave save)
        => FormattableString.Invariant($"{save.Prestige}:{save.Level}:{Math.Floor(save.Xp)}:{save.Wallet.Sins}:{save.LastSceneDayUtc.Ticks}:{save.StreakDays}:{save.Inventory.Count}");

    /// Whether it's time to store the backup again by itself.
    public bool IsDue(DateTime now, CharacterSave save)
        => now - UploadedUtc >= (UploadedMark.Length > 0 && UploadedMark == MarkOf(save) ? EveryUnchanged : Every);

    public bool IsBehind(int prestige, int level)
        => UploadedUtc != default && (prestige < UploadedPrestige || (prestige == UploadedPrestige && level < UploadedLevel));
}

/// What a backup holds once opened: the progress export as text, and for the leaderboard the install's key and the
/// character's choice, when there were any.
public sealed record BackupContent(string Export, BoardKeyFile? Key, BoardCharacter? Board = null);

/// A backup code and what it does. The code is a random secret made on the player's PC. The relay is only ever told
/// a hash of it, which names the backup, and is sent data encrypted with a key made from it, which it can't read.
public static class BackupCode
{
    /// No I, O, 0 or 1, so a code read aloud or copied by hand doesn't go wrong.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// 24 characters of 5 bits each: 120 bits, far past guessing.
    public const int Length = 24;
    private const int Group = 4;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    /// The most characters of sealed text the relay takes.
    public const int MaxSealedChars = 90000;

    public static string New() => Grouped(RandomNumberGenerator.GetString(Alphabet, Length));

    /// The code as it's kept and shown, from whatever the player pasted: any case, with or without the dashes.
    /// Null when it isn't one.
    public static string? Normalize(string? text)
    {
        var raw = new string((text ?? "").Where(c => c != '-' && !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        return raw.Length == Length && raw.All(Alphabet.Contains) ? Grouped(raw) : null;
    }

    private static string Grouped(string raw) => string.Join('-', Enumerable.Range(0, Length / Group).Select(i => raw.Substring(i * Group, Group)));

    private static string Raw(string code) => code.Replace("-", "");

    /// What the relay knows the backup by. It can't be turned back into the code.
    public static string Id(string code) => BoardRequest.Sha256Hex("corruption-backup:id:" + Raw(code));

    private static byte[] Key(string code) => SHA256.HashData(Encoding.UTF8.GetBytes("corruption-backup:key:" + Raw(code)));

    /// The backup as the text sent to the relay: packed, then encrypted with the code.
    public static string Seal(string code, BackupContent content)
    {
        byte[] packed;
        using (var stream = new MemoryStream())
        {
            using (var gzip = new GZipStream(stream, CompressionLevel.SmallestSize))
                JsonSerializer.Serialize(gzip, new Packed { V = 1, Export = content.Export, Key = content.Key, Board = content.Board });
            packed = stream.ToArray();
        }

        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var sealedBytes = new byte[NonceBytes + packed.Length + TagBytes];
        nonce.CopyTo(sealedBytes, 0);
        using var aes = new AesGcm(Key(code), TagBytes);
        aes.Encrypt(nonce, packed, sealedBytes.AsSpan(NonceBytes, packed.Length), sealedBytes.AsSpan(NonceBytes + packed.Length));
        return Base64Url.EncodeToString(sealedBytes);
    }

    /// What's inside, or null when the text isn't a backup this code opens.
    public static BackupContent? Open(string code, string? sealedText)
    {
        try
        {
            var sealedBytes = Base64Url.DecodeFromChars(sealedText ?? "");
            var length = sealedBytes.Length - NonceBytes - TagBytes;
            if (length <= 0) return null;
            var packed = new byte[length];
            using var aes = new AesGcm(Key(code), TagBytes);
            aes.Decrypt(sealedBytes.AsSpan(0, NonceBytes), sealedBytes.AsSpan(NonceBytes, length), sealedBytes.AsSpan(NonceBytes + length), packed);

            using var gzip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            var opened = JsonSerializer.Deserialize<Packed>(gzip);
            return opened is { V: 1, Export.Length: > 0 } ? new BackupContent(opened.Export, opened.Key, opened.Board) : null;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private sealed class Packed
    {
        public int V { get; set; }
        public string Export { get; set; } = "";
        public BoardKeyFile? Key { get; set; }
        public BoardCharacter? Board { get; set; }
    }
}
