using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.Resumes;

/// <summary>
/// How much text one CV may hold (#2538). Everything that reads, stores or lays out a CV costs in
/// proportion to its characters and its lines, so both are bounded, for the text of an uploaded file
/// and for the content of a saved CV. The largest real CV is far below: no saved one held more than
/// 26 000 characters when the bounds were set.
/// </summary>
public readonly record struct CvSize(int Characters, int Lines)
{
    /// <summary>The most characters one CV may hold, more than fifty full pages.</summary>
    public const int MaxCharacters = 200_000;

    /// <summary>
    /// The most lines one CV may hold. A field, an entry's line and a line break inside a text each
    /// count as one.
    /// </summary>
    public const int MaxLines = 10_000;

    /// <summary>The size of the text of an uploaded file.</summary>
    public static CvSize Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return default(CvSize).With(text);
    }

    /// <summary>The size of everything the content holds.</summary>
    public static CvSize Of(ResumeContent content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var person = content.PersonalInfo;
        var size = default(CvSize)
            .With(person.FullName).With(person.Email).With(person.Phone).With(person.Location)
            .With(content.Summary).With(content.Preamble);

        foreach (var link in person.Links)
            size = size.With(link);

        foreach (var experience in content.Experiences)
            size = size.With(experience.Company).With(experience.Role)
                .With(experience.Description).With(experience.RawPeriod);

        foreach (var education in content.Educations)
            size = size.With(education.Institution).With(education.Degree)
                .With(education.RawPeriod).With(education.Description);

        foreach (var skill in content.Skills)
            size = size.With(skill.Name);

        foreach (var language in content.Languages)
            size = size.With(language.Name);

        foreach (var group in content.SkillGroups)
        {
            size = size.With(group.Name);
            foreach (var member in group.Members)
                size = size.With(member);
        }

        foreach (var section in content.Sections)
        {
            size = size.With(section.Heading);
            foreach (var entry in section.Entries)
            {
                size = size.With(entry.Title);
                foreach (var line in entry.Lines)
                    size = size.With(line ?? string.Empty);
            }
        }

        return size;
    }

    /// <summary>Whether a CV of this size is accepted.</summary>
    public Result Validate() =>
        Characters <= MaxCharacters && Lines <= MaxLines
            ? Result.Success()
            : Result.Failure(DomainError.Validation(
                "Resume.TooLong", "CV:t är för långt. Det får ha högst 200 000 tecken och 10 000 rader."));

    // An absent field takes no room. The sum cannot overflow: a request body and an extracted text are
    // both bounded in megabytes.
    private CvSize With(string? text) =>
        text is null ? this : new CvSize(Characters + text.Length, Lines + 1 + LineBreaks(text));

    private static int LineBreaks(string text)
    {
        var breaks = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '\n' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029'
                || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')))
                breaks++;
        }

        return breaks;
    }
}
