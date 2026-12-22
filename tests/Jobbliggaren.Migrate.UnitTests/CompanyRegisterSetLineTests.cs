using System.Text.Json;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// The text forms the set modes read from the environment and print on their line (#2403, ADR 0198).
/// Both directions are Migrate's: the operations carry the kind and the instants as values.
/// </summary>
public class CompanyRegisterSetLineTests
{
    private const CompanyRegisterSetKind Forms = CompanyRegisterSetKind.LegalForms21And22;
    private const CompanyRegisterSetKind Estates = CompanyRegisterSetKind.OrgNrBeginningWith1;

    [Fact]
    public void TheKinds_HaveOneTextEach_AndNoOtherTextIsAKind()
    {
        foreach (var kind in Enum.GetValues<CompanyRegisterSetKind>())
        {
            CompanyRegisterSetKindText.TryParse(CompanyRegisterSetKindText.ToText(kind), out var parsed).ShouldBeTrue();
            parsed.ShouldBe(kind);
        }

        CompanyRegisterSetKindText.ToText(Forms).ShouldBe("legal-forms-21-22");
        CompanyRegisterSetKindText.ToText(Estates).ShouldBe("org-nr-beginning-with-1");
        foreach (var text in new[] { null, "", "Legal-Forms-21-22", " legal-forms-21-22", "org-nr-beginning-with-1 ", "1", "LegalForms21And22" })
            CompanyRegisterSetKindText.TryParse(text, out _).ShouldBeFalse(text);
    }

    // What a line prints is what the next run's variables take, character for character.
    [Fact]
    public void Format_WritesTheKindAndEveryInstant_AsTheVariablesTakeThem()
    {
        var instant = new DateTimeOffset(2026, 12, 15, 8, 16, 9, TimeSpan.FromHours(1)).AddTicks(3_998_990);
        const string Text = "2026-12-15T07:16:09.399899+00:00";

        var line = CompanyRegisterSetLine.Format(new CompanyRegisterSetOutcome
        {
            Operation = CompanyRegisterSetOperation.Delete,
            Result = CompanyRegisterSetResult.Deleted,
            Kind = Estates,
            Stamp = instant,
            NotSyncedAfter = instant,
            LatestSyncedAt = instant,
            StartedAt = instant,
            CompletedAt = instant,
        });

        // The raw text, since a JSON reader would undo an escape a person copying the line would not.
        line.ShouldContain($"\"notSyncedAfter\":\"{Text}\"");

        using var record = JsonDocument.Parse(line[CompanyRegisterSetLine.Prefix.Length..]);
        record.RootElement.GetProperty("kind").GetString().ShouldBe("org-nr-beginning-with-1");
        foreach (var field in new[] { "stamp", "notSyncedAfter", "latestSyncedAt", "startedAt", "completedAt" })
            record.RootElement.GetProperty(field).GetString().ShouldBe(Text, field);
    }
}
