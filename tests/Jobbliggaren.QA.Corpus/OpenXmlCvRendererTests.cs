using Jobbliggaren.QA.Corpus.Layout;
using Jobbliggaren.QA.Corpus.Layout.Generation;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// A renderer whose name claims a model variable refuses a model that lacks it, because its grid
/// coordinate equals the control's and the moved variable lives only in the model.
/// </summary>
public sealed class OpenXmlCvRendererTests
{
    [Fact]
    public void OpenXmlCvRenderer_IntroRendererOnAModelWithoutAnIntro_Throws() =>
        Should.Throw<InvalidOperationException>(() => OpenXmlCvRenderer.RoleFirstWithBlanksAndExperienceIntro(CvModel.Swedish));

    [Fact]
    public void OpenXmlCvRenderer_UndatedRendererOnAModelWithoutTheBlock_Throws() =>
        Should.Throw<InvalidOperationException>(() => OpenXmlCvRenderer.RoleFirstWithBlanksAndUndatedRoleOnlyBlock(CvModel.Swedish));
}
