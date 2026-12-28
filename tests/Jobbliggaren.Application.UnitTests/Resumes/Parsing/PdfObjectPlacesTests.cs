using System.Text;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using UglyToad.PdfPig.Core;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2556: how large an object of a PDF is, and where it stands, before the library is asked for it.</summary>
public class PdfObjectPlacesTests
{
    private static PdfObjectPlaces Of(string file) => new(Encoding.Latin1.GetBytes(file));

    // It is what was looked at, up to the bar.
    [Theory]
    [InlineData("6 0 obj\n<</A 1>>\n|endobj\n7 0 obj")]
    [InlineData("6 0 obj\n<</Length 3>>\n|stream\nabc\nendstream\nendobj")]
    [InlineData("6 0 obj[(stream)(endobj)(a\\)endobj)((endobj))0 0]|endobj")]
    [InlineData("6 0 obj<</T(stream)/K[0 0]>>|endobj")]
    [InlineData("6 0 obj[stream endobj 0 0]\n|endobj")]
    [InlineData("6 0 obj<</endobj 1/stream 2>>\n|endobj")]
    [InlineData("6 0 obj % endobj\n1\n|endobj")]
    [InlineData("6 0 obj <endobj> 1\n|endobj")]
    [InlineData("6 0 obj [ >> endobj 0 ]\n|endobj")]
    [InlineData("6 0 obj 1endobj 2 |endobj")]
    [InlineData("6 0 obj (never ends endobj|")]
    [InlineData("6 0 obj 1 2 3|")]
    public void TheSizeOfAnObject_GoesToTheWordThatEndsIt(string file) =>
        Of(file.Replace("|", string.Empty, StringComparison.Ordinal)).Size(0, limit: 1000)
            .ShouldBe(file.IndexOf('|', StringComparison.Ordinal));

    [Fact]
    public void AnObjectLargerThanTheLimit_IsOneMore() =>
        Of("6 0 obj [" + new string('0', 5000) + "] endobj").Size(0, limit: 1000).ShouldBe(1001);

    [Theory]
    [InlineData("x 6 0 obj 1 endobj", 6, "Once", 2)]
    [InlineData("6\r\n0  obj<<>>endobj 16 0 obj", 6, "Once", 0)]
    [InlineData("6 0 obj 1 endobj 6 0 obj 2 endobj", 6, "Unclear", 0)]
    [InlineData("16 0 obj 1 endobj 6 1 obj 2 endobj 6 0 object", 6, "Once", 35)]
    [InlineData("16 0 obj 1 endobj 6 1 obj 2 endobj", 6, "Nowhere", 0)]
    [InlineData("endobj 60 obj obj", 6, "Nowhere", 0)]
    public void AnObject_IsFoundWhereItsNumberStands(string file, int number, string found, int place)
    {
        Of(file).Find(new IndirectReference(number, 0), out var at).ToString().ShouldBe(found);
        at.ShouldBe(place);
    }

    [Theory]
    [InlineData("6 0 obj 1", 0, true)]
    [InlineData("\n6 0 obj 1", 0, true)]
    [InlineData("16 0 obj 1", 0, false)]
    [InlineData("16 0 obj 1", 99, false)]
    [InlineData("6 0 R 6 0 obj 1", 0, false)]
    public void AnObject_StandsWhereTheTableSays_OrNot(string file, int place, bool stands) =>
        Of(file).StandsAt(new IndirectReference(6, 0), place).ShouldBe(stands);

    [Theory]
    [InlineData("|6 0 obj 1")]
    [InlineData("6|0 obj 1")]
    [InlineData("6 0|obj 1")]
    public void AnObjectBehindMoreBlanksThanAreSkipped_DoesNotStandThere(string file)
    {
        bool StandsBehind(int blanks) =>
            Of(file.Replace("|", new string(' ', blanks), StringComparison.Ordinal)).StandsAt(new IndirectReference(6, 0), 0);

        StandsBehind(PdfObjectPlaces.MaxBlanks).ShouldBeTrue();
        StandsBehind(PdfObjectPlaces.MaxBlanks + 1).ShouldBeFalse();
    }
}
