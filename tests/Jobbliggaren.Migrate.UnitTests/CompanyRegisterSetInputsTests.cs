using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// What the three company-register set modes read from their environment (#2403, ADR 0198; K8). The
/// kind is read first and decides everything else; the connection string resolves through the
/// <c>_FILE</c> seam the box uses; every other value is read when the operation asks for it. A value
/// that is missing, not in its form, or stated for an operation that does not take it is named by its
/// variable and never echoed.
/// </summary>
public class CompanyRegisterSetInputsTests
{
    private const string ConnectionString = "Host=db.invalid;Database=jobbliggaren;Username=app;Password=SENTINEL-PASSWORD-4471";
    private const string SetPath = "/run/jbl-set/SENTINEL-PATH-set.txt";
    private const string Instant = "2026-12-15T07:16:09.399899+00:00";

    // A value of the kind a variable must never echo: a ten-digit number that is no one's.
    private const string Sentinel = "5599000018";

    private static readonly DateTimeOffset InstantValue =
        new DateTimeOffset(2026, 12, 15, 7, 16, 9, TimeSpan.Zero).AddTicks(3_998_990);

    private static Func<string, string?> Env(params (string Key, string? Value)[] pairs) =>
        key => Array.Find(pairs, p => p.Key == key).Value;

    // The pairs given first win, so a test can override any of the stated defaults.
    private static Func<string, string?> Stated(params (string Key, string? Value)[] overrides) =>
        Env([
            .. overrides,
            (CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.LegalForms21And22),
            (CompanyRegisterSetInputs.ConnectionStringVariable, ConnectionString),
            (CompanyRegisterSetInputs.PathVariable, SetPath),
        ]);

    private static string NoFile(string path) =>
        throw new InvalidOperationException("The file reader was called unexpectedly.");

    [Fact]
    public void Read_NeedsOnlyTheKindTheConnectionStringAndThePath()
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated(), NoFile);

        inputs.Kind.ShouldBe(CompanyRegisterSetKind.LegalForms21And22);
        inputs.AppConnectionString.ShouldBe(ConnectionString);
        inputs.Path.ShouldBe(SetPath);
    }

    [Theory]
    [InlineData("legal-forms-21-22", CompanyRegisterSetKind.LegalForms21And22)]
    [InlineData("org-nr-beginning-with-1", CompanyRegisterSetKind.OrgNrBeginningWith1)]
    public void Read_TakesTheKindByItsText(string text, CompanyRegisterSetKind kind)
    {
        CompanyRegisterSetInputs.Read(Stated((CompanyRegisterSetInputs.KindVariable, text)), NoFile).Kind.ShouldBe(kind);
    }

    // K8: exactly the two texts. Not the enum's C# name, another case, or whitespace around a text.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Legal-Forms-21-22")]
    [InlineData("LEGAL-FORMS-21-22")]
    [InlineData(" legal-forms-21-22")]
    [InlineData("org-nr-beginning-with-1 ")]
    [InlineData("LegalForms21And22")]
    [InlineData("OrgNrBeginningWith1")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("legal-forms-21-22,org-nr-beginning-with-1")]
    [InlineData(Sentinel)]
    public void Read_RefusesAnyOtherKind_NamingTheVariable_AndNeverEchoingIt(string? text)
    {
        var ex = Should.Throw<CompanyRegisterSetInputException>(() =>
            CompanyRegisterSetInputs.Read(Stated((CompanyRegisterSetInputs.KindVariable, text)), NoFile));

        ex.Variable.ShouldBe(CompanyRegisterSetInputs.KindVariable);
        if (!string.IsNullOrWhiteSpace(text))
            ex.Message.ShouldNotContain(text.Trim());
    }

    // The kind is the first thing read: without it nothing else is looked at.
    [Fact]
    public void Read_NamesTheKindFirst_WhenEverythingIsMissing()
    {
        Should.Throw<CompanyRegisterSetInputException>(() => CompanyRegisterSetInputs.Read(Env(), NoFile))
            .Variable.ShouldBe(CompanyRegisterSetInputs.KindVariable);
    }

    [Fact]
    public void Read_ResolvesTheConnectionStringThroughTheFileSeam()
    {
        var getEnv = Env(
            (CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1),
            (CompanyRegisterSetInputs.ConnectionStringVariable + "_FILE", "/run/secrets/migrate_app"),
            (CompanyRegisterSetInputs.PathVariable, SetPath));

        var inputs = CompanyRegisterSetInputs.Read(
            getEnv, path => path == "/run/secrets/migrate_app" ? ConnectionString + "\n" : NoFile(path));

        inputs.AppConnectionString.ShouldBe(ConnectionString);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Read_RefusesAMissingConnectionString_NamingTheVariable(string? value)
    {
        var ex = Should.Throw<CompanyRegisterSetInputException>(() => CompanyRegisterSetInputs.Read(
            Stated((CompanyRegisterSetInputs.ConnectionStringVariable, value)), NoFile));

        ex.Variable.ShouldBe(CompanyRegisterSetInputs.ConnectionStringVariable);
        ex.Message.ShouldNotContain(SetPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Read_RefusesAMissingPath_NamingTheVariable(string? value)
    {
        var ex = Should.Throw<CompanyRegisterSetInputException>(() => CompanyRegisterSetInputs.Read(
            Stated((CompanyRegisterSetInputs.PathVariable, value)), NoFile));

        ex.Variable.ShouldBe(CompanyRegisterSetInputs.PathVariable);
        ex.Message.ShouldNotContain("SENTINEL-PASSWORD");
    }

    [Fact]
    public void TheValues_AreReadInTheirOneForm()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Stated(
                (CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant),
                (CompanyRegisterSetInputs.ExpectedCountVariable, "8046"),
                (CompanyRegisterSetInputs.SizeVariable, "8046")),
            NoFile);

        inputs.NotSyncedAfter().ShouldBe(InstantValue);
        inputs.NotSyncedAfterIfStated().ShouldBe(InstantValue);
        inputs.ExportNotSyncedAfter().ShouldBe(InstantValue);
        inputs.ExpectedCount().ShouldBe(8046);
        inputs.Size().ShouldBe(8046);
    }

    [Fact]
    public void ExportStamp_IsTheStamp_WhenNoCutoffIsStated()
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated((CompanyRegisterSetInputs.StampVariable, Instant)), NoFile);

        inputs.ExportStamp().ShouldBe(InstantValue);
    }

    // K8: a variable of the other kind's export is refused, never ignored.
    [Fact]
    public void ExportStamp_RefusesAStatedCutoff_NamingIt_EvenWithAValidStamp()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Stated(
                (CompanyRegisterSetInputs.StampVariable, Instant),
                (CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant)),
            NoFile);

        Should.Throw<CompanyRegisterSetInputException>(() => inputs.ExportStamp())
            .Variable.ShouldBe(CompanyRegisterSetInputs.NotSyncedAfterVariable);
    }

    [Fact]
    public void ExportNotSyncedAfter_RefusesAStatedStamp_NamingIt_EvenWithAValidCutoff()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Stated(
                (CompanyRegisterSetInputs.KindVariable, CompanyRegisterSetKindText.OrgNrBeginningWith1),
                (CompanyRegisterSetInputs.StampVariable, Instant),
                (CompanyRegisterSetInputs.NotSyncedAfterVariable, Instant)),
            NoFile);

        Should.Throw<CompanyRegisterSetInputException>(() => inputs.ExportNotSyncedAfter())
            .Variable.ShouldBe(CompanyRegisterSetInputs.StampVariable);
    }

    // A value that is not in its form is still a stated value: it is refused, not overlooked.
    [Fact]
    public void ExportStamp_RefusesACutoffThatIsStatedButMalformed()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Stated(
                (CompanyRegisterSetInputs.StampVariable, Instant),
                (CompanyRegisterSetInputs.NotSyncedAfterVariable, "x")),
            NoFile);

        Should.Throw<CompanyRegisterSetInputException>(() => inputs.ExportStamp())
            .Variable.ShouldBe(CompanyRegisterSetInputs.NotSyncedAfterVariable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void NotSyncedAfterIfStated_IsNull_WhenTheVariableIsNotSet(string? value)
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated((CompanyRegisterSetInputs.NotSyncedAfterVariable, value)), NoFile);

        inputs.NotSyncedAfterIfStated().ShouldBeNull();
    }

    [Fact]
    public void NotSyncedAfterIfStated_RefusesAValueNotInItsForm_RatherThanTreatingItAsUnset()
    {
        var inputs = CompanyRegisterSetInputs.Read(
            Stated((CompanyRegisterSetInputs.NotSyncedAfterVariable, "2026-12-15")), NoFile);

        Should.Throw<CompanyRegisterSetInputException>(() => inputs.NotSyncedAfterIfStated())
            .Variable.ShouldBe(CompanyRegisterSetInputs.NotSyncedAfterVariable);
    }

    public static TheoryData<string, string?> RefusedInstants() => new()
    {
        { CompanyRegisterSetInputs.StampVariable, null },
        { CompanyRegisterSetInputs.StampVariable, "2026-12-15T07:16:09+00:00" },
        { CompanyRegisterSetInputs.StampVariable, "2026-12-15T07:16:09.399899Z" },
        { CompanyRegisterSetInputs.StampVariable, "2026-12-15T07:16:09.399899" },
        { CompanyRegisterSetInputs.StampVariable, Sentinel },
        { CompanyRegisterSetInputs.NotSyncedAfterVariable, null },
        { CompanyRegisterSetInputs.NotSyncedAfterVariable, "2026-12-15T07:16:09.3998991+00:00" },
        { CompanyRegisterSetInputs.NotSyncedAfterVariable, Sentinel },
    };

    [Theory]
    [MemberData(nameof(RefusedInstants))]
    public void AnInstant_MissingOrNotInItsForm_IsRefusedByItsName_AndNeverEchoed(string variable, string? value)
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated((variable, value)), NoFile);

        var ex = Should.Throw<CompanyRegisterSetInputException>(() =>
            variable == CompanyRegisterSetInputs.StampVariable ? inputs.ExportStamp() : inputs.NotSyncedAfter());

        ex.Variable.ShouldBe(variable);
        ex.Message.ShouldContain(variable);
        if (!string.IsNullOrEmpty(value))
            ex.ToString().ShouldNotContain(value);
    }

    public static TheoryData<string, string?> RefusedCounts()
    {
        var rows = new TheoryData<string, string?>();
        foreach (var variable in new[] { CompanyRegisterSetInputs.ExpectedCountVariable, CompanyRegisterSetInputs.SizeVariable })
        {
            rows.Add(variable, null);
            rows.Add(variable, "");
            rows.Add(variable, "0");
            rows.Add(variable, "-1");
            rows.Add(variable, "+8046");
            rows.Add(variable, " 8046");
            rows.Add(variable, "8046 ");
            rows.Add(variable, "8 046");
            rows.Add(variable, "8046.0");
            rows.Add(variable, "99999999999");
            rows.Add(variable, "SENTINEL-COUNT");
        }

        return rows;
    }

    // No default: an operation that is not told how many rows to expect does not run.
    [Theory]
    [MemberData(nameof(RefusedCounts))]
    public void ACount_MissingOrNotAPositiveWholeNumber_IsRefusedByItsName_AndNeverEchoed(string variable, string? value)
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated((variable, value)), NoFile);

        var ex = Should.Throw<CompanyRegisterSetInputException>(() =>
            variable == CompanyRegisterSetInputs.ExpectedCountVariable ? inputs.ExpectedCount() : inputs.Size());

        ex.Variable.ShouldBe(variable);
        ex.Message.ShouldNotContain("SENTINEL");
        ex.Message.ShouldNotContain("8046");
    }

    [Fact]
    public void ToString_ShowsNothingOfWhatWasRead()
    {
        var inputs = CompanyRegisterSetInputs.Read(Stated(), NoFile);

        var rendered = inputs.ToString();

        rendered.ShouldBe(nameof(CompanyRegisterSetInputs));
        rendered.ShouldNotContain("SENTINEL");
    }
}
