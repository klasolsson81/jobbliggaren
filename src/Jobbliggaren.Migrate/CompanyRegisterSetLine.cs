using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;

namespace Jobbliggaren.Migrate;

/// <summary>The one line a set mode prints: a fixed prefix and the outcome as JSON, without the
/// fields the operation did not set.</summary>
internal static class CompanyRegisterSetLine
{
    internal const string Prefix = "JBL_COMPANY_REGISTER_SET ";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Converters = { new KindConverter(), new InstantConverter(), new JsonStringEnumConverter() },
    };

    internal static string Format(CompanyRegisterSetOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return Prefix + JsonSerializer.Serialize(outcome, Options);
    }

    private sealed class KindConverter : JsonConverter<CompanyRegisterSetKind>
    {
        public override CompanyRegisterSetKind Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(
            Utf8JsonWriter writer, CompanyRegisterSetKind value, JsonSerializerOptions options) =>
            writer.WriteStringValue(CompanyRegisterSetKindText.ToText(value));
    }

    private sealed class InstantConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        // Raw: the default encoder writes the offset's plus sign as an escape, and the text is
        // digits and punctuation that JSON does not need escaped.
        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteRawValue($"\"{CompanyRegisterSetTime.ToText(value)}\"");
    }
}

/// <summary>The two texts a set's kind has in the environment and on the line.</summary>
internal static class CompanyRegisterSetKindText
{
    internal const string LegalForms21And22 = "legal-forms-21-22";
    internal const string OrgNrBeginningWith1 = "org-nr-beginning-with-1";

    internal static bool TryParse(string? text, out CompanyRegisterSetKind kind)
    {
        switch (text)
        {
            case LegalForms21And22:
                kind = CompanyRegisterSetKind.LegalForms21And22;
                return true;
            case OrgNrBeginningWith1:
                kind = CompanyRegisterSetKind.OrgNrBeginningWith1;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    internal static string ToText(CompanyRegisterSetKind kind) =>
        kind switch
        {
            CompanyRegisterSetKind.LegalForms21And22 => LegalForms21And22,
            CompanyRegisterSetKind.OrgNrBeginningWith1 => OrgNrBeginningWith1,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}

/// <summary>
/// The one text form of a <c>synced_at</c> value, for the environment variables that state one and
/// the lines that print one. Six fractional digits is the column's whole precision, so a value read
/// from a line and given back in a variable is the same instant.
/// </summary>
internal static class CompanyRegisterSetTime
{
    internal const string Format = "yyyy-MM-ddTHH:mm:ss.ffffffzzz";

    internal static string ToText(DateTimeOffset value) =>
        value.ToUniversalTime().ToString(Format, CultureInfo.InvariantCulture);

    internal static bool TryParse(string? text, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(
            text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
}
