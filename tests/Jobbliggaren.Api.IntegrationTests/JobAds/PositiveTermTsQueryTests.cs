using System.Text;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.JobAds.Internal;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2147 — the positive half of <see cref="ExcludedTermTsQueryTests"/>: what the server makes of the residual
/// the parser returns, with and without <see cref="WebSearchText.WithoutNegation"/>.
/// </summary>
[Collection("Api")]
public class PositiveTermTsQueryTests(ApiFactory factory)
{
    private const int RandomTexts = 20_000;

    private readonly ApiFactory _factory = factory;

    private sealed record Reading(string Raw, string Before, string After, string AfterTree);

    [Fact]
    public async Task ADashInsideAPlusWord_NeverNegates()
    {
        var raws = new List<string>
        {
            "lärare i(-deltid", "(-deltid", "(--deltid", "((-(-deltid", "x(or(-deltid", "kock<->deltid",
            "\"i\"-deltid", "\"\"-deltid", "\"a \"-deltid", "a:(-deltid", "\"x\"-or deltid",
        };
        raws.AddRange("!\"#$%&'()*+./:;<=>?@[\\]^_`{|}~".Select(c => $"i{c}-deltid"));

        var readings = await ReadAsync(raws);

        readings.Count.ShouldBe(raws.Count);
        readings.Count(r => r.Before.Contains('!')).ShouldBeGreaterThan(10, "premise: websearch negates these as typed");
        AssertNoNegation(readings);
        readings.Single(r => r.Raw == "i(-deltid").After.ShouldBe("'deltid'");
    }

    [Theory]
    [InlineData("it-tekniker e-post")]
    [InlineData("c++ c# .net")]
    [InlineData("\"röda korset\" kock")]
    [InlineData("kock or snickare")]
    [InlineData("sälj/marknad, göteborg")]
    [InlineData("a:-b")]
    [InlineData("volvo - scania")]
    public async Task AHarmlessSearch_KeepsItsTsQuery(string raw)
    {
        var reading = (await ReadAsync([raw])).ShouldHaveSingleItem();

        reading.Before.ShouldNotBeEmpty();
        reading.After.ShouldBe(reading.Before);
    }

    /// <summary>
    /// Fragments joined by a seeded generator, so a new operator in a later PostgreSQL shows here. Two known
    /// differences are kept out of it, neither a negation: a quoted token whose type starts with the dash
    /// ("-5", "-~x", "-/x") loses it, and "or" followed by nothing but a dash becomes a word, so a word ends
    /// every text.
    /// </summary>
    [Fact]
    public async Task RandomTexts_NeverNegate_AndTheHarmlessOnesKeepTheirTsQuery()
    {
        string[] fragments =
        [
            "-", "-", "-", "(", ")", "\"", "\"", " ", " ", "!", "&", "|", "<", ">", ":", "\\", "'", "*", "+", ",", ".",
            "@", "#", "=", "%", "$", "?", ";", "[", "{", "^", "`", "lärare", "deltid", "x", "or", "i",
        ];
#pragma warning disable CA5394 // a seeded generator is the point: every run reads the same texts
        var random = new Random(2147);
        var raws = Enumerable.Range(0, RandomTexts).Select(_ =>
        {
            var text = new StringBuilder();
            for (var i = random.Next(2, 11); i > 0; i--)
                text.Append(fragments[random.Next(fragments.Length)]);
            return text.Append(" kock").ToString();
        }).ToList();
#pragma warning restore CA5394

        var readings = await ReadAsync(raws);

        readings.Count(r => r.Before.Contains('!')).ShouldBeGreaterThan(100, "premise: the generator reaches the defect");
        AssertNoNegation(readings);
        readings.Where(r => !r.Before.Contains('!') && r.After != r.Before).ShouldBeEmpty();
    }

    private static void AssertNoNegation(IReadOnlyList<Reading> readings)
    {
        readings.Where(r => r.After.Contains('!')).ShouldBeEmpty();
        // querytree is "T" when no part of the query can use the index: the whole table is read.
        readings.Where(r => r.AfterTree == "T").ShouldBeEmpty();
    }

    // The residual as production gets it: parsed first, so a token-initial dash is already an exclusion.
    private async Task<IReadOnlyList<Reading>> ReadAsync(IReadOnlyList<string> raws)
    {
        var ct = TestContext.Current.CancellationToken;
        var parser = new SearchQueryParser();
        var parsed = raws
            .Select(raw => (Raw: raw, Residual: parser.Parse(raw).ResidualQ))
            .Where(p => p.Residual is not null)
            .ToList();
        var raw = parsed.Select(p => p.Raw).ToArray();
        var before = parsed.Select(p => p.Residual!).ToArray();
        var after = parsed
            .Select(p => new TextTerm(p.Residual!, null, [], TextTermRole.Positive).FullTextQuery)
            .ToArray();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database
            .SqlQuery<Reading>($"""
                SELECT t.raw AS raw,
                       websearch_to_tsquery('swedish', t.before)::text AS before,
                       websearch_to_tsquery('swedish', t.after)::text AS after,
                       querytree(websearch_to_tsquery('swedish', t.after)) AS after_tree
                FROM unnest({raw}, {before}, {after}) AS t(raw, before, after)
                """)
            .ToListAsync(ct);
    }
}
