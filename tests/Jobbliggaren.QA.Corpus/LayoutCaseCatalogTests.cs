using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.QA.Corpus.Layout;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// Checks the layout catalogue's own declarations. These are instrument health, not product verdicts,
/// so they do not breach the corpus's observe-only rule.
/// </summary>
public sealed class LayoutCaseCatalogTests
{
    // The contamination sweep and pin P7 measure against the declared heading. A declaration naming
    // a heading the arm's model cannot render makes both read a heading the document never held.
    [Fact]
    public void LayoutCaseCatalog_DeclaredProjectHeading_IsOneOfItsModelsTwoProjectHeadings()
    {
        var offenders = LayoutCaseCatalog.All
            .Where(c => c.ProjectHeadingRendered is { } heading
                && heading != c.Model.Headings.UnknownProjects
                && heading != c.Model.Headings.KnownProjects)
            .Select(c => c.Id)
            .ToList();

        offenders.ShouldBeEmpty(
            "these arms declare a project heading their own model does not carry: " + string.Join(", ", offenders));
    }

    // #2556: every arm is text a reader reaches, so none may lose its stored original. No arm holds a picture: those are
    // in PdfUnreadPagesTests and DocxUnreadContentTests.
    [Fact]
    public void LayoutCaseCatalog_EveryArm_IsReadWhole()
    {
        var partlyRead = LayoutCaseCatalog.All
            .Where(arm =>
            {
                var result = PdfPigOpenXmlCvTextExtractor.Extract(
                    arm.Render(arm.Model),
                    arm.ContentType == "application/pdf" ? CvFileKind.Pdf : CvFileKind.Docx,
                    TestContext.Current.CancellationToken);
                return result.Status != CvExtractionStatus.Extracted || result.Unread.Any;
            })
            .Select(arm => arm.Id)
            .ToList();

        partlyRead.ShouldBeEmpty(string.Join(", ", partlyRead));
    }
}
