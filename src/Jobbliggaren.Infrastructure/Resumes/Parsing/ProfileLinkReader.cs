using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Reads the profile links of a CV's contact part (#2356, ADR 0215): LinkedIn, GitHub, a portfolio.
/// A wrong link cannot be corrected while editing is paused, so only what is unambiguously the user's own
/// link is read.
///
/// <para><b>A link is copied, never cut out of what the import reads.</b> The name, the place and the end
/// of the contact block are read off the lines as they were written. Afterwards an item that is nothing but
/// stored links leaves the unsorted text (<see cref="WithoutStoredLinks"/>), and no other text does. So no
/// word can be lost and no other field can change because a link was read.</para>
///
/// <para><b>The contact part ends where its own lines end</b>, not at the next heading the lexicon knows: it
/// is the line with the CV's own e-mail address and the lines joined to it (<see cref="ContactPart"/>). A job
/// or a referee under a heading nobody listed is therefore outside it.</para>
///
/// <para><b>What is a link.</b> A person's page at a known service (linkedin.com/in/…), another address, with
/// or without a label, and a user name after a service's label ("LinkedIn: testa-testsson"). Never
/// anything holding '@', a personnummer or a character that cannot be seen.</para>
///
/// <para><b>Half an address is not looked for by its marks.</b> A cut can leave any letters. An address
/// therefore needs an ending from a list, and one that opens its line is read only below a line that is whole
/// in itself (<see cref="BeginsAbove"/>).</para>
/// </summary>
internal static partial class ProfileLinkReader
{
    /// <param name="Links">The links, each word for word, at most five.</param>
    /// <param name="ByLine">For each preamble line, those of the links that stand on it.</param>
    internal readonly record struct Reading(
        IReadOnlyList<string> Links, IReadOnlyList<IReadOnlyList<string>> ByLine)
    {
        internal static Reading None(int lines) => new([], Enumerable.Repeat<IReadOnlyList<string>>([], lines).ToArray());
    }

    // A label holds at most this many words ("personlig hemsida").
    private const int MaxLabelWords = 2;

    private const int MinProfileNameLength = 2;

    // No contact line is longer. The bound keeps the work in proportion to the text: some of the
    // patterns below cost the square of the length of a line.
    private const int MaxLineLength = 2_000;

    /// <param name="preamble">The lines above the first heading.</param>
    /// <param name="contactBlocks">The lines under each contact heading, one list for each heading.</param>
    /// <param name="hasHeadings">
    /// False when the CV has no heading the parser knows. The preamble is then the whole document, so a
    /// link is read only on the line that carries <paramref name="ownEmail"/>.
    /// </param>
    /// <param name="ownEmail">The CV's own e-mail address.</param>
    /// <param name="lexicon">The parsing lexicon.</param>
    /// <param name="places">The place lexicon.</param>
    internal static Reading Read(
        IReadOnlyList<string> preamble,
        IReadOnlyList<IReadOnlyList<string>> contactBlocks,
        bool hasHeadings,
        string? ownEmail,
        CvParsingLexiconData lexicon,
        CvPlaceLexicon places)
    {
        ArgumentNullException.ThrowIfNull(preamble);
        ArgumentNullException.ThrowIfNull(contactBlocks);

        var links = new List<string>();
        var addresses = new HashSet<string>(StringComparer.Ordinal);
        var byLine = Reading.None(preamble.Count).ByLine.ToArray();
        var hasOwnLine = false;
        foreach (var block in contactBlocks.Prepend(preamble))
        {
            var lines = block.Select(line => ReadLine(line, lexicon, places)).ToArray();
            var own = OwnLine(lines, ownEmail, hasOwnLine);
            if (own < 0 || (!hasHeadings && ownEmail is null))
                continue;

            hasOwnLine = true;
            var (first, last) = hasHeadings ? ContactPart(lines, own, ownEmail) : (own, own);
            for (var i = first; i <= last; i++)
            {
                var read = LinksToRead(lines, i).ToList();
                foreach (var link in read)
                {
                    if (links.Count < PersonalInfo.MaxLinks && addresses.Add(link.Address))
                        links.Add(link.Text);
                }

                if (ReferenceEquals(block, preamble))
                    byLine[i] = [.. read.Select(link => link.Text).Where(links.Contains)];
            }
        }

        return new Reading(links, byLine);
    }

    /// <param name="Lines">The block they stand in.</param>
    /// <param name="First">The first of them.</param>
    /// <param name="Last">The last of them.</param>
    /// <param name="Title">The lines from the user's name to the title at a company that tells whose they are, or null.</param>
    /// <param name="MayHoldTheNumber">Whether a number on the line may be read.</param>
    internal readonly record struct OwnPart(IReadOnlyList<string> Lines, int First, int Last, string? Title, Func<int, bool> MayHoldTheNumber);

    /// <summary>
    /// The contact lines that are surely the user's own, for <see cref="PhoneNumberReader"/> (#2556). They are the same
    /// contact part as for a link, with two demands more. They end at another person's name, at a period or a year, and at
    /// a number that is named as something else; beside an address made of the user's name a name ends nothing. And they are
    /// tied to the user's name: it stands on the first of them or right above it, or the e-mail address is made of it. Then
    /// they begin at that address, or under a contact heading at the first contact line above it. Further down than the top a
    /// number is read only among nothing but contact details (<see cref="HoldsOnlyContactDetails"/>).
    /// </summary>
    /// <param name="blocks">The lines above the first heading, and those under each contact heading.</param>
    /// <param name="lastOfOthers">The lines under the last heading over jobs, educations, references and the like. The user's
    /// own can stand last among them, when they are a column beside the others.</param>
    /// <param name="ownEmail">The CV's own e-mail address.</param>
    /// <param name="name">The name on one of the CV's first two lines, if it has one there.</param>
    /// <param name="lexicon">The parsing lexicon.</param>
    /// <param name="places">The place lexicon.</param>
    internal static IEnumerable<OwnPart> OwnLines(
        IEnumerable<IReadOnlyList<string>> blocks, IReadOnlyList<string> lastOfOthers, string? ownEmail, string? name,
        CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(lastOfOthers);

        if (name is null)
            yield break;

        var all = blocks.Select((block, index) => (block, kind: index == 0 ? BlockKind.Top : BlockKind.Contact))
            .Append((block: lastOfOthers, kind: BlockKind.Other));
        foreach (var (block, kind) in all)
        {
            if (OwnPartOf(block, kind, ownEmail, name, lexicon, places) is { } part)
                yield return part;
        }
    }

    /// <summary>Where a block of lines stands.</summary>
    private enum BlockKind
    {
        /// <summary>Above the first heading, or right below it when it is a contact heading.</summary>
        Top,

        /// <summary>Under a contact heading further down.</summary>
        Contact,

        /// <summary>Under the last heading over jobs, educations, references and the like.</summary>
        Other,
    }

    private static OwnPart? OwnPartOf(
        IReadOnlyList<string> block, BlockKind kind, string? ownEmail, string name, CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        // Among others' lines nothing but the CV's own address says that the user's begin.
        if (kind == BlockKind.Other && (ownEmail is null || !block.Any(line => line.Contains(ownEmail, StringComparison.Ordinal))))
            return null;

        var isTop = kind == BlockKind.Top;
        var lines = block.Select(line => ReadLine(line, lexicon, places)).ToArray();
        var own = OwnLine(lines, ownEmail, hasOwnLine: false);

        // Above the first heading a phone number right below the name needs no e-mail address.
        if (own < 0 && isTop)
            own = OwnLine(lines, ownEmail: null, hasOwnLine: false);

        if (own < 0)
            return null;

        // On the line with an address made of the user's name, a name does not say that the number is another's.
        var holdsTheAddress = ownEmail is not null && lines[own].Emails.Contains(ownEmail);
        var isMadeOfTheName = holdsTheAddress && IsMadeOf(ownEmail!, name)
            && !AnothersNumber.IsSharedAddress([.. block], own, ownEmail!, name, isAmongOthers: kind == BlockKind.Other, lexicon);
        if (!isMadeOfTheName && IsAnothers(lines[own]))
            return null;

        var (first, last) = PhoneNumberReader.EndsTheContactPart(lines[own].Text)
            ? (own, own)
            : ContactPart(lines, own, ownEmail, line => IsAnothers(line)
                || HoldsAYear(line) || PhoneNumberReader.EndsTheContactPart(line.Text));
        var above = Next(lines, first, -1);
        var isBelowAnother = above >= 0 && NamesAnother(lines[above], name, lexicon);

        // Up to the user's name and no further. Lines that do not reach it may be a referee's or an employer's, and
        // the name they stop at is no title of the user's. Above an address made of the user's name it can be
        // one, and so can the user's own role at a company.
        var named = Array.FindLastIndex(lines, own, own - first + 1, line => HoldsTheName(line, name));
        var isBelowARole = named < 0 && isMadeOfTheName && isTop && isBelowAnother && first < own
            && IsARoleAtACompany(lines[above], lexicon, places);
        var isNamed = named >= 0 || IsRightBelow(lines, first, name, holdsTheAddress && isTop
            && (!isBelowAnother || isBelowARole || (first == own && isMadeOfTheName)));
        if (!isNamed && !isMadeOfTheName)
            return null;

        // Without the name only the address says so. Below another's name or a word that may name another ("Kontoret") that is
        // no more than the line it stands on.
        first = named >= 0 ? named
            : isNamed ? first
            : kind == BlockKind.Contact && block.Take(first).All(line => HoldsOnlyContactDetails(line, name, lexicon, places)) ? first
            : own;
        if (kind == BlockKind.Other && !StandsLastAndApart(block, first, last, isNamed))
            return null;

        // Lines apart from the address, with other text right below them, may belong to that text.
        if (last + 1 < lines.Length && !IsBlank(lines[last]))
        {
            var blank = Array.FindLastIndex(lines, last, last - own + 1, IsBlank);
            last = blank < 0 ? last : blank;
        }

        // Further down a number is the user's only on a line of nothing but contact details ("08-465 004 05, Mamma"), with no
        // other line right above it, between it and the own line, or on that line.
        var (from, to) = (own, own);
        var isOfDetails = !isTop && HoldsOnlyContactDetails(block[own], name, lexicon, places);
        while (isOfDetails && from > first && HoldsOnlyContactDetails(block[from - 1], name, lexicon, places))
            from--;
        while (isOfDetails && to < last && HoldsOnlyContactDetails(block[to + 1], name, lexicon, places))
            to++;
        if (from > first)
            from = Math.Min(from + 1, own);

        var texts = block.Take(own).Append(OwnItems(lines[own], ownEmail)).Concat(block.Skip(own + 1))
            .Select(line => IsAPostalAddress(line, places) ? "x" + line : line);
        return new OwnPart(
            [.. texts], first, last,
            isBelowARole ? string.Join('\n', block.Take(above + 1).Skip(Next(lines, above, -1))) : null,
            line => isTop || (line >= from && line <= to && HoldsOnlyContactDetails(block[line], name, lexicon, places)));

        // "Anna Andersson, 08-465 004 05", "Kontakt: Anna Andersson, 08-465 004 05".
        bool IsAnothers(Line line) =>
            HoldsAnotherName(line, name) || new AnothersNumber([], [], name, ownEmail, lexicon, places).IsBesideAnothersName(line.Text);
    }

    // Whether no job or education goes on below the lines, and none right above them holds them: a person at an employer or a
    // school may share one of the user's names.
    private static bool StandsLastAndApart(IReadOnlyList<string> block, int first, int last, bool isNamed) =>
        !block.Skip(last + 1).Any(line => DatePatterns.DateRange().IsMatch(line))
        && (isNamed || (first > 0 && (string.IsNullOrWhiteSpace(block[first - 1]) || DatePatterns.DateRange().IsMatch(block[first - 1]))));

    // "412 58 Göteborg" is no rest of the number above, and "222 22 Privat" may be.
    private static bool IsAPostalAddress(string line, CvPlaceLexicon places) =>
        ContactPatterns.PostalCodeCity().Match(InlineSeparators.Split(line)[0].Trim()) is { Success: true, Index: 0 } address
        && ContactPatterns.IsBarePlace(address.Groups["city"].Value.ToUpperInvariant(), LetterCase.Capitals, places);

    // The own line with "x" for every item beyond the contact details around the address: "testa@example.se | Referens |
    // 08-465 004 05" ends at "Referens", as the lines end at one that holds something else. An item of nothing but digits
    // keeps them: "0000 | testa@example.se" may hold the rest of the number above. "38 år" and "3D-grafiker" do not.
    private static string OwnItems(Line line, string? ownEmail)
    {
        var own = line.Items.FindIndex(item => ownEmail is not null && item.Text.Contains(ownEmail, StringComparison.Ordinal));
        if (own < 0)
            own = line.Items.FindIndex(item => Array.Exists(item.Words, PreambleResidue.CarriesContactSpan));

        var first = own;
        while (first > 0 && IsMadeOfDetails(line.Items[first - 1]))
            first--;

        var last = own;
        while (last < line.Items.Count - 1 && IsMadeOfDetails(line.Items[last + 1]))
            last++;

        return string.Concat(line.Items.Select((item, i) => item.GlueBefore + (i < first || i > last ? RestOfANumber(item.Text) + "x" : item.Text)));

        static string RestOfANumber(string text) =>
            InlineSeparators.TrimGlue(text) is var bare && !ContactPatterns.IsPhoneShaped(bare)
                && bare.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c)) ? bare : string.Empty;

        static bool IsMadeOfDetails(Item item) =>
            item.IsEmpty || item.IsContactText || item.IsName || (item.Words is [var word] && IsDetailCaption(word));
    }

    // The name stands on the line above. A title may stand between it and an e-mail address.
    private static bool IsRightBelow(Line[] lines, int first, string name, bool mayHaveATitle)
    {
        var above = Next(lines, first, -1);
        return above >= 0 && (HoldsTheName(lines[above], name)
            || (mayHaveATitle && !lines[above].Text.Any(c => c == ':' || char.IsDigit(c))
                && Next(lines, above, -1) is >= 0 and var next && HoldsTheName(lines[next], name)));
    }

    // "Säljare Exempel AB 2019-2023" in front of a postal address, or right above it, is no street.
    private static bool HoldsAYear(Line line) =>
        !IsADate(line) && line.Items.Exists(item => !item.IsEmpty && (item.IsContactText
            ? item.Links.Count == 0 && Year().IsMatch(item.Text) && !Array.Exists(item.Words, PreambleResidue.CarriesContactSpan)
            : Year().IsMatch(line.Text)));

    private static bool IsBlank(Line line) => string.IsNullOrWhiteSpace(line.Text);

    // The next line with text in it, or -1.
    private static int Next(Line[] lines, int index, int step)
    {
        do
        {
            index += step;
        }
        while (index >= 0 && index < lines.Length && IsBlank(lines[index]));

        return index < lines.Length ? index : -1;
    }

    private static bool HoldsTheName(Line line, string name) => line.Items.Exists(item => item.IsName && IsSameName(item.Words[0], name));

    private static bool HoldsAnotherName(Line line, string name) =>
        line.Items.Exists(item => item.IsName && !item.IsContactText && !IsAFormOf(item.Words[0], name));

    // "Anna Andersson", "Anna Andersson – Konsultchef", "Konsultchef (Anna Andersson)", "Exempel Bygg och Anläggning AB".
    private static bool NamesAnother(Line line, string name, CvParsingLexiconData lexicon) =>
        HoldsAnotherName(line, name) || Array.Exists(DashOrBracket().Split(line.Text), part => lexicon.IsOrganisation(part)
            || (ContactPatterns.TryPersonName(part, lexicon.NameParticles, out var other) && !IsAFormOf(other, name)));

    // "Säljare på Exempel AB", "Säljare, Exempel AB, Göteborg": a role the import knows, and then only what is written as a
    // company or a place. Any other word may name the person whose number follows, and "Software Engineer" is written like
    // a name.
    private static bool IsARoleAtACompany(Line line, CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        if (line.IsTooLong)
            return false;

        var parts = PartsOf(line.Text, lexicon);
        var header = new DottedHeader(lexicon, places);
        if (parts is not [var role, .. var others] || !header.NamesARole(role, ParsedSectionKind.Experience)
            || ContactPatterns.TryPersonName(role, lexicon.NameParticles, out _))
        {
            return false;
        }

        // The name of a company is known by the check that a header with a dot uses (#2574): the whole part is one, and it
        // does not open with a role of its own.
        var bareRole = OccupationTitles.WithoutLeadingModifiers(role);
        var employers = new EmployerFirstHeader(lexicon, places);
        return others.TrueForAll(part => employers.IsPlace(part)
            || (header.NamesARoleAndItsEmployer($"{bareRole}, {part}") && !HoldsAWordBesideAName(part, lexicon)));
    }

    /// <summary>
    /// Whether everything on the line may stand among the user's contact details: a detail with at most a word for one, the
    /// user's name, a place, a street, a title that the import knows, or a word about the user ("Körkort B"). "Kontoret" and "Sambo: 08-465 004 05" may be another's.
    /// Digits alone name nobody.
    /// </summary>
    internal static bool HoldsOnlyContactDetails(string text, string name, CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        if (!text.Any(char.IsLetter))
            return true;

        var line = ReadLine(text, lexicon, places);
        if (line.IsTooLong || PhoneNumberReader.EndsTheContactPart(text))
            return false;

        var header = new EmployerFirstHeader(lexicon, places);
        return line.IsCaption || IsADate(line) || line.Items.TrueForAll(MayStand);

        bool MayStand(Item item) => item.IsEmpty || (item.IsContactText && !IsAnUnknownAddress(item)) || !item.Text.Any(char.IsLetter) || IsAPlace(item) || IsAStreet(item.Text) || IsAWholeAddress(item.Text) || IsAboutTheUser(item.Text)
            || (item.IsName ? IsAFormOf(item.Words[0], name) || IsARole(item.Text, lexicon, places)
                : item.Links.Count == 0 && item.Words is [var word] && (IsDetailCaption(word) || IsARole(word, lexicon, places)
                    || (char.IsAsciiDigit(word[^1]) && name.Split(' ').Any(part => part.Length > 2 && word.Contains(part, StringComparison.OrdinalIgnoreCase)))));

        bool IsAPlace(Item item) => header.IsPlace(item.Text) || (item.Text.Trim().Split(' ') is [var direction, _]
            && ProfileLinkVocabulary.Shipped.WordsBeforeAPlace.Contains(direction.ToLowerInvariant()));

        // "Kontoret Storgatan 5, 412 58 Göteborg", "Kontoret: 412 58 Göteborg", "Ort: Kontoret Storgatan 5".
        bool IsAnUnknownAddress(Item item)
        {
            if (item.Links.Count > 0 || IsAStreet(item.Text))
                return false;

            if (ContactPatterns.PostalCodeCity().Match(item.Text) is not { Success: true } postal)
                return item.Text.Any(char.IsDigit) && !IsContactDetail(item.Text);

            var before = InlineSeparators.TrimGlue(PreambleResidue.StripContactSpans(item.Text[..postal.Index]).Remainder);
            return before.Length > 0 && !IsCaption(before) && !IsAStreet(before);
        }

        // "Exempelgatan 5 412 58 Göteborg".
        static bool IsAWholeAddress(string item) =>
            ContactPatterns.PostalCodeCity().Match(item) is { Success: true } postal && IsAStreet(item[..postal.Index]);

        // "Exempelgatan 1", "Norra Exempelvägen 12 B, lgh 1101", "Box 12".
        static bool IsAStreet(string item)
        {
            // "Adress: Exempelgatan 1".
            var words = (item.Split(':') is [var caption, var address] && IsDetailCaption(caption) ? address : item).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var street = Array.FindIndex(words, word => word.All(char.IsLetter) && ProfileLinkVocabulary.Shipped.StreetEndings.Any(ending => word.EndsWith(ending, StringComparison.OrdinalIgnoreCase)));
            // "Kontoret Storgatan 5" is an employer's.
            return (street == 0 || (street == 1 && ProfileLinkVocabulary.Shipped.WordsBeforeAPlace.Contains(words[0].ToLowerInvariant()))) && street + 1 < words.Length && char.IsAsciiDigit(words[street + 1][0])
                && words[(street + 2)..].All(word => word.Length == 1 || char.IsAsciiDigit(word[0]) || word.Equals("lgh", StringComparison.OrdinalIgnoreCase));
        }

        // "Körkort B", "Nationalitet: Svensk", "LinkedIn: Testa Testsson", "Säljare och projektledare".
        bool IsAboutTheUser(string item) =>
            (item.Split([' ', ':'], StringSplitOptions.RemoveEmptyEntries) is { Length: <= 2 } words
                && Array.Exists(words, word => ProfileLinkVocabulary.Shipped.WordsAboutTheUser.Contains(word.ToLowerInvariant())))
            || IsDetailCaption(item)
            || (item.Split(':') is [var service, var user] && IsServiceCaption(service) && IsAFormOf(user.Trim(), name))
            || (item.Split([" och ", " and ", " & "], StringSplitOptions.None) is { Length: > 1 } roles && Array.TrueForAll(roles, role => IsARole(role, lexicon, places)));
    }

    /// <summary>Whether the line is a company's name and nothing else. "Software Engineer, Exempel AB" is a title.</summary>
    internal static bool IsOnlyACompany(string line, CvParsingLexiconData lexicon, CvPlaceLexicon places) =>
        PartsOf(line, lexicon) is [var company] && lexicon.IsOrganisation(company) && !OpensWithARole(line, lexicon, places);

    // Whether the first thing on the line is a role the import knows ("Säljare på Exempel AB").
    private static bool OpensWithARole(string line, CvParsingLexiconData lexicon, CvPlaceLexicon places) =>
        PartsOf(line, lexicon) is [var role, ..] && !ContactPatterns.TryPersonName(role, lexicon.NameParticles, out _)
        && new DottedHeader(lexicon, places).NamesARole(role, ParsedSectionKind.Experience);

    /// <summary>Whether the text is a role the import knows ("Software Engineer").</summary>
    internal static bool IsARole(string text, CvParsingLexiconData lexicon, CvPlaceLexicon places) =>
        new DottedHeader(lexicon, places).NamesARole(text.Trim(), ParsedSectionKind.Experience);

    /// <summary>
    /// Whether the line opens with such a role, and holds a person beside the workplace ("Säljare, Exempel AB (Anna Andersson)").
    /// One part more is the workplace, whether the import knows it or not ("Säljare, Volvo Cars").
    /// </summary>
    internal static bool NamesAnotherBesideARole(string line, CvParsingLexiconData lexicon, CvPlaceLexicon places) =>
        !DatePatterns.DateRange().IsMatch(line) && OpensWithARole(line, lexicon, places)
        && PartsOf(line, lexicon).Skip(1).Where(part => !IsARole(part, lexicon, places) && !new EmployerFirstHeader(lexicon, places).IsPlace(part)).ToList()
            is { Count: > 1 } others
        && others.Exists(part => !lexicon.IsOrganisation(part) && ContactPatterns.TryPersonName(part, lexicon.NameParticles, out _));

    /// <summary>The parts of a header line, cut at the marks that can stand between them.</summary>
    internal static List<string> PartsOf(string line, CvParsingLexiconData lexicon) =>
        [.. DashOrBracket().Split(line).SelectMany(InlineSeparators.Split).SelectMany(part => WithoutJoiners(part, lexicon))
            .Select(part => part.Trim()).Where(part => part.Length > 0)];

    // "Exempel ring Anna AB", "Kontakt Anna Andersson Exempel AB", "Kontaktperson Anna Andersson Exempel AB": a word in lower
    // case that is longer than "och" and not the last ("Exempels kommun"), or one for a contact or a contact detail.
    private static bool HoldsAWordBesideAName(string part, CvParsingLexiconData lexicon)
    {
        var words = part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var contacts = lexicon.HeadingMap.Where(heading => heading.Value == ParsedSectionKind.Contact && !heading.Key.Contains(' ', StringComparison.Ordinal))
            .Select(heading => heading.Key).ToList();
        return words.SkipLast(1).Any(word => word.Length > "och".Length && char.IsLower(word[0]))
            || Array.Exists(words, word => IsDetailCaption(word) || contacts.Exists(contact => word.StartsWith(contact, StringComparison.OrdinalIgnoreCase)));
    }

    // "Säljare på Exempel AB" holds "Säljare" and "Exempel AB".
    private static string[] WithoutJoiners(string part, CvParsingLexiconData lexicon) =>
        string.Join(' ', part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => lexicon.IsWorkplacePreposition(word) || CvLineShapes.NamesWorkplace($" {word.ToLowerInvariant()} ") ? "\n" : word))
            .Split('\n');

    private static bool IsSameName(string one, string other) =>
        string.Equals(WhiteSpace().Replace(one, " "), WhiteSpace().Replace(other, " "), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether every word of one of the names is in the other ("Testa Maria Testsson", "Testa Testsson").</summary>
    internal static bool IsAFormOf(string one, string other)
    {
        var (words, others) = (Words(one), Words(other));
        return words.IsSubsetOf(others) || others.IsSubsetOf(words);

        static HashSet<string> Words(string name) =>
            name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // "testa.testsson@", "ttestsson@", "testa85@": the letters are one of the names, and at most the initials of the
    // others. Another person may share one of the names ("testa.andersson@", "a.testsson@").
    internal static bool IsMadeOf(string email, string name)
    {
        var letters = string.Concat(Letters().Matches(Plain(email[..email.IndexOf('@', StringComparison.Ordinal)])).Select(word => word.Value));
        var (hasAName, initials) = (false, string.Empty);
        foreach (var part in Letters().Matches(Plain(name)).Select(part => part.Value).OrderByDescending(part => part.Length))
        {
            var at = letters.IndexOf(part, StringComparison.Ordinal);
            if (at < 0)
            {
                initials += part[0];
                continue;
            }

            letters = letters.Remove(at, part.Length);
            hasAName |= part.Length >= MinSharedLetters;
        }

        return hasAName && letters.Length <= initials.Length && letters.All(initials.Contains);
    }

    /// <summary>"testa.testsson@", "testa85@", and not "testsson@".</summary>
    internal static bool HoldsTheFirstName(string email, string name) =>
        Plain(name.Split(' ', '-')[0]) is { Length: >= MinSharedLetters } first
        && Plain(email[..email.IndexOf('@', StringComparison.Ordinal)]).Contains(first, StringComparison.Ordinal);

    private const int MinSharedLetters = 3;

    // "Åsa" is written "asa" in an address.
    private static string Plain(string text) => string.Concat(
        string.Concat(text.Select(c => char.IsLetter(c) ? c : ' ')).ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    /// <summary>
    /// The text without the items that are nothing but links in <paramref name="links"/>. An item that also
    /// holds other words stays whole, and so does a link that is not stored word for word.
    /// </summary>
    /// <param name="text">What is left of one preamble line.</param>
    /// <param name="links">The stored links that were read on that line.</param>
    internal static string WithoutStoredLinks(string text, IReadOnlyList<string> links)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(links);

        if (links.Count == 0)
            return text;

        var items = Items(text);
        var leaves = items.ConvertAll(item =>
            item.Links.Count > 0 && item.Words.Length == 0 && item.Links.All(link => links.Contains(link.Text)));
        if (!leaves.Contains(true))
            return text;

        var rest = Rebuild(text, items, leaves);
        return HoldsText(rest) ? rest : string.Empty;
    }

    // ── Where the contact part begins and ends ──────────────────────────────────────────────────────

    // The line the contact part grows from: the first with the CV's own e-mail address. In a CV without an
    // address it is the first line with a phone number or a postal address, once for the whole CV.
    private static int OwnLine(Line[] lines, string? ownEmail, bool hasOwnLine) =>
        ownEmail is not null ? Array.FindIndex(lines, line => line.Emails.Contains(ownEmail))
        : hasOwnLine ? -1
        : Array.FindIndex(lines, line => line.CarriesContactText);

    // Every line joined to the own line, up and down, through lines that are made of contact details.
    private static (int First, int Last) ContactPart(Line[] lines, int own, string? ownEmail, Func<Line, bool>? ends = null)
    {
        var first = own;
        while (first > 0 && IsJoined(first - 1))
            first--;

        var last = own;
        while (last < lines.Length - 1 && IsJoined(last + 1))
            last++;

        return (first, last);

        // Where the end is asked for, a date of birth joins in every form.
        bool IsJoined(int index) => ends is null
            ? Joins(lines, index, own, ownEmail)
            : (Joins(lines, index, own, ownEmail) || IsADate(lines[index])) && !ends(lines[index]);
    }

    private static bool IsADate(Line line) =>
        !line.IsTooLong && PhoneNumberReader.WithoutAFullDate(line.Text) is { } rest
        && (rest.Length == 0 || UnknownLabel().IsMatch(rest));

    private static bool Joins(Line[] lines, int index, int own, string? ownEmail)
    {
        var line = lines[index];

        // Somebody else's address: a referee's lines begin here.
        if (line.IsTooLong || line.Emails.Any(email => email != ownEmail))
            return false;

        if (line.IsCaption || line.Items.TrueForAll(item => item.IsEmpty || item.IsContactText))
            return true;

        // A name is the user's own only above the own line.
        return (index + 1 < lines.Length && line.Items is [var street] && lines[index + 1].Items is [var next, ..] && IsStreetOf(street, next))
            || (index < own && line.Items.TrueForAll(item => item.IsEmpty || item.IsContactText || item.IsName));
    }

    // ── One line ────────────────────────────────────────────────────────────────────────────────────

    // The links to read on a line: none beside a sentence, and never half an address. A comma also stands
    // inside a sentence, so items it holds together are read only when every one of them is contact text, a
    // link, a name or a place.
    private static IEnumerable<Link> LinksToRead(Line[] lines, int index)
    {
        var line = lines[index];
        if (line.IsTooLong || line.HoldsProse)
            yield break;

        var (skipsFirst, skipsLast) = (BeginsAbove(lines, index), GoesOnBelow(lines, index));
        for (var start = 0; start < line.Items.Count;)
        {
            var end = start + 1;
            while (end < line.Items.Count && line.Items[end].FollowsComma)
                end++;

            var isRead = IsWhole(line.Items.GetRange(start, end - start));
            for (; start < end; start++)
            {
                var links = line.Items[start].Links;
                for (var i = 0; isRead && i < links.Count; i++)
                {
                    var isCut = (skipsFirst && start == 0 && i == 0)
                        || (skipsLast && start == line.Items.Count - 1 && i == links.Count - 1);
                    if (!isCut)
                        yield return links[i];
                }
            }
        }
    }

    private static bool IsWhole(List<Item> items) =>
        items.TrueForAll(item => item.IsEmpty || item.IsContactText || item.IsName);

    // Whether the address that opens the line may be the second half of one, or the last word of a sentence.
    // Any letters can stand before a cut, so the question is whether the line above is whole in itself: it is
    // empty or a caption, or it ends in a caption with a colon, a name, whole contact details or a whole link.
    private static bool BeginsAbove(Line[] lines, int index)
    {
        if (index == 0 || lines[index].Items[0] is not { Links: [{ SaysWhereItBegins: false, Start: var start }, ..] } item
            || HoldsText(item.Text[..start]))
        {
            return false;
        }

        var above = lines[index - 1];
        if (above.IsTooLong)
            return true;

        var first = above.Items.Count - 1;
        while (above.Items[first].FollowsComma)
            first--;

        var endsInACaption = above.IsCaption
            || (above.Items[^1] is { Links.Count: 0, Words: [[.., ':'] caption] } && IsCaption(caption));
        return MayGoOn(above.Text, 0, above.Text.Length) || (!endsInACaption && !IsWhole(above.Items[first..]));
    }

    private static bool EndsInAWholeLink(Line line) =>
        line.Items[^1] is { Links: [.., var link] } item && !HoldsText(item.Text[(link.Start + link.Text.Length)..]);

    // Whether the line's last link may go on in the line below. When it cannot be told, the link is left:
    // half an address leads to another page, perhaps another person's.
    private static bool GoesOnBelow(Line[] lines, int index)
    {
        if (index + 1 >= lines.Length || !EndsInAWholeLink(lines[index]))
            return false;

        var below = lines[index + 1];
        if (below.IsTooLong)
            return true;

        var text = below.Text[(Words().Match(below.Text) is { Success: true } word ? word.Index : 0)..].TrimEnd();
        var item = below.Items[0];
        if (item.IsEmpty || item.IsContactText || (below.IsCaption && text[^1] is ':' or ')')
            || item.Links is [{ Start: var start }, ..] && !HoldsText(item.Text[..start]))
        {
            return false;
        }

        // A mark and a space open a list item.
        if (InlineSeparators.GlueGlyphs.Contains(text[0]))
            return text.Length > 1 && !char.IsWhiteSpace(text[1]);

        // After a slash any word may be the next part of the path, but not after a LinkedIn page of a person.
        var link = lines[index].Items[^1].Links[^1];
        return !char.IsUpper(text[0]) || (link.Text.EndsWith('/') && !IsUnderAPathForPeople(link.Address));
    }

    private static Line ReadLine(string text, CvParsingLexiconData lexicon, CvPlaceLexicon places)
    {
        if (text.Length > MaxLineLength)
            return new Line(text, [], IsTooLong: true, IsCaption: false, []);

        var items = Items(text);
        var lineCase = CvLineShapes.CaseOf(text);
        for (var i = 0; i < items.Count; i++)
        {
            var (words, hasLinks) = (items[i].Words, items[i].Links.Count > 0);

            // What stands on each side of a link is judged apart: two numbers are never read as one. A place
            // or a name is an item of its own, never what stands before a link in the same item.
            items[i] = items[i] with
            {
                IsContactText = Array.TrueForAll(words, word => IsContactDetail(word) || (hasLinks && IsNote(word)))
                    || (!hasLinks && !PartOfAnAddress().IsMatch(words[0]) && (ContactPatterns.TryLabelledValue(words[0], lexicon.LocationLabels, out _)
                        || ContactPatterns.IsBarePlace(words[0], lineCase, places))),
                IsName = !hasLinks && words.Length == 1 && !PartOfAnAddress().IsMatch(words[0])
                    && !IsCaption(FirstWord().Match(words[0]).Value)
                    && ContactPatterns.TryPersonName(words[0], lexicon.NameParticles, out _),
            };
        }

        // "Exempelgatan 1, 412 58 Göteborg".
        for (var i = 0; i + 1 < items.Count; i++)
        {
            if (IsStreetOf(items[i], items[i + 1]))
                items[i] = items[i] with { IsContactText = true };
        }

        var emails = ContactPatterns.Email().Matches(text).Select(match => match.Value).ToArray();
        return new Line(text, items, IsTooLong: false, IsCaption(text), emails);
    }

    // A street with its number, right before a postal address.
    private static bool IsStreetOf(Item item, Item next) =>
        item is { Links.Count: 0, Words: [var street] }
        && street.Any(char.IsDigit) && !EntryBoundaries.IsProseLine(street)
        && next.Words is [var address, ..]
        && ContactPatterns.PostalCodeCity().Match(address) is { Success: true, Index: 0 };

    // An e-mail address, a phone number or a postal address, with at most a label in front of it.
    private static bool IsContactDetail(string words)
    {
        if (ContactPatterns.Email().Matches(words).Any(email => !IsWholeEmail(words, email)))
            return false;

        var (remainder, consumed) = PreambleResidue.StripContactSpans(words);
        remainder = InlineSeparators.TrimGlue(remainder);
        return consumed && (remainder.Length == 0 || UnknownLabel().IsMatch(remainder) || IsCaption(remainder));
    }

    // "testa@student.exempel-" is cut off, and so may "testa@student.exempelsko" be.
    private static bool IsWholeEmail(string text, Match email)
    {
        var end = email.Index + email.Length;
        return (end == text.Length || !(char.IsLetterOrDigit(text[end]) || text[end] is '-' or '_' or '.'))
            && IsListed(email.Value[(email.Value.LastIndexOf('.') + 1)..].ToLowerInvariant());
    }

    // An ending that an address with http or www in front of it, or an e-mail address, may have.
    private static bool IsListed(string top) =>
        ProfileLinkVocabulary.Shipped.TopDomains.Contains(top) || ProfileLinkVocabulary.Shipped.TopDomainsAfterWww.Contains(top);

    // "(LinkedIn)", which LinkedIn's own PDF writes after the address.
    private static bool IsNote(string text) => text is ['(', .. var word, ')'] && IsCaption(word);

    // "Telefon", "E-post:", "LinkedIn", "(LinkedIn)": a word that names what stands beside it, above or below.
    private static bool IsCaption(string text)
    {
        var bare = InlineSeparators.TrimGlue(text);
        var word = (bare is ['(', .. var inner, ')'] ? inner : bare).TrimEnd(':', '.').ToLowerInvariant();
        var known = ProfileLinkVocabulary.Shipped;
        return known.Captions.Contains(word) || known.ServiceLabels.Contains(word) || known.SiteLabels.Contains(word);
    }

    /// <summary>Whether the text is a word for a contact detail, and not for a service or a site.</summary>
    internal static bool IsDetailCaption(string text) => ProfileLinkVocabulary.Shipped.Captions.Contains(Word(text));

    /// <summary>Whether the text is a word for a phone number.</summary>
    internal static bool IsPhoneCaption(string text) => ProfileLinkVocabulary.Shipped.PhoneCaptions.Contains(Word(text));

    /// <summary>Whether the word is a number, an address or a word for a contact detail, a service or a site.</summary>
    internal static bool IsAContactWord(string word) =>
        !word.Any(char.IsLetter) || IsCaption(word) || ContactPatterns.Email().IsMatch(word)
        || (Address().Match(InlineSeparators.TrimGlue(word)) is { Success: true } address && IsListed(address.Groups["top"].Value.ToLowerInvariant()));

    /// <summary>Whether the text is only a word for a service or a site ("LinkedIn").</summary>
    internal static bool IsServiceCaption(string text) => IsCaption(text) && !IsDetailCaption(text);

    private static string Word(string text) => InlineSeparators.TrimGlue(text).TrimEnd(':', '.').ToLowerInvariant();

    // ── Items ───────────────────────────────────────────────────────────────────────────────────────

    private sealed record Line(
        string Text, List<Item> Items, bool IsTooLong, bool IsCaption, IReadOnlyList<string> Emails)
    {
        internal bool CarriesContactText =>
            Items.Exists(item => Array.Exists(item.Words, PreambleResidue.CarriesContactSpan));

        internal bool HoldsProse => Items.Exists(item =>
            !item.IsContactText && !item.IsName && Array.Exists(item.Words, EntryBoundaries.IsProseLine));
    }

    /// <summary>What stands between two separators.</summary>
    /// <param name="Text">The item, word for word.</param>
    /// <param name="GlueBefore">The separator in front of it.</param>
    /// <param name="Links">The links in it, in order.</param>
    /// <param name="Words">The other text: before, between and after the links, each trimmed.</param>
    private sealed record Item(string Text, string GlueBefore, IReadOnlyList<Link> Links, string[] Words)
    {
        internal bool IsContactText { get; init; }

        internal bool IsName { get; init; }

        internal bool IsEmpty => Links.Count == 0 && Words.Length == 0;

        // The other separators keep two items apart.
        internal bool FollowsComma => GlueBefore is "," or ";";
    }

    /// <param name="Text">The link word for word, its label included.</param>
    /// <param name="Address">What it points at, for the comparison with the links already read.</param>
    /// <param name="Start">Where it starts in the item.</param>
    /// <param name="SaysWhereItBegins">It has a label (a word for a site only with a colon), or it is a LinkedIn page of
    /// a person ("linkedin.com/in/testa"), so it is not the second half of something.</param>
    private readonly record struct Link(string Text, string Address, int Start, bool SaysWhereItBegins);

    private static List<Item> Items(string line)
    {
        var items = new List<Item>();
        var start = 0;
        var glue = string.Empty;
        foreach (Match separator in InlineSeparators.Pattern().Matches(line))
        {
            items.Add(ReadItem(line[start..separator.Index], glue));
            glue = separator.Value;
            start = separator.Index + separator.Length;
        }

        items.Add(ReadItem(line[start..], glue));
        return items;
    }

    private static Item ReadItem(string text, string glue)
    {
        var words = Words().Matches(text);
        var links = new List<Link>();
        var others = new List<string>();
        var from = 0;
        for (var i = 0; i < words.Count; i++)
        {
            if (!TryLink(text, words, ref i, out var link)
                || MayGoOn(text, from, link.Start)
                || (EndsInDigits().IsMatch(link.Text) && GoesOnInDigits(text, link.Start + link.Text.Length)))
            {
                continue;
            }

            links.Add(link);
            others.Add(text[from..link.Start]);
            from = link.Start + link.Text.Length;
        }

        others.Add(text[from..]);
        return new Item(text, glue, links, [.. others.Where(HoldsText).Select(InlineSeparators.TrimGlue)]);
    }

    // Whether what stands between the two places ends in "web-" or "blogg.".
    private static bool MayGoOn(string text, int from, int end)
    {
        while (end > from && char.IsWhiteSpace(text[end - 1]))
            end--;

        return end - from >= 2 && text[end - 1] is '-' or '_' or '=' or '.' && char.IsLetterOrDigit(text[end - 2]);
    }

    // "www.example.se/070 000 00 00": a space, and then a digit.
    private static bool GoesOnInDigits(string text, int start)
    {
        var next = start;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
            next++;

        return next > start && next < text.Length && char.IsDigit(text[next]);
    }

    // The items that stay, with the separators that stood between them. Where an item went, the separator
    // that keeps two items apart wins over a comma.
    private static string Rebuild(string source, List<Item> items, List<bool> leaves)
    {
        var line = new StringBuilder();
        var glue = string.Empty;
        var spaceBefore = false;
        for (var i = 0; i < items.Count; i++)
        {
            if (glue.Length == 0 || !items[i].FollowsComma)
                glue = items[i].GlueBefore;

            if (leaves[i])
            {
                // "A, link | B" becomes "A | B": the space stood before the separator that is kept.
                spaceBefore = items[i].Text is [.., var last] && char.IsWhiteSpace(last);
                continue;
            }

            if (line.Length > 0)
            {
                if (spaceBefore && !char.IsWhiteSpace(line[^1]))
                    line.Append(' ');

                line.Append(glue);
            }

            spaceBefore = false;
            line.Append(items[i].Text);
            glue = string.Empty;
        }

        return line.ToString().Trim();
    }

    // ── One link ────────────────────────────────────────────────────────────────────────────────────

    // On success `word` is the last word of the link.
    private static bool TryLink(string item, MatchCollection words, ref int word, out Link link)
    {
        // The longer label first: "LinkedIn profil: …" is not "LinkedIn" followed by "profil:".
        for (var last = Math.Min(word + MaxLabelWords, words.Count) - 1; last >= word; last--)
        {
            if (TryLabelled(item, words, word, last, out link, out var end))
            {
                word = end;
                return true;
            }
        }

        link = default;
        var bare = words[word].Value;
        return IsAddress(bare) && TryMake(bare, bare, words[word].Index, IsUnderAPathForPeople(bare), out link);
    }

    private static bool TryLabelled(
        string item, MatchCollection words, int first, int last, out Link link, out int end)
    {
        link = default;
        end = last;

        var value = words[last].Value;
        var colon = value.IndexOf(':', StringComparison.Ordinal);
        var label = (item[words[first].Index..words[last].Index] + (colon < 0 ? value : value[..colon])).ToLowerInvariant();
        label = WhiteSpace().Replace(label, " ");
        var isService = ProfileLinkVocabulary.Shipped.ServiceLabels.Contains(label);
        if (!isService && !ProfileLinkVocabulary.Shipped.SiteLabels.Contains(label))
            return false;

        var isGlued = colon >= 0 && colon + 1 < value.Length;
        if (!isGlued && ++end >= words.Count)
            return false;

        var target = isGlued ? value[(colon + 1)..] : words[end].Value;
        var isAddress = IsAddress(target);
        if (!isAddress && !(isService && colon >= 0 && UserName().IsMatch(target)))
            return false;

        // A user name says where it leads only together with its service.
        var start = words[first].Index;
        return TryMake(
            item[start..(words[end].Index + words[end].Length)], isAddress ? target : $"{label}:{target}", start,
            saysWhereItBegins: isService || colon >= 0 || (isAddress && IsUnderAPathForPeople(target)), out link);
    }

    private static bool TryMake(string text, string address, int start, bool saysWhereItBegins, out Link link)
    {
        link = new Link(text, Normalised(address), start, saysWhereItBegins);
        return text.Length <= PersonalInfo.MaxLinkLength
            && !text.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate)
            && !ProfileLinkScan.Readings(text).Any(reading => reading.Contains('@', StringComparison.Ordinal))
            && ProfileLinkScan.FindPersonnummer(text).Count == 0;
    }

    private static bool IsAddress(string word)
    {
        if (word.Length > PersonalInfo.MaxLinkLength || Address().Match(word) is not { Success: true } address)
            return false;

        var host = address.Groups["host"].Value.ToLowerInvariant();
        var path = address.Groups["path"].Value;
        var isServiceHost = false;

        // Two things glued together: "www.example.se/https://example.org", "070-000 00 00-www.example.se",
        // "www.example.se/070-0000000". A host cut after its first word is here too: "https://www.dev".
        if (JoinedAddress().IsMatch(path) || GluedHost().IsMatch(host) || path.Split('/').Any(IsPhoneNumber))
            return false;

        if (ProfileLinkVocabulary.Shipped.Addresses.Any(known =>
            path.Contains("/" + known.Host + known.Path, StringComparison.OrdinalIgnoreCase)
            || path.Contains("-" + known.Host + known.Path, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("-" + known.Host, StringComparison.Ordinal)))
        {
            return false;
        }

        foreach (var known in ProfileLinkVocabulary.Shipped.Addresses)
        {
            if (host != known.Host && !host.EndsWith("." + known.Host, StringComparison.Ordinal))
                continue;

            isServiceHost = true;
            if (path.StartsWith(known.Path, StringComparison.OrdinalIgnoreCase)
                && path[known.Path.Length..].Trim('/').Length >= MinProfileNameLength)
            {
                return true;
            }
        }

        // Another page of a service, or an address cut off before the name.
        if (isServiceHost)
            return false;

        var top = address.Groups["top"].Value;
        return ProfileLinkVocabulary.Shipped.TopDomains.Contains(top)
            || (address.Groups["written"].Success && IsListed(top.ToLowerInvariant()));
    }

    private static bool IsUnderAPathForPeople(string address)
    {
        var bare = "." + Normalised(address);
        return ProfileLinkVocabulary.Shipped.Addresses.Any(known =>
            known.Path.Length > 1 && bare.Contains("." + known.Host + known.Path, StringComparison.OrdinalIgnoreCase));
    }

    // Whether a part of a path is nothing but a phone number.
    private static bool IsPhoneNumber(string part) =>
        ContactPatterns.Phone().Match(part) is { Success: true } phone
        && phone.Length == part.Length && ContactPatterns.IsPhoneShaped(part);

    private static bool HoldsText(string text) => text.Any(char.IsLetterOrDigit);

    // Upper and lower case are the same in a host, and not always in what follows it.
    private static string Normalised(string address)
    {
        var bare = Scheme().Replace(address, string.Empty).TrimEnd('/');
        var end = bare.IndexOfAny(['/', '?', '#']);
        return end < 0 ? bare.ToLowerInvariant() : bare[..end].ToLowerInvariant() + bare[end..];
    }

    // An icon in front of an address is no part of it.
    [GeneratedRegex(@"[^\s\p{Co}\p{So}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@"\s\p{Pd}+\s|[\u2013\u2014()\[\]]", RegexOptions.CultureInvariant)]
    private static partial Regex DashOrBracket();

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Letters();

    [GeneratedRegex(@"^\S+", RegexOptions.CultureInvariant)]
    private static partial Regex FirstWord();

    // "www.example.se/070 000 00 00": a phone number written with spaces after an address and a slash.
    [GeneratedRegex(@"/[+0]\d*$", RegexOptions.CultureInvariant)]
    private static partial Regex EndsInDigits();

    // "Testa.Testsson@" and "Testatestsson.Wordpre" are written like a name or a place, and are neither.
    [GeneratedRegex(@"@|\.[\p{L}\p{Nd}]", RegexOptions.CultureInvariant)]
    private static partial Regex PartOfAnAddress();

    // http:// or www. in front, or nothing; a host; and a path, a query or nothing. It ends in a letter,
    // a digit or a slash, so a full stop or a bracket after it, or a hyphen where it was cut, refuses it.
    [GeneratedRegex(
        @"^(?<written>https?://(?:www\.)?|www\.)?(?<host>(?:[\p{L}\p{Nd}][\p{L}\p{Nd}\-]*\.)+(?<top>\p{L}{2,}))(?::\d{1,5})?(?<path>/[^\s?#]*)?(?:[?#]\S*)?(?<=[\p{L}\p{Nd}/])$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"(?<!\d)(?:19|20)\d{2}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Year();

    // "Direkt:", "Mobil privat:".
    [GeneratedRegex(@"^\p{L}[\p{L} \-]{0,30}:$", RegexOptions.CultureInvariant)]
    private static partial Regex UnknownLabel();

    [GeneratedRegex(@"://|www\.", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex JoinedAddress();

    // Something in front of "www.", or a number and a hyphen in front of the name.
    [GeneratedRegex(@"www\.|^\d+-", RegexOptions.CultureInvariant)]
    private static partial Regex GluedHost();

    [GeneratedRegex(@"^(?:https?://(?:www\.)?|www\.)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Scheme();

    // A user name that is no ordinary word or name: letters a to z, digits, hyphens and underscores, a
    // letter first, and a digit or an underscore in it, or a hyphen between small letters. "Anna-Karin" and
    // "CI-server" are words.
    [GeneratedRegex(
        @"^(?:/?in/)?(?=[A-Za-z0-9_\-]{3,100}$)(?=.*[0-9_]|[a-z]+-[a-z\-]+$)[A-Za-z][A-Za-z0-9_\-]*[A-Za-z0-9]$",
        RegexOptions.CultureInvariant)]
    private static partial Regex UserName();
}
