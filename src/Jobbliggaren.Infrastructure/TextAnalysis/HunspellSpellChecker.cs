using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Microsoft.Extensions.Caching.Memory;
using WeCantSpell.Hunspell;

namespace Jobbliggaren.Infrastructure.TextAnalysis;

/// <summary>
/// <see cref="ISpellChecker"/> via Hunspell (WeCantSpell.Hunspell 7.0.1),
/// language-dispatching. Fas 4 STEG 2 (F4-2, sv_SE DSSO) + STEG 9 (F4-9, en_US).
/// Each dictionary ships as a separate, unmodified data file (Content, not an
/// embedded resource): sv_SE is LGPL-3.0 (BUILD §3.1 copyleft separation) and en_US
/// is permissive SCOWL/Ispell BSD — both located at runtime relative to
/// <see cref="AppContext.BaseDirectory"/>.
///
/// <para>
/// <b>Lazy load.</b> Each <see cref="WordList"/> loads on first
/// <see cref="Check"/>/<see cref="Suggest"/> for that language, not at boot
/// (architect/CTO review). A loaded <see cref="WordList"/> is immutable, so it is
/// shared from this singleton. The one-time load is serialised by a plain monitor; a failed
/// load is NOT cached (the field stays null and the next call retries), avoiding a
/// permanent fault-cache.
/// </para>
///
/// <para>
/// <b>Remembered answers (#2535).</b> The answer for a word the dictionary had to take apart is kept
/// for a short while, so reading the same CV again does not repeat the work. The key is a digest
/// under a random key made for this process: no word from a CV is kept.
/// </para>
///
/// <para>The first <see cref="ISpellChecker"/> consumer is the review engine's C7
/// machine-spelling criterion (Fas 4b PR-6) — a SEPARATE criterion that lights up BOTH
/// dictionaries (Swedish CVs still cite English tech terms via C7's allowlist). C1
/// (Stavning/grammatik) stays NotAssessedV1 (ADR 0071 OQ3) — Hunspell is not a grammar
/// checker, so C7 never takes the grammar half nor the critical slot.</para>
/// </summary>
internal sealed class HunspellSpellChecker : ISpellChecker, IDisposable
{
    /// <summary>Runtime path of the sv_SE DSSO dictionary file (Content, copied to output).</summary>
    internal static string DictionaryPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "TextAnalysis", "sv_SE.dic");

    /// <summary>Runtime path of the sv_SE DSSO affix file (Content, copied to output).</summary>
    internal static string AffixPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "TextAnalysis", "sv_SE.aff");

    /// <summary>Runtime path of the en_US dictionary file (Content, copied to output).</summary>
    internal static string EnglishDictionaryPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "TextAnalysis", "en_US.dic");

    /// <summary>Runtime path of the en_US affix file (Content, copied to output).</summary>
    internal static string EnglishAffixPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "TextAnalysis", "en_US.aff");

    private readonly object _swedishGate = new();
    private readonly object _englishGate = new();
    private volatile WordList? _swedishWordList;
    private volatile WordList? _englishWordList;

    // Bounded in number and in time. The dictionary stops looking at a compound after a time limit of
    // its own, so on a loaded machine it can reject a correct word. The lifetime keeps such an answer
    // from outliving the load that caused it.
    private const int MaxRememberedAnswers = 10_000;
    private static readonly TimeSpan RememberedAnswerLifetime = TimeSpan.FromMinutes(10);

    private readonly MemoryCache _answers = new(new MemoryCacheOptions { SizeLimit = MaxRememberedAnswers });
    private readonly byte[] _digestKey = RandomNumberGenerator.GetBytes(32);

    internal int RememberedAnswers => _answers.Count;

    public SpellCheckOutcome Examine(string word, TextLanguage language)
    {
        ArgumentNullException.ThrowIfNull(word);
        var wordList = GetWordList(language);

        if (IsJudgedByItsParts(word))
        {
            // An entry of the dictionary such as "sol-och-vårare" is still a word of its own.
            var isEntry = wordList.ContainsEntriesForRootWord(word);
            return new SpellCheckOutcome(isEntry, TakenApart: !isEntry);
        }

        var key = Digest(word, language);
        if (_answers.TryGetValue(key, out bool remembered))
        {
            return new SpellCheckOutcome(remembered, TakenApart: true);
        }

        var details = wordList.CheckDetails(word);
        if (details.Correct && !details.Info.HasFlag(SpellCheckResultType.Compound))
        {
            return new SpellCheckOutcome(IsCorrect: true, TakenApart: false);
        }

        var isCorrect = details.Correct
            || (language == TextLanguage.Swedish && IsUnlistedSwedishCompound(wordList, word));
        _answers.Set(key, isCorrect, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = RememberedAnswerLifetime,
        });
        return new SpellCheckOutcome(isCorrect, TakenApart: true);
    }

    // The longest hyphenated word the dictionary is asked about as a whole.
    private const int MaxHyphenatedLength = 30;

    // The caller asks about the parts, so that each look-up is bounded and counted (#2535).
    private static bool IsJudgedByItsParts(string word)
    {
        var hyphen = word.IndexOf('-');
        return hyphen >= 0 && (word.Length > MaxHyphenatedLength || word.IndexOf('-', hyphen + 1) >= 0);
    }

    public void Dispose() => _answers.Dispose();

    private UInt128 Digest(string word, TextLanguage language) =>
        BinaryPrimitives.ReadUInt128LittleEndian(
            HMACSHA256.HashData(_digestKey, Encoding.UTF8.GetBytes($"{(int)language}:{word}")));

    public IReadOnlyList<string> Suggest(string word, TextLanguage language)
    {
        ArgumentNullException.ThrowIfNull(word);

        // A compound that Check accepts is correctly spelled, so it has no suggestions.
        if (Examine(word, language).IsCorrect)
        {
            return [];
        }

        // Materialise Hunspell's lazy IEnumerable<string> to IReadOnlyList so no
        // deferred enumeration leaks past the port (CTO review). Candidates only —
        // the caller never gets an applied correction (CLAUDE.md §5).
        return GetWordList(language).Suggest(word).ToArray();
    }

    // The shortest first and last part of a compound the fallback accepts. Shorter parts let
    // ordinary typos pass, and no longer ones would accept "redo", "nära" and "satt".
    private const int MinCompoundPartLength = 4;

    // A longer token is rarely a word, and every split of it costs several dictionary look-ups.
    // At this length a rejected word costs about what the dictionary already spends on a long
    // compound it accepts, so the fallback does not raise the cost of the most expensive text.
    private const int MaxFallbackWordLength = 30;

    // Ordinary words the dictionary lets end a compound. Two, because the first part could borrow
    // letters from one of them: "projektsam" + "arbete" is "projektsamarbete".
    private static readonly string[] CompoundEndProbes = ["arbete", "miljö"];

    /// <summary>
    /// True for a Swedish compound the dictionary cannot build because its last part carries no
    /// compound flag, such as "produktionsredo" ("redo" is a plain entry, #2100). The last part must
    /// be a dictionary word. The first part must be one the dictionary itself lets begin a compound,
    /// its linking "s" included, which is asked by putting an ordinary last part after it. So
    /// "produktions" qualifies, while "produktion", "arbetade" and a misspelled part do not.
    /// </summary>
    private static bool IsUnlistedSwedishCompound(WordList wordList, string word)
    {
        if (word.Length > MaxFallbackWordLength || !word.All(char.IsLetter))
        {
            return false;
        }

        for (var split = MinCompoundPartLength; split <= word.Length - MinCompoundPartLength; split++)
        {
            var first = word[..split];
            if (wordList.Check(word[split..])
                && CompoundEndProbes.All(end => wordList.Check(first + end)))
            {
                return true;
            }
        }

        return false;
    }

    private WordList GetWordList(TextLanguage language) => language switch
    {
        TextLanguage.Swedish => GetSwedishWordList(),
        TextLanguage.English => GetEnglishWordList(),
        _ => throw new NotSupportedException(
            $"The local NLP tier spell-checks Swedish and English only (ADR 0074); '{language}' is unsupported."),
    };

    private WordList GetSwedishWordList()
    {
        var loaded = _swedishWordList;
        if (loaded is not null)
        {
            return loaded;
        }

        // Double-checked lock: serialise the one-time load (avoids a concurrent
        // double-load) without caching a failed load.
        lock (_swedishGate)
        {
            return _swedishWordList ??= WordList.CreateFromFiles(DictionaryPath, AffixPath);
        }
    }

    private WordList GetEnglishWordList()
    {
        var loaded = _englishWordList;
        if (loaded is not null)
        {
            return loaded;
        }

        lock (_englishGate)
        {
            return _englishWordList ??= WordList.CreateFromFiles(EnglishDictionaryPath, EnglishAffixPath);
        }
    }
}
