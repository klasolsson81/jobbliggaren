using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2556: in how many of the ordinary CVs the user's own number is read. The counts are exact.</summary>
public class OrdinaryPhoneLayoutsTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    [Fact]
    public void InEveryOrdinaryLayout_TheCountsAreExact() => CountsOf(OrdinaryPhoneLayouts.All()).ShouldBe(
        [
            "title: Säljare, Exempel Två, testa@example.org: 955 × none, 1265 × the user's own",
            "title: Säljare, Exempel Två, kattis85@example.org: 955 × none, 1265 × the user's own",
            "title: Säljare på Exempel Två, testa@example.org: 838 × none, 1382 × the user's own",
            "title: Säljare på Exempel Två, kattis85@example.org: 838 × none, 1382 × the user's own",
            "title: Säljare – Exempel Två, testa@example.org: 955 × none, 1265 × the user's own",
            "title: Säljare – Exempel Två, kattis85@example.org: 955 × none, 1265 × the user's own",
            "title: Projektledare, Scrum Master, testa@example.org: 955 × none, 1265 × the user's own",
            "title: Projektledare, Scrum Master, kattis85@example.org: 955 × none, 1265 × the user's own",
            "title: Exempel Två, Säljare, testa@example.org: 955 × none, 1265 × the user's own",
            "title: Exempel Två, Säljare, kattis85@example.org: 955 × none, 1265 × the user's own",
            "title: Exempel Två / Säljare, testa@example.org: 955 × none, 1265 × the user's own",
            "title: Exempel Två / Säljare, kattis85@example.org: 955 × none, 1265 × the user's own",
            "title: Exempel Två / Exempel Tre, testa@example.org: 957 × none, 1263 × the user's own",
            "title: Exempel Två / Exempel Tre, kattis85@example.org: 972 × none, 1248 × the user's own",
            "after the jobs: number above the address: 969 × none, 1251 × the user's own",
            "after the jobs: number below the address: 810 × none, 1410 × the user's own",
            "after the jobs: number, blank line, address: 969 × none, 1251 × the user's own",
            "after the jobs: address, blank line, number: 1001 × none, 1219 × the user's own",
            "after the jobs: town and country above: 985 × none, 1235 × the user's own",
            "after the jobs: street and town above: 985 × none, 1235 × the user's own",
            "after the jobs: town like a name above: 985 × none, 1235 × the user's own",
            "after the jobs: longer own name above: 985 × none, 1235 × the user's own",
            "after the jobs: address only at the top: 2220 × none",
            "after the jobs: no address in the CV: 2156 × none, 64 × the user's own",
            "after the jobs: name on two lines: 969 × none, 1251 × the user's own",
            "after the jobs: name on the third line: 810 × none, 1410 × the user's own",
            "side column first: 969 × none, 1251 × the user's own",
            "after the jobs, under an unknown contact heading: Kontaktinfo: 1147 × none, 1073 × the user's own",
            "after the jobs, under an unknown contact heading: Personalia: 1187 × none, 1033 × the user's own",
            "after the jobs, another address: number above: 2157 × none, 63 × the user's own",
            "after the jobs, another address: number below: 2220 × none",
            "after the jobs, another address: town and country above: 2157 × none, 63 × the user's own",
            "after the jobs, another address, under Personuppgifter: number above: 1160 × none, 1060 × the user's own",
            "after the jobs, another address, under Personuppgifter: number below: 1239 × none, 981 × the user's own",
            "after the jobs, another address: own name above: 986 × none, 1234 × the user's own",
            "last under an education: number above the address: 1139 × none, 1081 × the user's own",
            "last under an education: number below the address: 858 × none, 1362 × the user's own",
            "last under an education, another address: 2220 × none",
            "last under an education, no address: 2156 × none, 64 × the user's own",
            "last under an education, no blank line: number above the address: 1155 × none, 1065 × the user's own",
            "last under an education, no blank line: number below the address: 858 × none, 1362 × the user's own",
            "last under the references: number above the address: 1139 × none, 1081 × the user's own",
            "last under the references: number below the address: 858 × none, 1362 × the user's own",
            "last under Språk: number below the address: 1147 × none, 1073 × the user's own",
            "last under Språk: number above the address: 1171 × none, 1049 × the user's own",
            "last under Kompetenser: number below the address: 1147 × none, 1073 × the user's own",
            "last under Kompetenser: number above the address: 1171 × none, 1049 × the user's own",
            "last under Körkort: number below the address: 1147 × none, 1073 × the user's own",
            "last under Körkort: number above the address: 1171 × none, 1049 × the user's own",
            "last under Intressen: number below the address: 1147 × none, 1073 × the user's own",
            "last under Intressen: number above the address: 1171 × none, 1049 × the user's own",
            "last under Certifikat: number below the address: 1147 × none, 1073 × the user's own",
            "last under Certifikat: number above the address: 1171 × none, 1049 × the user's own",
            "last under Övrigt: number below the address: 1147 × none, 1073 × the user's own",
            "last under Övrigt: number above the address: 1171 × none, 1049 × the user's own",
            "under a job in the middle of the CV: number above the address: 1139 × none, 1081 × the user's own",
            "under a job in the middle of the CV: number below the address: 858 × none, 1362 × the user's own",
            "above the first job, under Kontakt: town like a name above: 959 × none, 1261 × the user's own",
            "above the first job, under Kontakt: town and country above: 971 × none, 1249 × the user's own",
            "above the first job, under Kontakt: longer own name above: 842 × none, 1378 × the user's own",
            "above the first job, under Kontakt: a period in the profile: 955 × none, 1265 × the user's own",
            "above the first job, under Kontakt: no blank line below: 955 × none, 1265 × the user's own",
            "line: ... | Körkort B, testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: ... | Körkort B, testa@example.org below: 1 × none, 9 × the user's own",
            "line: ... | Körkort B, kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: ... | Körkort B, kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: Körkort B | ..., testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: Körkort B | ..., testa@example.org below: 1 × none, 9 × the user's own",
            "line: Körkort B | ..., kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: Körkort B | ..., kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: ..., Körkort B, testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: ..., Körkort B, testa@example.org below: 1 × none, 9 × the user's own",
            "line: ..., Körkort B, kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: ..., Körkort B, kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: Contact Number: ..., testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: Contact Number: ..., testa@example.org below: 1 × none, 9 × the user's own",
            "line: Contact Number: ..., kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: Contact Number: ..., kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: Telephone Number: ..., testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: Telephone Number: ..., testa@example.org below: 1 × none, 9 × the user's own",
            "line: Telephone Number: ..., kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: Telephone Number: ..., kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: Web Developer | ..., testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: Web Developer | ..., testa@example.org below: 1 × none, 9 × the user's own",
            "line: Web Developer | ..., kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: Web Developer | ..., kattis85@example.org below: 1 × none, 9 × the user's own",
            "line: ... | Web Developer, testa@example.org on the line: 1 × none, 9 × the user's own",
            "line: ... | Web Developer, testa@example.org below: 1 × none, 9 × the user's own",
            "line: ... | Web Developer, kattis85@example.org on the line: 1 × none, 9 × the user's own",
            "line: ... | Web Developer, kattis85@example.org below: 1 × none, 9 × the user's own",
            "last line of the CV, under Språk: name, number and address: 2 × none, 8 × the user's own",
            "last line of the CV, under Körkort: name, number and address: 2 × none, 8 × the user's own",
            "last line of the CV, under Utbildning: name, number and address: 2 × none, 8 × the user's own",
            "sentence in the profile: 1 × none, 9 × the user's own",
            "other groups: 070-555 2012: 2 × the user's own",
            "other groups: 07012 34567: 2 × the user's own",
            "other groups: 07 01 23 45 67: 2 × the user's own",
            "other groups: +46 70 555 2012: 2 × the user's own",
            "other groups: 070 5552012: 2 × the user's own",
            "other groups: 0705 55 20 12: 2 × the user's own",
            "other groups: 070-55 520 12: 2 × the user's own",
            "other groups: 08 555 2012: 2 × the user's own",
            "other groups: 0701-234 567: 2 × the user's own",
        ]);

    [Fact]
    public void InAContactSectionOfAnothersBelowTheJobs_ANumberIsReadOnlyWhereTheHeadingIsAboutTheUserAndNothingNamesAnother() =>
        CountsOf(OrdinaryPhoneLayouts.WithAnothersContactSection()).Where(line => !line.EndsWith(": 24 \u00d7 none", StringComparison.Ordinal)).ShouldBe(
        [
            "Personuppgifter, another's: 08-465 004 05: 24 \u00d7 another's",
            "Personuppgifter, another's: Platschef / 08-465 004 05: 24 \u00d7 another's",
            "Personuppgifter, another's: chef@example.com / 08-465 004 05: 6 \u00d7 another's, 18 \u00d7 none",
            "Personuppgifter, another's: 08-465 004 05 / chef@example.com: 6 \u00d7 another's, 18 \u00d7 none",
            "Personuppgifter, another's: Exempelgatan 5, 412 58 Göteborg / 08-465 004 05: 24 \u00d7 another's",
        ]);

    [Fact]
    public void AnothersNumberAmongTheUsersOwnLinesBelowTheJobs_IsNotRead() =>
        CountsOf(OrdinaryPhoneLayouts.WithAnotherAmongTheUsersLines()).Where(line => !line.EndsWith(": 192 \u00d7 none", StringComparison.Ordinal))
            // Below the user's name the address may be the user's.
            .ShouldBe(["among the user's own: chef@example.com / 08-465 004 05: 36 \u00d7 another's, 156 \u00d7 none"]);

    [Fact]
    public void WithMonthsInTheJobsPeriod_TheCountsAreTheSame() =>
        CountsOf(OrdinaryPhoneLayouts.WithMonths()).ShouldBe(CountsOf(OrdinaryPhoneLayouts.All()));

    private List<string> CountsOf(IEnumerable<(string Set, PhoneNumberLayouts.Layout Layout)> layouts) =>
        [.. layouts.GroupBy(one => one.Set, one => one.Layout).Select(set =>
            $"{set.Key}: {string.Join(", ", PhoneNumberLayouts.Counts(set, text => _sut.Segment(text).Content.Contact.Phone))}")];
}
