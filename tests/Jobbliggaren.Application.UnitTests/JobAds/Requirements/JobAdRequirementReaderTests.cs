using System.Text.RegularExpressions;
using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Infrastructure.JobAds.Requirements;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Requirements;

/// <summary>
/// #2484 (ADR 0214) — what the shipped rules read out of an ad. Every text is synthetic, and every read in this class
/// goes through <see cref="Read"/>, which checks the promise the public page makes: a quote is an exact piece of the ad.
/// </summary>
public class JobAdRequirementReaderTests
{
    private static readonly JobAdRequirementRuleSet Rules = JobAdRequirementRuleSetLoader.Load();

    private static readonly string[] Nothing = [];

    private static JobAdRequirementQuotes Read(params string[] lines)
    {
        var description = string.Join('\n', lines);
        var quotes = JobAdRequirementReader.Read(Rules, description);
        ShouldBePiecesOf(quotes, description);
        return quotes;
    }

    private static void ShouldBePiecesOf(JobAdRequirementQuotes quotes, string description)
    {
        string[] all = [.. quotes.Required, .. quotes.Merits];
        foreach (var quote in all)
        {
            description.Contains(quote, StringComparison.Ordinal).ShouldBeTrue($"not an exact piece of the ad: '{quote}'");
            quote.ShouldBe(quote.Trim());
            quote.Length.ShouldBeInRange(8, 320);
        }

        all.ShouldBeUnique();
        quotes.Required.Count.ShouldBeLessThanOrEqualTo(10);
        quotes.Merits.Count.ShouldBeLessThanOrEqualTo(10);
    }

    private static void ShouldBe(JobAdRequirementQuotes quotes, string[] required, string[] merits)
    {
        quotes.Required.ShouldBe(required);
        quotes.Merits.ShouldBe(merits);
    }

    // --- Lists under a heading ---

    [Theory]
    [InlineData("Krav")]
    [InlineData("Krav:")]
    [InlineData("KRAV")]
    [InlineData("**Krav**")]
    [InlineData("Vi kräver att du har:")]
    [InlineData("För tjänsten krävs att du har")]
    [InlineData("Det här krävs för tjänsten")]
    [InlineData("Följande krävs:")]
    [InlineData("Detta är ett krav för rollen")]
    public void Read_ARequirementHeading_OpensAListOfRequirements(string heading) =>
        ShouldBe(Read(heading, "- Truckkort A och B", "- Vana av lagerarbete"),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);

    [Theory]
    [InlineData("Meriterande")]
    [InlineData("Meriterande:")]
    [InlineData("Det är meriterande om du har:")]
    [InlineData("Önskvärt")]
    [InlineData("Det här är meriterande")]
    public void Read_AMeritHeading_OpensAListOfMerits(string heading) =>
        ShouldBe(Read(heading, "- Truckkort A och B", "- Vana av lagerarbete"),
            Nothing, ["Truckkort A och B", "Vana av lagerarbete"]);

    [Fact]
    public void Read_AShortCueLineLeftOpenWithAColon_OpensAList() =>
        ShouldBe(Read("I den här rollen är det ett krav att kunna:", "Läsa ritningar", "Svetsa rostfritt"),
            ["Läsa ritningar", "Svetsa rostfritt"], Nothing);

    [Fact]
    public void Read_AShortCueLineLeftOpenWithAnOpenWord_OpensAList() =>
        ShouldBe(Read("Extra roligt och meriterande för oss är också", "Vana av kassaarbete", "Kunskaper i finska"),
            Nothing, ["Vana av kassaarbete", "Kunskaper i finska"]);

    [Fact]
    public void Read_AnOpenLineThatSaysBothKinds_OpensNoList() =>
        ShouldBe(Read("Krav på tjänsten och vad som är meriterande:", "Läsa ritningar", "Svetsa rostfritt"), Nothing, Nothing);

    [Fact]
    public void Read_ALineLongerThanAHeading_OpensNoList() =>
        ShouldBe(Read($"Krav på dig som {new string('x', 90)} är:", "Läsa ritningar", "Svetsa rostfritt"), Nothing, Nothing);

    [Fact]
    public void Read_AnIntroductionDirectlyAfterTheHeading_IsSkipped() =>
        ShouldBe(Read("Krav", "Vi ser gärna följande:", "Truckkort A och B"), ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_ABlankLine_EndsTheList() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "", "Fika varje fredag"), ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_AnotherCueHeading_EndsTheListAndOpensItsOwn() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "Meriterande", "Kunskaper i finska"),
            ["Truckkort A och B"], ["Kunskaper i finska"]);

    [Theory]
    [InlineData("Om oss")] // the lexicon
    [InlineData("Dina arbetsuppgifter")]
    [InlineData("Varför välja bageriet")] // a prefix
    [InlineData("SOMMAR I SKÄRGÅRDEN")] // capitals
    [InlineData("★ Extra stjärnor")] // led by a symbol
    [InlineData("🌟 Extra stjärnor")] // led by an emoji
    [InlineData("Timmar: 40 i veckan")] // a label with its value
    [InlineData("Gänget på golvet:")] // a colon
    [InlineData("Känner du igen dig?")] // a question
    [InlineData("Truckar finns på plats;")] // a semicolon
    public void Read_ALineOfAnotherSection_EndsTheList(string line) =>
        ShouldBe(Read("Krav", "Truckkort A och B", line, "Bullar och kaffe"), ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_AHeadingThatSaysWhatIsRequired_IsNeverQuotedAsARequirementItself() =>
        Read("Det här krävs för tjänsten", "", "Vi är ett bageri med tio anställda som bakar varje natt.").IsEmpty.ShouldBeTrue();

    // The names are invented. A line with a name and nothing else cannot be told from an item, which is the control case:
    // what keeps it out of the list is the contact line before it.
    [Theory]
    [InlineData("Frågor om tjänsten besvaras av Bo Ek.")]
    [InlineData("Har du frågor? Hör av dig till Bo Ek")]
    [InlineData("Kontakta gärna Bo Ek så berättar han mer.")]
    [InlineData("Du är välkommen att kontakta rekryterande chef Bo Ek.")]
    [InlineData("Rekryterande chef Bo Ek")]
    [InlineData("Upplysningar om tjänsten lämnas av enhetschef Bo Ek.")]
    [InlineData("Mer information om tjänsten ges av Bo Ek.")]
    [InlineData("Facklig företrädare Bo Ek, Livs")]
    [InlineData("- Facklig företrädare Bo Ek, Livs")]
    [InlineData("Telefon: växeln")]
    [InlineData("Bo Ek, bo.ek@example.com")]
    [InlineData("Bo Ek, " + RecruiterContactRedactor.Marker)]
    public void Read_ALineThatPointsAtAPersonToContact_EndsTheListAndIsNoItem(string contactLine)
    {
        ShouldBe(Read("Krav", "Truckkort A och B", "Lena Al, Livs"), ["Truckkort A och B", "Lena Al, Livs"], Nothing);

        ShouldBe(Read("Krav", "Truckkort A och B", contactLine, "Lena Al, Livs"), ["Truckkort A och B"], Nothing);
    }

    [Fact]
    public void Read_AnItemThatOnlyNamesAWayToReachCustomers_IsStillAnItem() =>
        ShouldBe(Read("Krav", "Vana av kundkontakt via telefon och mejl", "Du svarar på frågor från kunder varje dag", "Truckkort A och B"),
            ["Vana av kundkontakt via telefon och mejl", "Du svarar på frågor från kunder varje dag", "Truckkort A och B"], Nothing);

    [Fact]
    public void TheRules_KnowTheMarkerTheImportLeavesInPlaceOfAContactDetail() =>
        Rules.ContactLine.IsMatch(RecruiterContactRedactor.Marker.ToLowerInvariant()).ShouldBeTrue(
            "the rule file spells the marker out; if the marker changes, a list would run on into the contact block");

    [Fact]
    public void Read_ALineThatBeginsLikeASectionButCarriesACue_IsAnItem() =>
        ShouldBe(Read("Krav", "Du får gärna ha truckkort, det är meriterande", "Truckkort A och B"),
            ["Truckkort A och B"], ["Du får gärna ha truckkort, det är meriterande"]);

    // Nothing marks the end of a list without bullets, so the ad's running text would be read as its last items.
    [Theory]
    [InlineData("Varmt välkommen med din ansökan!")]
    [InlineData("Välkommen med din ansökan")]
    [InlineData("Sök redan i dag!")]
    [InlineData("Stor vikt läggs vid personlig lämplighet.")]
    [InlineData("Vi lägger stor vikt vid personlig lämplighet.")]
    [InlineData("Vi tror på god kommunikation.")]
    [InlineData("Urval sker löpande.")]
    [InlineData("Intervjuer hålls i mars.")]
    [InlineData("Då arbetet är fysiskt får du arbetskläder.")]
    [InlineData("Hos oss får du arbetskläder")]
    public void Read_ALineOfRunningText_EndsAListWithoutBulletsAndIsNoItem(string runningText)
    {
        ShouldBe(Read("Krav", "Truckkort A och B", "Vana av lagerarbete", "God fysik"),
            ["Truckkort A och B", "Vana av lagerarbete", "God fysik"], Nothing);

        ShouldBe(Read("Krav", "Truckkort A och B", "Vana av lagerarbete", runningText, "God fysik"),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);
        ShouldBe(Read("Meriterande", "", "Truckkort A och B", "", "Vana av lagerarbete", "", runningText, "", "God fysik"),
            Nothing, ["Truckkort A och B", "Vana av lagerarbete"]);
    }

    [Fact]
    public void Read_ALineOfRunningTextThatStatesARequirement_EndsTheListAndIsQuotedAsTheSentenceItIs() =>
        ShouldBe(Read("Meriterande", "Truckkort A och B", "Vi kräver att du har körkort B.", "God fysik"),
            ["Vi kräver att du har körkort B."], ["Truckkort A och B"]);

    [Fact]
    public void Read_ABulletTheEmployerWroteAsRunningText_IsStillAnItem() =>
        ShouldBe(Read("Krav", "• Truckkort A och B", "• Vi ser att du har god fysik", "• Vana av lagerarbete"),
            ["Truckkort A och B", "Vi ser att du har god fysik", "Vana av lagerarbete"], Nothing);

    [Fact]
    public void Read_ABreakInBulletStyle_EndsTheList() =>
        ShouldBe(Read("Krav", "• Truckkort A och B", "• Vana av lagerarbete", "Bageriet ligger vid torget"),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);

    [Fact]
    public void Read_TheItemCap_EndsTheList()
    {
        // The fifteenth line falls outside the list and carries no cue of its own. Ten are kept.
        var items = Enumerable.Range(1, 15).Select(n => $"- Moment nummer {n:00}").ToArray();
        var rules = Rules with { MaxQuotesPerKind = 100 };

        var quotes = JobAdRequirementReader.Read(rules, string.Join('\n', ["Krav", .. items]));

        quotes.Required.Count.ShouldBe(14);
        quotes.Required[^1].ShouldBe("Moment nummer 14");
    }

    [Fact]
    public void Read_ALongParagraph_EndsTheListAndTakesItsHeadingWithIt() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "Vårt bageri", $"Vi bakar {string.Join(' ', Enumerable.Repeat("bröd", 40))}"),
            ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_AParagraphOfSeveralSentences_EndsTheListAndTakesItsHeadingWithIt() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "Vårt bageri", "Vi bakar bröd. Det gör vi varje dag."),
            ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_AParagraphAfterABulletedList_LeavesTheLastItem() =>
        ShouldBe(Read("Krav", "- Truckkort A och B", "- Vana av lagerarbete", "- Vi bakar bröd. Det gör vi varje dag."),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);

    [Fact]
    public void Read_AHeadingFollowedByABlankLine_ReadsAListWhoseItemsAreSpacedOut() =>
        ShouldBe(Read("Krav", "", "Truckkort A och B", "", "", "Vana av lagerarbete", "", "Om oss", "", "Bullar och kaffe"),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);

    [Fact]
    public void Read_ASingleLineAfterAHeadingAndABlankLine_IsNoList() =>
        ShouldBe(Read("Krav", "", "Bageriet ligger vid torget", "", "Om oss"), Nothing, Nothing);

    [Fact]
    public void Read_AnItemWithACueOfItsOwn_TakesItsOwnKind() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "Kunskaper i finska är meriterande"),
            ["Truckkort A och B"], ["Kunskaper i finska är meriterande"]);

    [Fact]
    public void Read_ANegatedItem_IsDroppedAndTheListGoesOn() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "Körkort är inget krav", "Vana av lagerarbete"),
            ["Truckkort A och B", "Vana av lagerarbete"], Nothing);

    [Theory]
    [InlineData("- ")]
    [InlineData("* ")]
    [InlineData("– ")]
    [InlineData("•")]
    [InlineData("  • ")]
    [InlineData("✓ ")]
    [InlineData("1. ")]
    [InlineData("2) ")]
    public void Read_AListMarker_IsNotPartOfTheQuote(string marker) =>
        ShouldBe(Read("Krav", $"{marker}Truckkort A och B"), ["Truckkort A och B"], Nothing);

    [Fact]
    public void Read_CharactersInsideAnItem_AreKeptAsTheyStand() =>
        ShouldBe(Read("Krav", "- Truckkort  A/B  (minst 2 år) – **viktigt**!"),
            ["Truckkort  A/B  (minst 2 år) – **viktigt**!"], Nothing);

    // --- Sentences outside the lists ---

    [Theory]
    [InlineData("Körkort B är ett krav för tjänsten.")]
    [InlineData("Truckkort krävs.")]
    [InlineData("Tjänsten kräver goda kunskaper i svenska.")]
    [InlineData("Arbetet innebär krav på god syn.")]
    [InlineData("Du måste kunna arbeta kvällar.")]
    [InlineData("God svenska är en förutsättning.")]
    [InlineData("Utbildning till bagare är ett skallkrav.")]
    public void Read_ASentenceWithARequirementCue_IsARequirement(string sentence) =>
        ShouldBe(Read($"Vi bakar bröd. {sentence} Välkommen till oss."), [sentence], Nothing);

    [Theory]
    [InlineData("Truckkort är meriterande.")]
    [InlineData("Kunskaper i finska är ett plus.")]
    [InlineData("Det är en fördel om du bor nära.")]
    [InlineData("Erfarenhet av kassa är önskvärt.")]
    [InlineData("Truckkort är meriterande men inget krav.")]
    public void Read_ASentenceWithAMeritCue_IsAMerit(string sentence) =>
        ShouldBe(Read($"Vi bakar bröd. {sentence} Välkommen till oss."), Nothing, [sentence]);

    [Fact]
    public void Read_ASentenceWithBothCues_IsARequirement() =>
        ShouldBe(Read("Körkort krävs och truckkort är meriterande."), ["Körkort krävs och truckkort är meriterande."], Nothing);

    [Theory]
    [InlineData("Ingen tidigare erfarenhet krävs.")]
    [InlineData("Körkort är inget krav.")]
    [InlineData("Körkort är inget absolut krav.")]
    [InlineData("Körkort är inte ett formellt krav för tjänsten.")]
    [InlineData("Inget av dessa språk är ett krav för tjänsten.")]
    [InlineData("Körkort är inget skallkrav.")]
    [InlineData("Du måste inte ha arbetat med detta tidigare.")]
    [InlineData("Du måste dock inte ha arbetat med detta tidigare.")]
    [InlineData("Måste du inte ha körkort söker du ändå.")]
    [InlineData("Erfarenhet krävs dock inte.")]
    [InlineData("Erfarenhet kräver vi inte.")]
    [InlineData("Det krävs ingen utbildning.")]
    [InlineData("Tjänsten kräver inte körkort.")]
    [InlineData("Truckkort är inte meriterande.")]
    [InlineData("Du får den utrustning som krävs.")]
    public void Read_ANegatedCue_GivesNothing(string sentence) =>
        ShouldBe(Read(sentence), Nothing, Nothing);

    [Theory]
    [InlineData("Körkort är ett absolut krav.")]
    [InlineData("Du måste ha körkort, inte nödvändigtvis för lastbil.")]
    [InlineData("Arbetet sker utan handledning, och truckkort är ett krav.")]
    public void Read_ACueThatIsNotTheThingNegated_IsStillARequirement(string sentence) =>
        ShouldBe(Read(sentence), [sentence], Nothing);

    [Fact]
    public void Read_AMeritThatIsSaidNotToBeARequirement_IsAMeritOnly() =>
        ShouldBe(Read("Erfarenhet av arbetsledning är meriterande, men inget absolut krav."),
            Nothing, ["Erfarenhet av arbetsledning är meriterande, men inget absolut krav."]);

    [Theory]
    [InlineData("Du arbetar med kravställning mot leverantörer.")]
    [InlineData("Rollen omfattar kravanalys och test.")]
    [InlineData("Kravställning")]
    [InlineData("Du hanterar kundkrav varje dag.")]
    public void Read_AWordThatOnlyContainsKrav_GivesNothing(string line) =>
        ShouldBe(Read(line, "Läsa ritningar", "Svetsa rostfritt"), Nothing, Nothing);

    [Fact]
    public void Read_ASentenceEndingInAColon_IsSkipped() =>
        ShouldBe(Read("Vi är ett litet bageri med lång historia som bakar bröd varje dag i veckan. Till det krävs följande:"),
            Nothing, Nothing);

    [Fact]
    public void Read_ALineThatStartsWithALowerCaseLetter_IsAFragmentAndSkipped() =>
        ShouldBe(Read("Vi tror att det för rollen", "krävs ett stort intresse för bröd."), Nothing, Nothing);

    [Theory]
    [InlineData("Erfarenhet av kassasystem, t.ex. Bullkassan, krävs.")]
    [InlineData("Vana av verktyg (t.ex. Excel) krävs.")]
    [InlineData("Vana av kontorsprogram, bl.a. Word, krävs.")]
    [InlineData("Intyg från A. Andersson krävs.")]
    [InlineData("Nivå 1. 2 eller 3 krävs.")]
    public void Read_AFullStopInsideASentence_DoesNotSplitIt(string sentence) =>
        ShouldBe(Read($"{sentence} Välkommen till oss."), [sentence], Nothing);

    // --- Every quote ---

    [Fact]
    public void Read_ASentenceOfExactlyTheGreatestLength_IsKept()
    {
        var sentence = $"Truckkort krävs {new string('x', 303)}.";
        sentence.Length.ShouldBe(320);

        ShouldBe(Read(sentence), [sentence], Nothing);
    }

    [Fact]
    public void Read_ASentenceOneCharacterTooLong_IsLeftOutAndNeverShortened()
    {
        var sentence = $"Truckkort krävs {new string('x', 304)}.";
        sentence.Length.ShouldBe(321);

        ShouldBe(Read($"{sentence} Körkort B krävs."), ["Körkort B krävs."], Nothing);
    }

    [Fact]
    public void Read_AnItemShorterThanTheLeastLength_IsLeftOut() =>
        ShouldBe(Read("Krav", "- Svenska", "- Körkort", "- Truckkort"), ["Truckkort"], Nothing);

    [Fact]
    public void Read_MoreThanTenOfAKind_KeepsTheFirstTenOfEachInTheAdsOrder()
    {
        var required = Enumerable.Range(1, 12).Select(n => $"Moment {n:00} krävs.").ToArray();
        var merits = Enumerable.Range(1, 11).Select(n => $"Kurs {n:00} är meriterande.").ToArray();

        ShouldBe(Read([.. merits, .. required]), required[..10], merits[..10]);
    }

    [Fact]
    public void Read_TheSameTextTwice_IsQuotedOnce() =>
        ShouldBe(Read("Krav", "Truckkort A och B", "", "Meriterande", "Truckkort A och B", "Kunskaper i finska"),
            ["Truckkort A och B"], ["Kunskaper i finska"]);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Read_EitherLineBreak_GivesTheSameQuotes(string lineBreak)
    {
        var description = string.Join(lineBreak,
            "Vi bakar bröd. Körkort B krävs.", "", "Krav", "", "- Truckkort A och B", "", "- Vana av lagerarbete", "", "Meriterande:",
            "Kunskaper i finska", "", "Om oss", "Bullar och kaffe");

        var quotes = JobAdRequirementReader.Read(Rules, description);

        ShouldBePiecesOf(quotes, description);
        ShouldBe(quotes, ["Körkort B krävs.", "Truckkort A och B", "Vana av lagerarbete"], ["Kunskaper i finska"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" \r\n\t\n  \n")]
    [InlineData("Krav")]
    [InlineData("Krav\n\n\n")]
    public void Read_ATextWithNothingToQuote_IsEmpty(string description) =>
        JobAdRequirementReader.Read(Rules, description).IsEmpty.ShouldBeTrue();

    [Fact]
    public void Read_ADescriptionLongerThanTheBound_IsNotRead()
    {
        const string requirement = "Truckkort krävs.";
        var atTheBound = requirement + new string(' ', Rules.MaxDescriptionLength - requirement.Length);

        JobAdRequirementReader.Read(Rules, atTheBound).Required.ShouldBe([requirement], "the control case");
        JobAdRequirementReader.Read(Rules, atTheBound + " ").IsEmpty.ShouldBeTrue();
    }

    // A text written to make a pattern work hard, as long as a description may be. A pattern that ran out of time
    // would empty the answer, so the requirement on the last line is the proof that none did.
    [Theory]
    [InlineData("inte ", "krävs")] // the bounded gap in a negation
    [InlineData("krav ", "")]
    [InlineData("a. B", "")] // a sentence boundary every fourth character
    [InlineData("A.\t", "")] // a boundary at white space that is not a space: the word before it is one letter, not the line
    [InlineData("A.\u00a0", "")]
    [InlineData("(t.ex. ", "")] // an abbreviation at every boundary
    [InlineData("• ", "")]
    [InlineData("*", "")]
    [InlineData("är ett krav som är ", "meriterande")]
    public void Read_ATextBuiltToMakeAPatternWorkHard_IsReadToItsEnd(string repeated, string tail)
    {
        const string requirement = "\nTruckkort krävs.";
        var room = Rules.MaxDescriptionLength - tail.Length - requirement.Length;
        var hard = string.Concat(Enumerable.Repeat(repeated, room / repeated.Length)) + tail;

        JobAdRequirementReader.Read(Rules, hard + requirement).Required.ShouldContain("Truckkort krävs.");
    }

    [Fact]
    public void Read_WhenAPatternRunsOutOfTime_ThrowsInsteadOfGivingSomeOfTheQuotes()
    {
        // The loader compiles only linear-time patterns, so no input is known that reaches this in production. The
        // backtracking pattern stands in for one. The fault goes to the caller, which serves the ad without quotes and
        // logs it: a reader that answered "none" here would hide that it ever happened.
        var slow = new Regex(@"^(\w+\s?)+$", RegexOptions.None, TimeSpan.FromMilliseconds(1));
        var late = $"{new string('a', 5000)}!";
        Should.Throw<RegexMatchTimeoutException>(() => slow.IsMatch(late));
        var rules = Rules with { Merit = Rules.Merit with { Cues = [slow] } };

        JobAdRequirementReader.Read(rules, "Truckkort krävs.").Required.ShouldBe(["Truckkort krävs."], "the control case");
        Should.Throw<RegexMatchTimeoutException>(
            () => JobAdRequirementReader.Read(rules, $"Truckkort krävs.\n{late.ToUpperInvariant()}"));
    }
}
