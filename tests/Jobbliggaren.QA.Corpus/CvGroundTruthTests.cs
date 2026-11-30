using Jobbliggaren.QA.Corpus.Layout;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// The #2347 model concepts are folded into the text every marker is compared against. Without the
/// fold, a marker inside an intro or an undated block would let a dropped employer read as present.
/// </summary>
public sealed class CvGroundTruthTests
{
    [Fact]
    public void CvGroundTruth_IntroCarryingAMarker_ReportsTheMarker()
    {
        var model = CvModel.Swedish with { ExperienceIntro = [new(["Uppdragen nedan gjordes åt Klarna AB."])] };

        CvGroundTruth.Validate(model).ShouldContain(problem => problem.Contains("'Klarna AB'", StringComparison.Ordinal));
    }

    [Fact]
    public void CvGroundTruth_UndatedBlockCarryingAMarker_ReportsTheMarker()
    {
        var model = CvModel.Swedish with
        {
            UndatedRoleOnlyExperience = [new("Frilansande fotograf", "Fotograferade åt Volvo Cars.")],
        };

        CvGroundTruth.Validate(model).ShouldContain(problem => problem.Contains("'Volvo Cars'", StringComparison.Ordinal));
    }

    [Fact]
    public void CvGroundTruth_The2347Models_CanCarryTheOracle()
    {
        CvGroundTruth.Validate(CvModel.SwedishWithExperienceIntro).ShouldBeEmpty();
        CvGroundTruth.Validate(CvModel.SwedishWithUndatedRoleOnlyExperience).ShouldBeEmpty();
    }
}
