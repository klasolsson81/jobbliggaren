using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// The names of an entry whose header holds its period in brackets or first (#2465): "Testledare, Exempel AB (2020 - 2023)"
/// was saved with the title "Testledare, Exempel AB (2020" and the employer "2023)". Every CV here is invented.
/// </summary>
public class EntryHeaderPeriodTests
{
    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    public static TheoryData<string, string> HeadersAndPeriods()
    {
        string[] headers =
        [
            "Testledare, Exempel AB (#)", "Testledare - Exempel AB (#)", "Testledare | Exempel AB (#)", "Testledare hos Exempel AB (#)",
            "Testledare (#), Exempel AB", "Testledare (#) - Exempel AB", "Testledare, Exempel AB (#):", "Testledare, Exempel AB (#).",
            "Testledare, Exempel AB (#) :", "Testledare, Exempel AB (#) .", "Testledare, Exempel AB (#)\u2003:", "Testledare, Exempel AB (#) -",
            "• Testledare, Exempel AB (#)", "(#) Testledare, Exempel AB", "(#): Testledare, Exempel AB",
            "Testledare, Exempel AB\n(#)", "Testledare\nExempel AB\n(#)", "(#)\nTestledare, Exempel AB", "Testledare (#)\nExempel AB",
            "Exempel AB (#)\nTestledare",
        ];
        string[] first =
        [
            "# Testledare, Exempel AB", "#: Testledare, Exempel AB", "#, Testledare, Exempel AB", "# - Testledare, Exempel AB",
            "# – Testledare, Exempel AB", "# | Testledare, Exempel AB", "#\tTestledare, Exempel AB", "• # Testledare, Exempel AB",
            "# Testledare\nExempel AB", "#; Testledare, Exempel AB", "#\u00A0Testledare, Exempel AB",
            "# \u2010 Testledare, Exempel AB", "# \u2011 Testledare, Exempel AB",
        ];
        string[] ranges = ["2020 - 2023", "2020-2023", "2020\u20102023", "2020\u20112023", "2020 – 2023", "2020 - nu", "jan 2020 - dec 2023", "01/2020 - 12/2023", "2020-01 - 2023-12"];
        var data = new TheoryData<string, string>();
        foreach (var range in ranges)
        {
            foreach (var header in headers.Concat(first))
                data.Add(header.Replace("#", range, StringComparison.Ordinal), range);
        }

        // A year on a line of its own below the header is no period (#428).
        foreach (var header in headers.Where(header => !header.Contains("\n(#)", StringComparison.Ordinal)))
            data.Add(header.Replace("#", "2023", StringComparison.Ordinal), "2023");

        return data;
    }

    [Theory]
    [MemberData(nameof(HeadersAndPeriods))]
    public void Segment_AHeaderWithItsPeriodInBracketsOrFirst_HasItsRoleAndItsEmployer(string header, string period)
    {
        foreach (var text in new[] { "", "\n• Testade betalflöden\n• Byggde testmiljö", "\nJag testade betalflöden, varje dag." })
        {
            Jobs(header + text).ShouldBe(
                [("Testledare", "Exempel AB", period, text.Length > 0 ? text[1..] : null)], header + text);
        }
    }

    [Theory]
    [InlineData("Testledare, Exempel AB (publ) (2020 - 2023)", "Testledare", "Exempel AB (publ)")]
    [InlineData("Testledare (vikariat), Exempel AB (2020 - 2023)", "Testledare (vikariat)", "Exempel AB")]
    [InlineData("Testledare, Exempel AB, Göteborg (2020 - 2023)", "Testledare", "Exempel AB, Göteborg")]
    [InlineData("Testledare, Exempel AB (2020 - 2023), Göteborg", "Testledare", "Exempel AB, Göteborg")]
    [InlineData("Testledare, Studio 2005 (2020 - 2023)", "Testledare", "Studio 2005")]
    [InlineData("Testledare, Mars (2020 - 2023)", "Testledare", "Mars")]
    [InlineData("2020 - 2023 Testledare, Mars", "Testledare", "Mars")]
    public void Segment_WhatStandsBesideThePeriod_IsKeptInTheName(string header, string role, string employer) =>
        Jobs(header).ShouldBe([(role, employer, "2020 - 2023", null)]);

    // The degree and the school are read by the same rule.
    [Theory]
    [InlineData("Civilekonom, Exempelskolan (2020 - 2023)")]
    [InlineData("2020 - 2023: Civilekonom, Exempelskolan")]
    [InlineData("Civilekonom\nExempelskolan\n(2020 - 2023)")]
    public void Segment_AnEducationWithItsPeriodInBracketsOrFirst_HasItsDegreeAndItsSchool(string header)
    {
        var education = Read("Utbildning", header).Education.ShouldHaveSingleItem();

        (education.Degree, education.Institution, education.Period, education.Description)
            .ShouldBe(("Civilekonom", "Exempelskolan", "2020 - 2023", null));
        education.RawText.ShouldBe(header);
    }

    // The lines with the period moved are read only when they give both names. Otherwise the entry is read as it is written, so
    // one that can be saved still can (ADR 0193).
    [Theory]
    [InlineData("a role alone", "Frilansfotograf (2020 - 2023)", "[Frilansfotograf (2020 | 2023) | 2020 - 2023 | -]")]
    [InlineData("a role alone, its period first", "2020 - 2023 Frilansfotograf", "[2020 | 2023 Frilansfotograf | 2020 - 2023 | -]")]
    [InlineData("a role alone over its period", "Frilansfotograf\n(2020 - 2023)", "[Frilansfotograf | (2020 - 2023) | 2020 - 2023 | -]")]
    [InlineData("a role over its period and an employer", "Testledare\n(2020 - 2023)\nExempel AB", "[Testledare | (2020 - 2023) | 2020 - 2023 | Exempel AB]")]
    [InlineData("a role over its tasks", "Testledare (2020 - 2023)\nTestade betalflöden", "[Testledare (2020 | 2023) | 2020 - 2023 | Testade betalflöden]")]
    [InlineData("a role over a name no vocabulary knows", "Testledare (2020 - 2023)\nProvhuset", "[Testledare (2020 | 2023) | 2020 - 2023 | Provhuset]")]
    [InlineData("an employer over its period and the role", "Exempel AB\n(2020 - 2023)\nTestledare", "[(2020 - 2023) | Exempel AB | 2020 - 2023 | Testledare]")]
    [InlineData("a period over an employer", "(2020-2023)\nExempel AB\nTestledare", "[(2020-2023) | Exempel AB | 2020-2023 | Testledare]")]
    [InlineData("an employer after its period", "2020-2023, Provhuset\nTestledare", "[2020-2023 | Provhuset | 2020-2023 | Testledare]")]
    [InlineData("a colon after the period", "Testledare (2020 - 2023): Exempel AB", "[Testledare (2020 | 2023): Exempel AB | 2020 - 2023 | -]")]
    [InlineData("a middle dot", "Testledare · Exempel AB (2020 - 2023)", "[Testledare · Exempel AB (2020 | 2023) | 2020 - 2023 | -]")]
    [InlineData("a middle dot, its period first", "2020 - 2023 Testledare · Exempel AB", "[2020 | 2023 Testledare · Exempel AB | 2020 - 2023 | -]")]
    [InlineData("a middle dot over the period", "Testledare · Exempel AB\n(2020 - 2023)", "[Testledare · Exempel AB | (2020 - 2023) | 2020 - 2023 | -]")]
    [InlineData("a period over a sentence", "(2020 - 2023)\nArbetade som testledare, varje dag.\nByggde testmiljö", "[(2020 | 2023) | 2020 - 2023 | Arbetade som testledare, varje dag. / Byggde testmiljö]")]
    [InlineData("a dotted job below", "Testledare (2015 - 2023)\nExempel AB i Kista\n\nMontör · Prov AB\n2012 – 2014", "[Testledare (2015 | 2023) | 2015 - 2023 | Exempel AB i Kista] [Montör | Prov AB | 2012 – 2014 | -]")]
    [InlineData("a complete job below", "Testledare (2020 - 2023)\nProvhuset\n\nSäljare, Prov AB\n2015 - 2018", "[Testledare (2020 | 2023) | 2020 - 2023 | Provhuset] [Säljare | Prov AB | 2015 - 2018 | -]")]
    public void Segment_AnEntryThatWouldNotHaveBothItsNames_IsReadAsItIsWritten(string shape, string body, string expected) =>
        Show(Read("Arbetslivserfarenhet", body)).ShouldBe(expected, shape);

    [Theory]
    [InlineData("2010-2013, Provgymnasiet", "[2010-2013 | Provgymnasiet | 2010-2013 | -]")]
    [InlineData("Civilekonom (2010 - 2013)\nExempelskolan", "[Civilekonom (2010 | 2013) | 2010 - 2013 | Exempelskolan]")]
    [InlineData("Exempeluniversitetet (2020-2023): Göteborg - Civilekonom", "[Civilekonom | Exempeluniversitetet (2020-2023): Göteborg | 2020-2023 | -]")]
    [InlineData("2010-2013, Provgymnasiet, Göteborg", "[2010-2013 | Provgymnasiet, Göteborg | 2010-2013 | -]")]
    [InlineData("(2010-2013)\nProvgymnasiet, Göteborg", "[(2010-2013) | Provgymnasiet, Göteborg | 2010-2013 | -]")]
    [InlineData("Civilekonom (2020 - 2022)\nLIA hos Exempel AB", "[Civilekonom (2020 | 2022) | 2020 - 2022 | LIA hos Exempel AB]")]
    [InlineData("Exempeluniversitetet (2010 - 2013)\nLäste handel på halvfart", "[2013) | Exempeluniversitetet (2010 | 2010 - 2013 | Läste handel på halvfart]")]
    public void Segment_AnEducationThatWouldNotHaveBothItsNames_IsReadAsItIsWritten(string body, string expected) =>
        Show(Read("Utbildning", body)).ShouldBe(expected);

    // All that follows the period is the employer or the school, and is right as it is written. A moved reading that only cuts it in
    // two is not used, unless a vocabulary knows a role or a degree in it.
    [Theory]
    [InlineData("Utbildning", "2010-2013, Provgymnasiet, Kista", "[2010-2013 | Provgymnasiet, Kista | 2010-2013 | -]")]
    [InlineData("Utbildning", "2010–2013 – Provgymnasiet, Kista", "[2010–2013 | Provgymnasiet, Kista | 2010–2013 | -]")]
    [InlineData("Utbildning", "2010-2013, Exempeluniversitetet, Juridiska institutionen", "[2010-2013 | Exempeluniversitetet, Juridiska institutionen | 2010-2013 | -]")]
    [InlineData("Utbildning", "2010-2013, Högskolan på Åland", "[2010-2013 | Högskolan på Åland | 2010-2013 | -]")]
    [InlineData("Utbildning", "2010-2013, Provgymnasiet, Göteborg, Sverige", "[2010-2013 | Provgymnasiet, Göteborg, Sverige | 2010-2013 | -]")]
    [InlineData("Utbildning", "2012-2013, Exempel College, London", "[2012-2013 | Exempel College, London | 2012-2013 | -]")]
    [InlineData("Utbildning", "2015-2018, Provgymnasiet, 2500 hp", "[2015-2018 | Provgymnasiet, 2500 hp | 2015-2018 | -]")]
    [InlineData("Utbildning", "(2010-2013)\nProvgymnasiet, Kista", "[(2010-2013) | Provgymnasiet, Kista | 2010-2013 | -]")]
    [InlineData("Arbetslivserfarenhet", "2020-2023, Provhuset, 50 %", "[2020-2023 | Provhuset, 50 % | 2020-2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "2015-2018, Restaurang Provet på Söder\nKock", "[2015-2018 | Restaurang Provet på Söder | 2015-2018 | Kock]")]
    [InlineData("Arbetslivserfarenhet", "(2015-2018)\nRestaurang Provet på Söder\nKock", "[(2015-2018) | Restaurang Provet på Söder | 2015-2018 | Kock]")]
    [InlineData("Arbetslivserfarenhet", "(2015-2018)\nExempels kommun, Socialförvaltningen\nTestledare", "[(2015-2018) | Exempels kommun, Socialförvaltningen | 2015-2018 | Testledare]")]
    [InlineData("Arbetslivserfarenhet", "2015-2018 | Exempels kommun | Socialförvaltningen", "[2015-2018 | Exempels kommun | Socialförvaltningen | 2015-2018 | -]")]
    [InlineData("Arbetslivserfarenhet", "2020-2023, Exempel AB, Kista\nTestledare", "[2020-2023 | Exempel AB, Kista | 2020-2023 | Testledare]")]
    [InlineData("Arbetslivserfarenhet", "2020-2023, Testare, Exempel AB", "[2020-2023 | Testare, Exempel AB | 2020-2023 | -]")]
    [InlineData("Utbildning", "Exempeluniversitetet (2012-2015): Göteborg - Systemvetenskap", "[Systemvetenskap | Exempeluniversitetet (2012-2015): Göteborg | 2012-2015 | -]")]
    [InlineData("Utbildning", "Exempeluniversitetet, Juridiska institutionen (2010-2013)", "[Juridiska institutionen (2010-2013) | Exempeluniversitetet | 2010-2013 | -]")]
    public void Segment_AnEmployerOrSchoolThatIsRightAsWritten_IsNotCutInTwo(string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected);

    // The role is on the line below, and the employer is the whole line above it.
    [Fact]
    public void Segment_AKnownRoleBelowAnEmployerAndItsUnit_IsReadWithTheWholeEmployer() =>
        Jobs("2015-2018, Exempels kommun, Socialförvaltningen\nKock").ShouldBe([("Kock", "Exempels kommun, Socialförvaltningen", "2015-2018", null)]);

    // An entry whose names are read with its period moved decides nothing else about the dotted entry below it than it did before.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "Exempels kommun, Socialförvaltningen (2020 - 2023)\nTestledare\nTestade betalflöden\n\nMontör · Exempel AB\n2015 - 2018", "[Exempels kommun | Socialförvaltningen | 2020 - 2023 | Testledare / Testade betalflöden] [Montör | Exempel AB | 2015 - 2018 | -]")]
    [InlineData("Utbildning", "Exempeluniversitetet, Juridiska institutionen (2012 - 2015)\n\nKandidatexamen · Exempeluniversitetet 2005 - 2009", "[Exempeluniversitetet | Juridiska institutionen | 2012 - 2015 | -] [Kandidatexamen | Exempeluniversitetet | 2005 - 2009 | -]")]
    [InlineData("Arbetslivserfarenhet", "(2020 - 2023)\nMontör · Nordprov, Kista\n\nTestledare · Exempel AB\n2015 - 2018", "[(2020 | 2023) | 2020 - 2023 | Montör · Nordprov, Kista] [Testledare | Exempel AB | 2015 - 2018 | -]")]
    [InlineData("Arbetslivserfarenhet", "(2020 - 2023)\nTestledare, Exempel AB · Kista\n\nMontör · Prov AB\n2012 – 2014", "[(2020 | 2023) | 2020 - 2023 | Testledare, Exempel AB · Kista] [Montör | Prov AB | 2012 – 2014 | -]")]
    [InlineData("Utbildning", "(2010 - 2013)\nCivilekonom, Exempeluniversitetet · Kista\n\nKandidatexamen · Exempeluniversitetet 2005 - 2009", "[(2010 | 2013) | 2010 - 2013 | Civilekonom, Exempeluniversitetet · Kista] [Kandidatexamen | Exempeluniversitetet | 2005 - 2009 | -]")]
    public void Segment_ADottedEntryBelowAPeriodInBrackets_IsStillRead(string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected);

    // A sentence above a job is set aside only where the period stands on a line of its own without brackets (JobRuns).
    [Theory]
    [InlineData("Ledde testarbetet.\nTestledare\nProv AB\n(2017 – 2020)", "[Ledde testarbetet. | Testledare | 2017 – 2020 | Prov AB]")]
    [InlineData("Ledde testarbetet.\nTestledare, Prov AB (2017 – 2020)", "[Ledde testarbetet. | Testledare, Prov AB (2017 – 2020) | 2017 – 2020 | -]")]
    [InlineData("Ledde testarbetet.\nTestledare (2017 – 2020)\nProv AB", "[Ledde testarbetet. | Testledare (2017 – 2020) | 2017 – 2020 | Prov AB]")]
    [InlineData("Ledde testarbetet.\n2017 – 2020 Testledare, Prov AB", "[Ledde testarbetet. | 2017 – 2020 Testledare, Prov AB | 2017 – 2020 | -]")]
    [InlineData("Ledde testarbetet (2015 - 2017).\nTestledare\nProv AB\n2017 – 2020", "[Ledde testarbetet (2015 | 2017). | 2015 - 2017 | Testledare / Prov AB]")]
    [InlineData("Ledde testarbetet (2015-2017).\nTestledare\nProv AB\n2017 – 2020", "[Testledare | Prov AB | 2017 – 2020 | -]")]
    [InlineData("Ledde testarbetet.\nTestledare\nProv AB\n2017 – 2020\nButiksbiträde\nButik Exempel AB\n(2014 – 2017)", "[Testledare | Prov AB | 2017 – 2020 | Butiksbiträde / Butik Exempel AB / (2014 – 2017)]")]
    public void Segment_ASentenceAboveAHeaderWithItsPeriod_IsReadAsBeforeUnlessThePeriodStandsAlone(string body, string expected) =>
        Show(Read("Arbetslivserfarenhet", body)).ShouldBe(expected);

    // The employer would be longer than one that can be saved, so the entry is read as it is written.
    [Fact]
    public void Segment_ANameTooLongToBeSavedWithThePeriodMoved_IsReadAsItIsWritten()
    {
        var text = $"). Ansvarade för {new string('x', 166)}";

        Jobs($"Testledare, Exempelföretaget i Norden AB (2020 - 2023{text}\nTestade betalflöden").ShouldBe(
            [("Testledare, Exempelföretaget i Norden AB (2020", $"2023{text}", "2020 - 2023", "Testade betalflöden")]);
    }

    // In a section read again for its middle dots, an entry with a plain period reads as it does in any other.
    [Theory]
    [InlineData("Exempel AB\nTestledare, 2019 - 2023\nTestade betalflöden", "[Testledare | Exempel AB | 2019 - 2023 | Testade betalflöden]")]
    [InlineData("Exempel AB 2015 - 2023\nTestledare 2019 - 2023\nTestade betalflöden", "[Testledare | Exempel AB | 2015 - 2023 | Testade betalflöden]")]
    public void Segment_APlainPeriodOverADottedJob_GivesNoTextOfItsOwn(string body, string expected)
    {
        Show(Read("Arbetslivserfarenhet", body)).ShouldBe(expected);
        Show(Read("Arbetslivserfarenhet", $"{body}\n\nMontör · Prov AB\n2012 – 2014")).ShouldBe($"{expected} [Montör | Prov AB | 2012 – 2014 | -]");
    }

    // Limits in ADR 0193. The names were wrong as written too, unless the row says otherwise.
    [Theory]
    [InlineData("an unknown employer over a known one", "Arbetslivserfarenhet", "Provhuset (2020 - 2023)\nNordprov AB", "[Provhuset | Nordprov AB | 2020 - 2023 | -]")]
    [InlineData("a known employer, its town and the role", "Arbetslivserfarenhet", "Exempel AB, Göteborg, Testledare (2020 - 2023)", "[Exempel AB | Göteborg, Testledare | 2020 - 2023 | -]")]
    [InlineData("a known school, its town and the degree", "Utbildning", "Exempeluniversitetet, Göteborg, Civilekonom (2010 - 2013)", "[Exempeluniversitetet | Göteborg, Civilekonom | 2010 - 2013 | -]")]
    [InlineData("an unknown employer and the role", "Arbetslivserfarenhet", "Provhuset, Testledare (2020 - 2023)", "[Provhuset | Testledare | 2020 - 2023 | -]")]
    [InlineData("a scope with a capital", "Arbetslivserfarenhet", "Testledare, Heltid (2020 - 2023)", "[Testledare | Heltid | 2020 - 2023 | -]")]
    [InlineData("a part of full time", "Arbetslivserfarenhet", "Testledare, 50 % (2020 - 2023)", "[Testledare | 50 % | 2020 - 2023 | -]")]
    [InlineData("credits", "Utbildning", "Civilekonom, 120 hp (2010 - 2013)", "[Civilekonom | 120 hp | 2010 - 2013 | -]")]
    [InlineData("a town abroad", "Arbetslivserfarenhet", "Testledare, London (2020 - 2023)\nExample Ltd", "[Testledare | London | 2020 - 2023 | Example Ltd]")]
    [InlineData("a line that ends in a study word", "Utbildning", "Exempeluniversitetet (2010 - 2013)\nLäste fristående kurser", "[Läste fristående kurser | Exempeluniversitetet | 2010 - 2013 | -]")]
    [InlineData("a denied programme", "Utbildning", "Exempeluniversitetet (2010 - 2013)\nAvslutade inte programmet", "[Avslutade inte programmet | Exempeluniversitetet | 2010 - 2013 | -]")]
    [InlineData("a client under a role", "Arbetslivserfarenhet", "Frilansfotograf (2020 - 2023)\nKund Nordprov AB", "[Frilansfotograf | Kund Nordprov AB | 2020 - 2023 | -]")]
    [InlineData("a verb before an employer", "Arbetslivserfarenhet", "Frilansfotograf (2020 - 2023)\nStartade Exempel AB", "[Frilansfotograf | Startade Exempel AB | 2020 - 2023 | -]")]
    [InlineData("a role at a workplace over a second employer", "Arbetslivserfarenhet", "Konsult via Exempel Bemanning AB (2020 - 2023)\nNordprov AB", "[Konsult via Exempel Bemanning AB | Nordprov AB | 2020 - 2023 | -]")]
    public void Segment_AHeaderNoVocabularyCanOrder_ReadsAsPinned(string shape, string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected, shape);

    // Without the brackets a line would be a name because of where it stands. It is not taken for one here.
    [Theory]
    [InlineData("text under an employer", "Exempel AB (2020 - 2023)\nAnsvarade för kundkontakter", "[Exempel AB (2020 | 2023) | 2020 - 2023 | Ansvarade för kundkontakter]")]
    [InlineData("text under an employer after its period", "2020 - 2023 Exempel AB\nTestade betalflöden\nByggde testmiljö", "[2020 | 2023 Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö]")]
    [InlineData("a line that ends in an employer", "Frilansfotograf (2020 - 2023)\nFotograferade bröllop för Exempel AB", "[Frilansfotograf (2020 | 2023) | 2020 - 2023 | Fotograferade bröllop för Exempel AB]")]
    [InlineData("a client in the header", "Kund: Provhuset (2020 - 2023)\nExempel AB", "[Kund: Provhuset (2020 | 2023) | 2020 - 2023 | Exempel AB]")]
    [InlineData("a client under a role", "Konsult (2020 - 2023)\nKund: Exempel AB", "[Konsult (2020 | 2023) | 2020 - 2023 | Kund: Exempel AB]")]
    [InlineData("a second employer under a header with a colon", "Testledare (2020 - 2023): Exempel AB\nNordprov AB", "[Testledare (2020 | 2023): Exempel AB | 2020 - 2023 | Nordprov AB]")]
    [InlineData("the role again under a header with a colon", "Testledare (2020 - 2023): Exempel AB\nTestledare 2019 - 2021", "[Testledare (2020 | 2023): Exempel AB | 2020 - 2023 | Testledare 2019 - 2021]")]
    [InlineData("a second employer under a dotted header", "Testledare · Exempel AB (2020 - 2023)\nNordprov AB", "[Testledare · Exempel AB (2020 | 2023) | 2020 - 2023 | Nordprov AB]")]
    [InlineData("a second employer under an employer", "Exempel AB (2020 - 2023)\nNordprov AB", "[Exempel AB (2020 | 2023) | 2020 - 2023 | Nordprov AB]")]
    [InlineData("an employer and its town over another employer", "2020 - 2023: Exempel AB, Göteborg\nNordprov AB, Göteborg", "[2020 | 2023: Exempel AB, Göteborg | 2020 - 2023 | Nordprov AB, Göteborg]")]
    [InlineData("a second employer under one no vocabulary knows", "2020-2023, Provhuset\nNordprov AB", "[2020-2023 | Provhuset | 2020-2023 | Nordprov AB]")]
    [InlineData("a role no vocabulary knows under an employer", "Exempel AB (2020 - 2023)\nTestare", "[Exempel AB (2020 | 2023) | 2020 - 2023 | Testare]")]
    [InlineData("a role and its scope", "Testledare, heltid (2020 - 2023)", "[Testledare, heltid (2020 | 2023) | 2020 - 2023 | -]")]
    [InlineData("a scope and a town under a role", "Testledare (2020 - 2023)\nHeltid, Göteborg", "[Testledare (2020 | 2023) | 2020 - 2023 | Heltid, Göteborg]")]
    [InlineData("a name and a town under a role", "Testledare (2020 - 2023)\nProvhuset, Göteborg", "[Testledare (2020 | 2023) | 2020 - 2023 | Provhuset, Göteborg]")]
    [InlineData("a scope and a town between the names and the period", "Testledare, Provhuset\nHeltid, Göteborg\n(2020 - 2023)", "[Testledare | Provhuset | 2020 - 2023 | Heltid, Göteborg / (2020 - 2023)]")]
    [InlineData("a second employer between the names and the period", "Testledare, Provhuset\nNordprov AB\n(2020 - 2023)", "[Testledare | Provhuset | 2020 - 2023 | Nordprov AB / (2020 - 2023)]")]
    [InlineData("two roles over a scope and a town", "Konsult, Testledare\nHeltid, Göteborg\n(2020 - 2023)", "[Konsult | Testledare | 2020 - 2023 | Heltid, Göteborg / (2020 - 2023)]")]
    [InlineData("a line about an employer", "Frilansfotograf (2020 - 2023)\nSamarbetade med Exempel AB", "[Frilansfotograf (2020 | 2023) | 2020 - 2023 | Samarbetade med Exempel AB]")]
    [InlineData("a line about a public employer", "Frilansfotograf (2020 - 2023)\nAnsvarig mot Exempels kommun", "[Frilansfotograf (2020 | 2023) | 2020 - 2023 | Ansvarig mot Exempels kommun]")]
    [InlineData("a scope and a town under a header with a list mark", "• Testare, Provhuset\nHeltid, Göteborg\n(2020 - 2023)", "[Testare | Provhuset | 2020 - 2023 | Heltid, Göteborg / (2020 - 2023)]")]
    [InlineData("a sentence with a dash under a period", "(2020 - 2023)\nAnsvarade för drift - Azure och nätverk.\nByggde testmiljö", "[(2020 | 2023) | 2020 - 2023 | Ansvarade för drift - Azure och nätverk. / Byggde testmiljö]")]
    [InlineData("a role and a business of one's own", "Säljare, egen firma (2020 - 2023)", "[Säljare, egen firma (2020 | 2023) | 2020 - 2023 | -]")]
    [InlineData("a role and its town over the employer", "Testledare, Göteborg\nExempel AB\n(2020 - 2023)", "[Testledare | Göteborg | 2020 - 2023 | Exempel AB / (2020 - 2023)]")]
    [InlineData("an employer and a district under a role", "Testledare (2020 - 2023)\nExempel AB, Kista", "[Testledare (2020 | 2023) | 2020 - 2023 | Exempel AB, Kista]")]
    [InlineData("a role and its town", "Frilansfotograf, Göteborg (2020 - 2023)", "[Frilansfotograf, Göteborg (2020 | 2023) | 2020 - 2023 | -]")]
    public void Segment_ALineThatIsNoName_IsNotTakenForOne(string shape, string body, string expected) =>
        Show(Read("Arbetslivserfarenhet", body)).ShouldBe(expected, shape);

    // The line below is a name when a vocabulary says that all of it is one.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "Testledare (2020 - 2023)\nExempel AB\nTestade betalflöden", "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden]")]
    [InlineData("Arbetslivserfarenhet", "Testledare (2020 - 2023)\nExempel ek. för.", "[Testledare | Exempel ek. för. | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "(2020 - 2023)\nTestledare - Exempel ek. för.\nTestade betalflöden", "[Testledare | Exempel ek. för. | 2020 - 2023 | Testade betalflöden]")]
    [InlineData("Arbetslivserfarenhet", "Testledare (2020 - 2023)\nExempels kommun, Göteborg", "[Testledare | Exempels kommun, Göteborg | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Testledare (2020 - 2023)\nProv och Söner AB", "[Testledare | Prov och Söner AB | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Testledare (2020 - 2023)\nExempel AB, Göteborg", "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Forskare (2020 - 2023)\nExempeluniversitetet", "[Forskare | Exempeluniversitetet | 2020 - 2023 | -]")]
    [InlineData("Utbildning", "Civilekonom (2020 - 2023)\nExempeluniversitetet", "[Civilekonom | Exempeluniversitetet | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB, Göteborg (2020 - 2023)\nTestledare\nJag testade betalflöden, varje dag.", "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | Jag testade betalflöden, varje dag.]")]
    [InlineData("Utbildning", "Exempeluniversitetet (2012 - 2015)\nCivilekonom", "[Civilekonom | Exempeluniversitetet | 2012 - 2015 | -]")]
    public void Segment_AKnownNameBelowTheHeader_IsRead(string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected);

    // Main reads the line below by its place when the period has no dash with spaces, and still does, whatever it says.
    [Theory]
    [InlineData("Testledare (2020-2023)\nProvhuset", "[Testledare | Provhuset | 2020-2023 | -]")]
    [InlineData("Testledare (2020-2023)\nTestade betalflöden", "[Testledare | Testade betalflöden | 2020-2023 | -]")]
    public void Segment_ALineThatWasTheEmployerAlready_StillIs(string body, string expected) =>
        Show(Read("Arbetslivserfarenhet", body)).ShouldBe(expected);

    [Fact]
    public void Segment_AKnownRoleAfterItsPeriodOverAnEmployer_IsRead() =>
        Jobs("2020-2023, Testledare\nExempel AB").ShouldBe([("Testledare", "Exempel AB", "2020-2023", null)]);

    // An unknown employer that the header itself names is read, whether or not the line below repeats it.
    [Theory]
    [InlineData("(2020 - 2023)\nTestledare, Provhuset")]
    [InlineData("Testledare, Provhuset (2020 - 2023)\nProvhuset")]
    [InlineData("Provhuset\nTestledare\n(2020 - 2023)", "Provhuset", "Testledare")]
    public void Segment_AnUnknownEmployerInTheHeader_IsRead(string entry, string role = "Testledare", string employer = "Provhuset") =>
        Jobs(entry).ShouldBe([(role, employer, "2020 - 2023", null)]);

    // Limit in ADR 0193: a name no vocabulary knows, first after the period, is read in the order it is written.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "2020-2023, Provhuset, Testledare", "[Provhuset | Testledare | 2020-2023 | -]")]
    [InlineData("Utbildning", "2010-2013, Provgymnasiet, Naturvetenskapsprogrammet", "[Provgymnasiet | Naturvetenskapsprogrammet | 2010-2013 | -]")]
    public void Segment_AnUnknownEmployerOrSchoolFirst_IsReadAsTheRole(string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected);

    // The names are the same with and without the line that is only the period, and that line is no text.
    [Fact]
    public void Segment_ANameAndItsTownOverThePeriod_KeepsTheNamesWithoutThePeriodsLine() =>
        Show(Read("Arbetslivserfarenhet", "Betakrogen, Göteborg\n(2020 - 2023)")).ShouldBe("[Betakrogen | Göteborg | 2020 - 2023 | -]");

    // Under a header whose period is not moved, the role's own date is read as before.
    [Fact]
    public void Segment_ASecondDateUnderAPlainHeader_IsReadAsBefore() =>
        Show(Read("Arbetslivserfarenhet", "Exempel AB 2015 - 2023\nTestledare 2019 - 2023\nTestade betalflöden")).ShouldBe("[Testledare | Exempel AB | 2015 - 2023 | Testade betalflöden]");

    // A role's own date under the employer's is no field, and stays in the text.
    [Theory]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2015 - 2023)\nTestledare 2019 - 2023\nTestare 2015 - 2019", "[Testledare | Exempel AB | 2015 - 2023 | 2019 - 2023 / Testare 2015 - 2019]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2020 - 2023)\nTestledare 2017 - 2019 (vikariat)", "[Testledare | Exempel AB | 2020 - 2023 | 2017 - 2019 (vikariat)]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2020 - 2023)\nTestledare 2020 - 2023", "[Testledare | Exempel AB | 2020 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2015 - 2023)\nTestledare, 2019 - 2023\nTestade betalflöden", "[Testledare | Exempel AB | 2015 - 2023 | 2019 - 2023 / Testade betalflöden]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2015 - 2023)\nTestledare – 2019–2023", "[Testledare | Exempel AB | 2015 - 2023 | 2019–2023]")]
    [InlineData("Arbetslivserfarenhet", "Exempel AB (2015 - 2023)\nTestledare, 2015 - 2023", "[Testledare | Exempel AB | 2015 - 2023 | -]")]
    [InlineData("Arbetslivserfarenhet", "Testledare, Exempel AB (2015 - 2023)\nTestledare 2019 - 2023\nTestare 2015 - 2019", "[Testledare | Exempel AB | 2015 - 2023 | Testledare 2019 - 2023 / Testare 2015 - 2019]")]
    [InlineData("Arbetslivserfarenhet", "Testare, Exempel AB (2015 - 2023)\nTestare 2019 - 2023", "[Testare | Exempel AB | 2015 - 2023 | Testare 2019 - 2023]")]
    [InlineData("Utbildning", "Exempeluniversitetet (2012 - 2015)\nCivilekonom 2015", "[Civilekonom | Exempeluniversitetet | 2012 - 2015 | 2015]")]
    public void Segment_ASecondDateOnTheRolesOwnLine_StaysInTheText(string heading, string body, string expected) =>
        Show(Read(heading, body)).ShouldBe(expected);

    // The roles below an employer's own block are that employer's, so a dot in them is not read as role and employer (#2574).
    [Theory]
    [InlineData("Exempel Cars (2015-2023)")]
    [InlineData("Exempel Cars (2015 - 2023)")]
    [InlineData("2015-2023 Exempel Cars")]
    public void Segment_ADottedRoleBelowAnUnknownEmployersOwnBlock_IsReadWithoutTheDot(string employer) =>
        Jobs($"{employer}\nHandel med bilar\n\nMontör · Exempel AB\n2018 – 2023")[1]
            .ShouldBe(("Montör · Exempel AB", null, "2018 – 2023", null));

    // Only the entry's own period is moved. A line below the header that is that period alone is no text.
    [Theory]
    [InlineData("Testledare, Exempel AB\n2020 - 2023\nUppdrag Alfa (2021 - 2022)", "Uppdrag Alfa (2021 - 2022)")]
    [InlineData("Testledare, Exempel AB 2018 - 2023\nUppdrag Alfa\n(2021 - 2022)", "Uppdrag Alfa\n(2021 - 2022)")]
    [InlineData("Testledare, Exempel AB (2018 - 2023)\nUppdrag Alfa\n(2021 - 2022)", "Uppdrag Alfa\n(2021 - 2022)")]
    [InlineData("Testledare, Exempel AB\nUppdrag Alfa (2021 - 2022)", "Uppdrag Alfa (2021 - 2022)")]
    public void Segment_AnotherPeriodInTheText_StaysInTheText(string entry, string text)
    {
        var job = Jobs(entry).ShouldHaveSingleItem();

        (job.Title, job.Organization, job.Description).ShouldBe(("Testledare", "Exempel AB", text));
    }

    // Read as before: the brackets or the year can be part of a name, or the period is one the import does not date.
    [Theory]
    [InlineData("Konsult, Studio (2005 - 2010) Design", "[Konsult, Studio (2005 | 2010) Design | 2005 - 2010 | -]")]
    [InlineData("Projektledare, Expo (2005)\n2020 - 2023", "[Projektledare | Expo (2005) | 2020 - 2023 | -]")]
    [InlineData("2000 Provare AB, Testledare\n2020 - 2023", "[Testledare | 2000 Provare AB | 2020 - 2023 | -]")]
    [InlineData("2023 Testledare, Exempel AB", "[2023 Testledare | Exempel AB | 2023 | -]")]
    [InlineData("2020-2023 heltid, Exempel AB", "[2020-2023 heltid | Exempel AB | 2020-2023 | -]")]
    [InlineData("Testledare, Exempel AB (2020/01 - 2023/06)", "[Testledare, Exempel AB (2020/01 | 2023/06) | 2020 | -]")]
    [InlineData("Testledare, Exempel AB (sedan 2020)", "[Testledare | Exempel AB (sedan 2020) | 2020 | -]")]
    [InlineData("Testledare, Exempel AB (2020 - 2023, heltid)", "[Testledare, Exempel AB (2020 | 2023, heltid) | 2020 - 2023 | -]")]
    [InlineData("Testledare (2020 - 2023) på Exempel AB", "[Testledare (2020 | 2023) på Exempel AB | 2020 - 2023 | -]")]
    public void Segment_ANumberThatCanBePartOfAName_IsLeftWhereItStands(string header, string expected) =>
        Show(Read("Arbetslivserfarenhet", header)).ShouldBe(expected);

    // The user's own section is kept word for word.
    [Fact]
    public void Segment_ASectionOfTheUsersOwn_KeepsTheLineAsWritten()
    {
        var section = Read("Ideella uppdrag", "Testledare, Exempel AB (2020 - 2023)\nTestade betalflöden").Sections.ShouldHaveSingleItem();

        section.Entries.ShouldHaveSingleItem().Title.ShouldBe("Testledare, Exempel AB (2020 - 2023)");
    }

    private static string Show(ParsedResumeContent content) => string.Join(' ', content.Experience
        .Select(job => (job.Title, job.Organization, job.Period, job.Description))
        .Concat(content.Education.Select(education => (education.Degree, education.Institution, education.Period, education.Description)))
        .Select(entry => $"[{entry.Item1 ?? "-"} | {entry.Item2 ?? "-"} | {entry.Item3 ?? "-"} | {entry.Item4?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-"}]"));

    private (string? Title, string? Organization, string? Period, string? Description)[] Jobs(string body) =>
        [.. Read("Arbetslivserfarenhet", body).Experience.Select(job => (job.Title, job.Organization, job.Period, job.Description))];

    private ParsedResumeContent Read(string heading, string body) =>
        _segmenter.Segment($"Testa Testsson\n\n{heading}\n{body}").Content;
}
