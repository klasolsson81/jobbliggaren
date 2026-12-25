using System.Text;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The two questions the date MASK asks beyond the range grammar and the bare year in
/// <see cref="DatePatterns"/>: which spans are one whole date point (#2355), and which 19xx/20xx
/// number is a quantity and not a year (#2095). Read only by <see cref="DatePatterns.StripDates"/>.
/// Nothing here is stored, so no pattern here belongs in the value grammar (ADR 0136).
///
/// <para><b>A date point</b> carries a year or a month name, or is a quarter, and every part of it is
/// masked. Every year class here is 1900-2099, so a number outside that band is never read as one.</para>
///
/// <para><b>A quantity</b> is a 1900-2099 number that the text ties to something counted, by one of
/// these signals. Without one it stays masked, because a date is never a result (#487):</para>
/// <list type="number">
/// <item>Money or a percentage: "2000 kr", "2000:-", "$2000".</item>
/// <item>A measure unit, a counted noun with a rate, or a counted noun after a limit word:
/// "2019 timmar", "2019 ärenden per år", "drygt 2019 kunder", "2019+ kunder".</item>
/// <item>A round number (a multiple of 50) directly between an ordinary word and a counted noun:
/// "till 2000 kunder", "Hanterade 2000 ärenden". Any other number in that place can be a year
/// ("Genomförde 2018 utbildningar"), so it stays masked.</item>
/// </list>
/// <para>Signals 2 and 3 are off after a word that introduces a year ("under", "sedan", "in"), and
/// signal 3 also at the start of a clause, where a year-led line is written ("2000 säljare").</para>
///
/// <para>The word sets are closed grammatical classes used as detection shape, not curated content or
/// thresholds. <c>DateMaskTests</c> pins both directions and the residuals.</para>
/// </summary>
internal static partial class DateMask
{
    private const string H = @"[^\S\r\n]";
    private const string Year = @"(?:19|20)\d{2}";
    private const string Month = CvMonthNames.Pattern + @"(?!\p{L})\.?";
    private const string MonthNumber = "(?:0?[1-9]|1[0-2])";
    private const string TwoDigitMonth = "(?:0[1-9]|1[0-2])";
    private const string Day = @"(?:0?[1-9]|[12]\d|3[01])";
    private const string TwoDigitDay = @"(?:0[1-9]|[12]\d|3[01])";
    private const string Ordinal = "(?::?[ea]|st|nd|rd|th)";

    // A two-digit year needs a mark ("-21", "'21"): "mars 21 kunder" is a count.
    private const string MarkedShortYear = @"['’´\-–]\d{2}";

    // Without a mark, only where nothing can be counted after it: "sedan mars 21."
    private const string ClauseEnd =
        "(?=" + H + @"*(?:\z|[\r\n;:)\]]|[,.](?!\d))|" + H + @"+[\-–—]" + H + ")";

    private const string YearAfterMonth =
        "(?:,?" + H + @"*(?:[\-–/]" + H + "*)?" + Year
        + "|" + H + "?" + MarkedShortYear
        + "|" + H + @"+\d{1,2}" + ClauseEnd + ")";

    private const string DayBeforeMonth =
        "(?:" + Day + H + @"*[\-–]" + H + "*)?" + Day + "(?:" + Ordinal + @"|\.)?" + H + "+(?:of" + H + "+)?";

    private const string MonthNamePoint =
        DayBeforeMonth + Month + YearAfterMonth
        + "|" + Month + H + "+" + Day + Ordinal + "?,?" + H + "+" + Year
        + "|" + Month + H + "+" + Day + Ordinal
        + "|" + Month + YearAfterMonth
        // Lowercase "may" is the English verb ("up to 15 may attend"), and a hyphen makes the month
        // part of a compound ("3 jul-kampanjer").
        + "|" + DayBeforeMonth + "(?-i:(?!may))" + Month + @"(?!-\p{L})";

    // The hyphen form is also how "10-2000 anställda" is written, so a round number with a counted
    // noun after it is left alone.
    private const string NumericPoint =
        Year + @"([\-/.])" + MonthNumber + @"\k<1>" + Day
        + "|" + Year + TwoDigitMonth + TwoDigitDay
        + "|" + Day + @"[\-/.]" + MonthNumber + @"[\-/.]" + Year
        + "|" + MonthNumber + "/" + Day + "/" + Year
        + "|" + Day + "/" + MonthNumber + ",?" + H + "+" + Year
        + "|" + Day + "/" + MonthNumber + H + @"?[\-–/'’]\d{2}"
        + "|" + @"\d{2}-" + TwoDigitMonth + "-" + TwoDigitDay
        + "|" + TwoDigitDay + @"\." + TwoDigitMonth + @"\.\d{2}"
        + "|den" + H + "+" + Day + "/" + MonthNumber
        + "|" + MonthNumber + "[/.]" + Year
        + "|" + MonthNumber + @"[\-–]" + Year + "(?!(?<=[05]0)" + Counted + ")"
        + "|" + Year + @"[\-/]\d{2}"
        + "|" + Year + @"\." + TwoDigitMonth;

    private const string PeriodName =
        "(?:[QKH][1-4]|T[1-3]|(?:kvartal|quarter)" + H + "+[1-4]|(?:vecka|week|v\\.?)" + H + @"*\d{1,2})";

    private const string PeriodPoint =
        "(?:" + PeriodName + H + @"*[\-–]" + H + "*)?" + PeriodName
            + "(?:,?" + H + @"*(?:[\-/]" + H + "*)?" + Year + "|" + H + "?" + MarkedShortYear + ")"
        + "|" + Year + H + @"*(?:[\-/]" + H + "*)?[QKH][1-4]"
        + "|Q[1-4]"
        + "|FY" + H + "*(?:" + Year + @"|\d{2})(?:/\d{2})?"
        + "|[HV]T(?:" + H + @"*-?" + Year + @"|[\-'’]?\d{2}|" + H + "+" + MarkedShortYear
            + "|" + H + @"+\d{2}" + ClauseEnd + ")"
        + "|(?:hösten|våren|sommaren|vintern|höst|vår|sommar|vinter|spring|summer|autumn|fall|winter|sedan|since)"
            + H + "+" + MarkedShortYear
        + "|" + Year + @"'?s|[1-9]0-talets?";

    [GeneratedRegex(
        @"(?<![\p{L}\d]|\d[.,:])(?:" + MonthNamePoint + "|" + NumericPoint + "|" + PeriodPoint + @")(?![\p{L}\d])",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Point();

    private const string Money =
        @":-|" + H + "?%|" + H + "+(?i:kr|kronor|sek|tkr|mkr|ksek|tsek|msek|eur|euros?|usd|dollars?|gbp|nok|dkk|procent|percent)"
        + @"(?![\p{L}\d])";

    private const string Unit =
        H + @"+(?i:st\.?|styck|stycken|pcs|kg|kilo|gram|ton|tonnes|liter|lit(?:er|re)s|km|mil|meter|met(?:er|re)s|kvm|sqm|m2|m²"
        + "|kvadratmeter|kwh|mwh|tim|timmar|hours|hrs|minuter|minutes|dagar|days|veckor|weeks|månader|months"
        + @"|tusen|miljoner|miljarder|thousand|million|billion)(?![\p{L}\d])";

    // Words with a plural's ending that are not a noun: prepositions, verbs, genitives, passives.
    private const string NotANoun =
        "(?:eller|över|efter|under|inför|utanför|har|heter|leder|ansvarar|arbetar|innebär|fler|senior|junior|after|over"
        + "|other|never|former|tills|towards|besides|always|does|finns|fanns|drevs|togs|gavs|hölls|skrevs|utsågs"
        + @"|års|årets|\p{Ll}+(?:ades|(?![aeiouyåäö])\p{Ll}(?:des|tes)))(?!\p{L})";

    // An indefinite plural read by its ending, Swedish (-er, -ar, -or, -are) or English (-s).
    private const string PluralByEnding =
        "(?!" + NotANoun + @")\p{Ll}[\p{Ll}\-]*(?:\p{Ll}(?:er|ar|or|are)|(?<![siu])s)";

    // Plurals no ending gives away: Swedish neuters and a few irregulars, also as the head of a
    // compound ("kundsamtal").
    private const string PluralWithoutEnding =
        @"[\p{Ll}\-]*(?:ärenden|möten|konton|arbeten|projekt|företag|samtal|besök|barn|uppdrag|system|avtal|kontrakt"
        + "|dokument|mejl|brev|jobb|objekt|order|inlägg|hushåll|hem|fordon|djur|paket|recept|exemplar|prov|test|kvitton"
        + "|anställda|studerande|people|staff|children)";

    // One plural modifier may stand between: "2000 nya kunder", "2000 active users".
    private const string Modifier =
        @"(?:(?!(?:flera|några|alla|många|båda|sina|mina|våra|dessa|andra|egna|samma|första|sista|bästa)(?!\p{L}))"
        + @"\p{Ll}{2,}(?:a|[ae]nde)|new|active|unique|daily|weekly|monthly|registered|paying|external|internal)"
        + H + "+";

    // Lower case only: a capitalised word after a year is a name or a heading.
    private const string Counted =
        H + "+(?-i:(?:" + Modifier + ")?(?:" + PluralWithoutEnding + "|" + PluralByEnding + @")(?!\p{L}))";

    private const string Rate =
        "(?:" + H + "*/" + H + "*|" + H + "+(?:per|om|i|a|each|every|varje)" + H + "+)"
        + "(?:år(?:et)?|månad(?:en)?|vecka[n]?|dag(?:en)?|dygn(?:et)?|timme[n]?|kvartal(?:et)?|year|month|week|day|hour|quarter)"
        + @"(?!\p{L})|" + H + @"+(?:årligen|dagligen|annually|yearly|monthly|weekly|daily)(?!\p{L})";

    private const string Limit =
        @"(?:(?<![\p{L}\d])(?i:drygt|knappt|närmare|nästan|över|minst|högst|max|maximalt|upp" + H + "+till|(?:mer|fler|mindre|färre)"
        + H + "+än|nearly|almost|at" + H + "+(?:least|most)|up" + H + "+to)" + H + "+|[<>≤≥]" + H + "*)";

    // The words that introduce a year. "till", "to", "och" and "and" do so only after another year.
    private const string YearGovernor =
        @"(?<![\p{L}\d])(?i:i|under|sedan|från|fr\.?o\.?m|år|året|åren|årsskiftet|hösten|våren|sommaren|vintern|höst|vår|sommar"
        + "|vinter|före|efter|innan|inför|kring|in|since|during|from|by|until|before|after|year|spring|summer|autumn|fall"
        + "|winter|early|late|mid|fram" + H + "+till|(?:slutet|början|mitten|end|beginning)" + H + "+(?:av|of)|"
        + Year + H + "+(?:till|to|och|and))" + H + "+";

    // The word directly before: lower-case, or the first word of a clause. A capitalised word inside
    // a clause is a name ("Windows 2000 servrar").
    private const string OrdinaryWord =
        @"(?:(?<![\p{L}\d\-])\p{Ll}[\p{L}\-]*|(?:^|[.!?:;\r\n])[^\p{L}\d]*\p{Lu}[\p{Ll}\-]*"
        + @"|(?<!\p{L})(?i:ca|approx)\.)" + H + "+";

    // Matches the four digits and nothing else; every signal is a look-around on them.
    [GeneratedRegex(
        @"\b" + Year + @"\b(?:"
        + "(?=" + Money + @")|(?<=[$€£]" + H + @"?\d{4})"
        + "|(?<!" + YearGovernor + @"\d{4})(?:"
            + "(?=" + Unit + ")"
            + "|(?=" + Counted + "(?:" + Rate + "))"
            + @"|(?=\+" + Counted + ")"
            + "|(?<=" + Limit + @"\d{4})(?=" + Counted + ")"
            + "|(?<=" + OrdinaryWord + @"\d{2}[05]0)(?=" + Counted + ")"
        + "))",
        RegexOptions.CultureInvariant)]
    private static partial Regex Quantity();

    /// <summary>
    /// <paramref name="text"/> with every date replaced by a space: ranges
    /// (<paramref name="range"/>), whole points, and bare years (<paramref name="year"/>) that are not
    /// quantities. All three are read off the ORIGINAL text and their spans united, so a range cannot
    /// cut a point in half and leave its month behind ("2018 – 2019-20").
    /// </summary>
    public static string Apply(string text, Regex range, Regex year)
    {
        var masked = new bool[text.Length];
        Mark(range.Matches(text), masked);
        var plain = DatePatterns.WithPlainHyphens(text);
        Mark(Point().Matches(plain), masked);

        var quantities = Quantity().Matches(plain).Select(m => m.Index).ToHashSet();
        Mark(year.Matches(text).Where(m => !quantities.Contains(m.Index)), masked);

        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (!masked[i])
            {
                result.Append(text[i]);
            }
            else if (i == 0 || !masked[i - 1])
            {
                result.Append(' ');
            }
        }

        return result.ToString();
    }

    private static void Mark(IEnumerable<Match> matches, bool[] masked)
    {
        foreach (var match in matches)
        {
            Array.Fill(masked, true, match.Index, match.Length);
        }
    }
}
