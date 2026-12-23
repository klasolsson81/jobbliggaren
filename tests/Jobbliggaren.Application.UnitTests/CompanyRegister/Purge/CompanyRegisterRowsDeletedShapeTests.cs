using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Auditing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister.Purge;

/// <summary>
/// The audit row of a deletion of company-register rows by a set (#2403, ADR 0198; security-auditor c
/// and K12). The auditor stores a system event as JSON of every public property of its runtime type, so
/// the property set is what reaches <c>audit_log</c>, and it is pinned exactly: counts, timestamps, the
/// run's id and four strings, each fixed or one of two constants. No member can hold an organisation
/// number, a name, a digest of the set, a path or an operator, because no such member exists.
/// </summary>
public class CompanyRegisterRowsDeletedShapeTests
{
    private const string GroundOfForms = "ADR 0198 Amendment 2026-12-15 point 6";
    private const string GroundOfEstates = "ADR 0198 Amendment 2026-12-15 (2) point 1";

    // Letters only, so no run of ten digits can appear in it by chance.
    private static readonly Guid RunId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    private static readonly DateTimeOffset Cutoff = new DateTimeOffset(2026, 7, 1, 3, 0, 0, TimeSpan.Zero).AddTicks(1_234_560);
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CompletedAt = StartedAt.AddSeconds(3);

    private static CompanyRegisterRowsDeleted Event(
        int rowsDeleted = 8_046, int setSize = 8_046, string ground = GroundOfForms) => new(
        AggregateId: RunId,
        OccurredAt: CompletedAt,
        Ground: ground,
        RowsDeleted: rowsDeleted,
        RowsDeletedActive: 0,
        RowsDeletedDeregistered: rowsDeleted,
        ExpectedCount: rowsDeleted,
        SetSize: setSize,
        NotSyncedAfter: Cutoff,
        StartedAt: StartedAt,
        CompletedAt: CompletedAt);

    [Fact]
    public void HasExactlyTheseProperties()
    {
        Properties(typeof(CompanyRegisterRowsDeleted)).ShouldBe(
        [
            "AggregateId:Guid", "AggregateType:String", "CompletedAt:DateTimeOffset", "EventType:String",
            "ExpectedCount:Int32", "Ground:String", "NotSyncedAfter:DateTimeOffset", "OccurredAt:DateTimeOffset",
            "RowsDeleted:Int32", "RowsDeletedActive:Int32", "RowsDeletedDeregistered:Int32", "Selector:String",
            "SetSize:Int32", "StartedAt:DateTimeOffset",
        ]);
    }

    [Fact]
    public void TheStoredPayload_HasExactlyTheseKeys_AsSystemEventAuditorSerialisesIt()
    {
        var evt = Event();

        // As SystemEventAuditor serialises it.
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(evt, evt.GetType()));

        payload.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ShouldBe(
        [
            "AggregateId", "AggregateType", "CompletedAt", "EventType", "ExpectedCount", "Ground",
            "NotSyncedAfter", "OccurredAt", "RowsDeleted", "RowsDeletedActive", "RowsDeletedDeregistered",
            "Selector", "SetSize", "StartedAt",
        ]);
    }

    // The selector is the same for both sets, since the deletion's predicate is the same (K12).
    [Theory]
    [InlineData(GroundOfForms)]
    [InlineData(GroundOfEstates)]
    public void TheFixedStrings_AreTheSame_WhateverTheEventWasBuiltFrom(string ground)
    {
        var first = Event(rowsDeleted: 1, setSize: 1, ground);
        var second = Event(rowsDeleted: 8_046, setSize: 9_000, ground);

        foreach (var evt in new[] { first, second })
        {
            evt.EventType.ShouldBe("System.CompanyRegisterRowsDeleted");
            evt.AggregateType.ShouldBe("System.CompanyRegisterRowsDeletion");
            evt.Selector.ShouldBe("organization-number-set-not-synced-after-cutoff");
            evt.Ground.ShouldBe(ground);
        }

        CompanyRegisterRowsDeleted.EventTypeName.ShouldBe("System.CompanyRegisterRowsDeleted");
        CompanyRegisterRowsDeleted.AggregateTypeName.ShouldBe("System.CompanyRegisterRowsDeletion");
        CompanyRegisterRowsDeleted.SelectorName.ShouldBe(first.Selector);
    }

    // K12: the two grounds, pinned by their text.
    [Fact]
    public void TheTwoGrounds_AreTheseTexts()
    {
        CompanyRegisterRowsDeleted.GroundLegalForms21And22.ShouldBe(GroundOfForms);
        CompanyRegisterRowsDeleted.GroundOrgNrBeginningWith1.ShouldBe(GroundOfEstates);
    }

    // The ground is a constructor parameter, never free text: any third value is refused.
    [Theory]
    [InlineData("")]
    [InlineData("ADR 0198 Amendment 2026-12-15 (2) point 2")]
    [InlineData("adr 0198 amendment 2026-12-15 point 6")]
    [InlineData("ADR 0198 Amendment 2026-12-15 point 6 ")]
    [InlineData("organization-number-set-not-synced-after-cutoff")]
    [InlineData(null)]
    public void AThirdGround_IsRefused(string? ground)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Event(ground: ground!));
    }

    // A caller cannot pass another selector, and neither string can be changed after construction.
    [Fact]
    public void TheSelector_CannotBeSetByTheCaller_AndTheGroundOnlyThroughTheCheckedParameter()
    {
        var parameters = typeof(CompanyRegisterRowsDeleted).GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.Name)
            .ToList();

        parameters.ShouldNotContain(nameof(CompanyRegisterRowsDeleted.Selector));
        parameters.ShouldContain(nameof(CompanyRegisterRowsDeleted.Ground));
        typeof(CompanyRegisterRowsDeleted).GetProperty(nameof(CompanyRegisterRowsDeleted.Selector))!.CanWrite.ShouldBeFalse();
        typeof(CompanyRegisterRowsDeleted).GetProperty(nameof(CompanyRegisterRowsDeleted.Ground))!.CanWrite.ShouldBeFalse();
    }

    // K6: the sweep's relative floor reads the largest RowsUpserted of System.CompanyRegisterSynced rows.
    // A deletion's row has another event type, and no RowsUpserted key for any reader to pick up.
    [Fact]
    public void TheEventType_DiffersFromTheSyncs_AndThePayloadHasNoRowsUpserted()
    {
        var synced = new CompanyRegisterSynced(
            AggregateId: RunId, OccurredAt: CompletedAt, RowsUpserted: 1, RowsDeregistered: 0,
            RowsExcludedPersonnummerShaped: 0, RowsExcludedInvalid: 0, RowsExcludedLegalForm: 0,
            RowsExcludedNaturalPersonIdentity: 0, TotalRowsFetched: 1, SweepApplied: true, SweepSkipReason: null,
            FailedLegalFormCount: 0, RowsMisrouted: 0, StartedAt: StartedAt, CompletedAt: CompletedAt);
        var deleted = Event();

        deleted.EventType.ShouldNotBe(synced.EventType);
        deleted.AggregateType.ShouldNotBe(synced.AggregateType);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(deleted, deleted.GetType()));
        payload.RootElement.TryGetProperty(nameof(CompanyRegisterSynced.RowsUpserted), out _).ShouldBeFalse();
    }

    [Fact]
    public void ThePayload_HasNoRunOfTenDigits()
    {
        var evt = Event();

        var json = JsonSerializer.Serialize(evt, evt.GetType());

        Regex.IsMatch(json, "[0-9]{10}").ShouldBeFalse(json);
    }

    private static List<string> Properties(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .Select(p => $"{p.Name}:{p.PropertyType.Name}")
            .Order(StringComparer.Ordinal)];
}
