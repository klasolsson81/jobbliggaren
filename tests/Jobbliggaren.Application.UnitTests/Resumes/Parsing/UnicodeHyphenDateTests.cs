using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465: a date written with U+2010 HYPHEN or U+2011 NON-BREAKING HYPHEN reads as the same date written with "-",
/// in every reader, and the text keeps the character the user wrote.
/// </summary>
public class UnicodeHyphenDateTests
{
    public static TheoryData<string, char> Hyphenated()
    {
        var data = new TheoryData<string, char>();
        foreach (var hyphen in new[] { '\u2010', '\u2011' })
            foreach (var text in new[]
            {
                "2019-2021", "2019 - 2021", "2020-06 - 2024-03", "2020-06-2024-03", "2020-06 – 2024-03",
                "jan 2022 - juni 2024", "01/2020 - 06/2024", "2020 - nuvarande", "2020-06", "2020 -",
                "2020 - 2024 (heltid)", "Säljare, Exempel AB 2019-2021", "Säljare - 2019-2021", "Exempel AB 2020-13",
                "2018-19", "Startade 2019-05-12 i Umeå", "Hanterade 10-2000 ärenden", "Mars-2020 till idag", "HT-19",
            })
                data.Add(text, hyphen);

        return data;
    }

    [Theory]
    [MemberData(nameof(Hyphenated))]
    public void EveryDateReader_ShouldReadAUnicodeHyphenAsAHyphen(string plain, char hyphen)
    {
        var written = plain.Replace('-', hyphen);
        string AsWritten(string text) => text.Replace('-', hyphen);

        PeriodParser.TryParse(written, out var start, out var end, out var format)
            .ShouldBe(PeriodParser.TryParse(plain, out var plainStart, out var plainEnd, out var plainFormat));
        (start, end, format).ShouldBe((plainStart, plainEnd, plainFormat));

        DatePatterns.DateRange().Match(written).Value.ShouldBe(AsWritten(DatePatterns.DateRange().Match(plain).Value));
        DatePatterns.StripTrailingDate(written).ShouldBe(AsWritten(DatePatterns.StripTrailingDate(plain)));
        DatePatterns.IsDateOnlyLine(written).ShouldBe(DatePatterns.IsDateOnlyLine(plain));
        DatePatterns.IsUnreadableDateRow(written).ShouldBe(DatePatterns.IsUnreadableDateRow(plain));
        DatePatterns.StripDates(written).ShouldBe(AsWritten(DatePatterns.StripDates(plain)));
    }

    [Theory]
    [InlineData('\u2010')]
    [InlineData('\u2011')]
    public void Segment_ShouldKeepThePeriodAsWritten(char hyphen)
    {
        var period = "2019" + hyphen + "2021";
        var text = "Anna Andersson\nArbetslivserfarenhet\nSäljare, Exempel AB\n" + period + "\nTog hand om kunder.";

        var experience = new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvParsingLexiconFixture.Places())
            .Segment(text).Content.Experience.ShouldHaveSingleItem();

        experience.Period.ShouldBe(period);
        experience.Title.ShouldBe("Säljare");
        experience.Organization.ShouldBe("Exempel AB");
    }
}
