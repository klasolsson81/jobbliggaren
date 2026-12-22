using System.Text;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.CompanyRegister.Purge.SyntheticOrganizationNumbers;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister.Purge;

/// <summary>
/// The set file's format (#2403, ADR 0198; security-auditor K3): one ten-digit organisation number per
/// line, every line ended by a line feed, ascending ordinal order, UTF-8 without a byte order mark,
/// nothing else, and every line of the file's kind. Every deviation refuses the whole file, and a
/// refusal carries a count of bad lines and never a line. The export writes the file through
/// <see cref="CompanyRegisterSet.Format"/> and reads it back through the same reader the measurement
/// and the deletion use.
/// </summary>
public sealed class CompanyRegisterSetTests : IDisposable
{
    private const CompanyRegisterSetKind Forms = CompanyRegisterSetKind.LegalForms21And22;
    private const CompanyRegisterSetKind Estates = CompanyRegisterSetKind.OrgNrBeginningWith1;

    private static readonly string A = Legal(1);
    private static readonly string B = Legal(2);
    private static readonly string C = Legal(3);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jbl-set-tests-" + Guid.NewGuid().ToString("N"));

    public CompanyRegisterSetTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Parse_AcceptsWhatFormatWrites_InAscendingOrder_WhateverOrderFormatWasGiven()
    {
        var text = CompanyRegisterSet.Format([C, A, B]);

        var read = CompanyRegisterSet.Parse(text, size: 3, Forms);

        read.BadLines.ShouldBe(0);
        var set = read.Set.ShouldNotBeNull();
        set.Count.ShouldBe(3);
        set.OrganizationNumbers.ShouldBe([A, B, C]);
    }

    [Fact]
    public void Format_WritesOneNumberPerLine_EachEndedByALineFeed_AndNothingElse()
    {
        CompanyRegisterSet.Format([B, A]).ShouldBe(A + "\n" + B + "\n");
    }

    [Fact]
    public void Format_OfDuplicatedInput_KeepsTheDuplicate_SoParseRefusesIt()
    {
        // Format sorts and does not deduplicate. A selection with a duplicate cannot come from the
        // register, whose key is the organisation number, and the read-back refuses it rather than
        // passing a set whose size is not its line count.
        var text = CompanyRegisterSet.Format([B, A, B]);

        var read = CompanyRegisterSet.Parse(text, size: 3, Forms);

        read.Set.ShouldBeNull();
        read.BadLines.ShouldBe(1);
    }

    public static TheoryData<string, string, int, int> MalformedFiles()
    {
        var arabicIndicDigits = new string('٥', 10);

        return new TheoryData<string, string, int, int>
        {
            { "CRLF line ends", A + "\r\n" + B + "\r\n", 2, 2 },
            { "a byte order mark", "﻿" + A + "\n" + B + "\n", 2, 2 },
            { "no line feed after the last line", A + "\n" + B, 2, 0 },
            { "an empty file", string.Empty, 1, 0 },
            { "a header line", "organization_number\n" + A + "\n" + B + "\n", 3, 2 },
            { "a nine-digit line", A + "\n" + B[..9] + "\n", 2, 1 },
            { "an eleven-digit line", A + "\n" + B + "0\n", 2, 1 },
            { "a non-digit", A + "\n" + B[..9] + "x\n", 2, 1 },
            { "a personnummer-shaped number", PersonnummerShaped(1) + "\n" + A + "\n", 2, 1 },
            { "digits OrganizationNumber.Create refuses", A + "\n" + arabicIndicDigits + "\n", 2, 1 },
            { "descending order", B + "\n" + A + "\n", 2, 1 },
            { "a duplicate", A + "\n" + A + "\n", 2, 1 },
            { "an empty line inside", A + "\n\n" + B + "\n", 3, 1 },
            { "an empty line at the end", A + "\n" + B + "\n\n", 3, 1 },
            { "a space before a number", A + "\n " + B + "\n", 2, 1 },
            { "a line of the other kind", BeginningWith1(1) + "\n" + A + "\n", 2, 1 },
            { "a size of one more than the lines", A + "\n" + B + "\n", 3, 0 },
            { "a size of one fewer than the lines", A + "\n" + B + "\n", 1, 0 },
            { "a size of zero", A + "\n", 0, 0 },
            { "a negative size", A + "\n", -1, 0 },
        };
    }

    [Theory]
    [MemberData(nameof(MalformedFiles))]
    public void Parse_RefusesTheWholeFile_WithACountOfItsBadLines(
        string deviation, string content, int size, int expectedBadLines)
    {
        var read = CompanyRegisterSet.Parse(content, size, Forms);

        read.Set.ShouldBeNull(deviation);
        read.BadLines.ShouldBe(expectedBadLines, deviation);
    }

    [Fact]
    public void Parse_OfTheEstatesKind_AcceptsNumbersThatBeginWith1()
    {
        string[] numbers = [BeginningWith1(3), BeginningWith1(1), BeginningWith1(2)];

        var read = CompanyRegisterSet.Parse(CompanyRegisterSet.Format(numbers), size: 3, Estates);

        read.Set.ShouldNotBeNull().OrganizationNumbers.ShouldBe([.. numbers.Order(StringComparer.Ordinal)]);
    }

    // A file is of exactly one kind: given as the other kind, every line of it is a bad line.
    [Fact]
    public void Parse_RefusesAFile_GivenAsTheOtherKind()
    {
        var forms = CompanyRegisterSet.Format([A, B, C]);
        var estates = CompanyRegisterSet.Format([BeginningWith1(1), BeginningWith1(2)]);

        CompanyRegisterSet.Parse(forms, size: 3, Forms).Set.ShouldNotBeNull();
        CompanyRegisterSet.Parse(estates, size: 2, Estates).Set.ShouldNotBeNull();

        var formsAsEstates = CompanyRegisterSet.Parse(forms, size: 3, Estates);
        formsAsEstates.Set.ShouldBeNull();
        formsAsEstates.BadLines.ShouldBe(3);

        var estatesAsForms = CompanyRegisterSet.Parse(estates, size: 2, Forms);
        estatesAsForms.Set.ShouldBeNull();
        estatesAsForms.BadLines.ShouldBe(2);
    }

    [Fact]
    public void Parse_OfTheEstatesKind_RefusesAPersonnummerShapedNumber_ThatBeginsWith1()
    {
        var content = CompanyRegisterSet.Format([PersonnummerShapedBeginningWith1(1), BeginningWith1(1)]);

        var read = CompanyRegisterSet.Parse(content, size: 2, Estates);

        read.Set.ShouldBeNull();
        read.BadLines.ShouldBe(1);
    }

    // The kind alone decides the ground the deletion's audit row states.
    [Fact]
    public void EachKind_StatesItsOwnGround()
    {
        Forms.Ground().ShouldBe(CompanyRegisterRowsDeleted.GroundLegalForms21And22);
        Estates.Ground().ShouldBe(CompanyRegisterRowsDeleted.GroundOrgNrBeginningWith1);
        CompanyRegisterSetKindRules.EstateGroupNumber.ShouldBe('1');
    }

    [Fact]
    public void ToString_NamesTheCount_AndNoOrganizationNumber()
    {
        var set = CompanyRegisterSet.Parse(CompanyRegisterSet.Format([A, B, C]), size: 3, Forms).Set.ShouldNotBeNull();

        var rendered = set.ToString();

        rendered.ShouldContain("3");
        rendered.ShouldNotContain(A);
        rendered.ShouldNotContain(B);
        rendered.ShouldNotContain(C);
    }

    // The read is what a caller would put in a log line or an exception message if anything did.
    [Fact]
    public void TheRead_PrintsNoLineOfTheFile_WhetherAcceptedOrRefused()
    {
        var accepted = CompanyRegisterSet.Parse(CompanyRegisterSet.Format([A, B]), size: 2, Forms);
        var refused = CompanyRegisterSet.Parse(B + "\n" + A + "\n", size: 2, Forms);

        accepted.Set.ShouldNotBeNull();
        refused.Set.ShouldBeNull();
        foreach (var rendered in new[] { accepted.ToString(), refused.ToString() })
        {
            rendered.ShouldNotContain(A);
            rendered.ShouldNotContain(B);
        }
    }

    [Fact]
    public void Read_AcceptsTheFileAsTheExportWritesIt()
    {
        var path = Write("set", CompanyRegisterSet.FileEncoding.GetBytes(CompanyRegisterSet.Format([B, C, A])));

        var read = CompanyRegisterSet.Read(path, size: 3, Forms);

        read.Set.ShouldNotBeNull().OrganizationNumbers.ShouldBe([A, B, C]);
    }

    [Fact]
    public void FileEncoding_WritesNoByteOrderMark()
    {
        CompanyRegisterSet.FileEncoding.GetPreamble().ShouldBeEmpty();
    }

    // The format is UTF-8 without a byte order mark (the type's docblock, K3). A copy that gained one on
    // its way between the two machines, or was re-saved in another encoding, is not the file the export
    // wrote. utf-16 is what Windows PowerShell 5.1's `>` writes.
    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    public void Read_RefusesAFileThatBeginsWithAByteOrderMark(string encodingName)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        var text = CompanyRegisterSet.Format([A, B]);
        var path = Write("bom-" + encodingName, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);

        var read = CompanyRegisterSet.Read(path, size: 2, Forms);

        read.Set.ShouldBeNull();
    }

    [Fact]
    public void Read_RefusesAFileLargerThanTheLimit_ThatParseWouldAccept()
    {
        // Every line is a valid, ascending number and the size is the line count, so the only thing
        // wrong with the file is its length.
        var lines = (int)(CompanyRegisterSet.MaxFileBytes / 11) + 1;
        var text = CompanyRegisterSet.Format(Legal(first: 200_000, count: lines));
        var bytes = CompanyRegisterSet.FileEncoding.GetBytes(text);
        bytes.LongLength.ShouldBeGreaterThan(CompanyRegisterSet.MaxFileBytes);
        CompanyRegisterSet.Parse(text, lines, Forms).Set.ShouldNotBeNull();
        var path = Write("large", bytes);

        var read = CompanyRegisterSet.Read(path, lines, Forms);

        read.Set.ShouldBeNull();
        read.BadLines.ShouldBe(0);
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
