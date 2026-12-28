using Jobbliggaren.Application.Resumes.Commands.ImportResume;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Queries;

internal static class ResumeMappingExtensions
{
    public static ResumeContentDto ToDto(this ResumeContent c) => new(
        new PersonalInfoDto(
            c.PersonalInfo.FullName,
            c.PersonalInfo.Email,
            c.PersonalInfo.Phone,
            c.PersonalInfo.Location,
            c.PersonalInfo.Links),
        c.Experiences
            .Select(e => new ExperienceDto(
                e.Company, e.Role, e.StartDate, e.EndDate, e.Description, e.RawPeriod))
            .ToList(),
        c.Educations
            .Select(e => new EducationDto(
                e.Institution, e.Degree, e.StartDate, e.EndDate, e.RawPeriod, e.Description))
            .ToList(),
        c.Skills
            .Select(s => new SkillDto(s.Name, s.YearsExperience))
            .ToList(),
        c.Summary,
        // Fas 4b AppCopy superset (ADR 0095). Proficiency projects the SmartEnum Name token.
        c.Languages
            .Select(l => new SpokenLanguageDto(l.Name, l.Proficiency.Name))
            .ToList(),
        c.SkillGroups
            .Select(g => new SkillGroupDto(g.Name, g.Members.ToList()))
            .ToList(),
        c.Sections
            .Select(s => new ResumeSectionDto(
                s.Heading,
                s.Entries.Select(e => new SectionEntryDto(e.Title, e.Lines.ToList())).ToList()))
            .ToList(),
        // #1060: the imported preamble reaches the promoted CV's review surface on this
        // transport — the same content query the staging arm uses for the same string.
        c.Preamble);

    public static ResumeVersionDto ToDto(this ResumeVersion v) => new(
        v.Id.Value,
        v.Kind.Name,
        v.Content.ToDto(),
        v.CreatedAt,
        v.UpdatedAt);

    public static CvTemplateOptionsDto ToDto(this CvTemplateOptions o) => new(
        o.Template.Name,
        o.AccentColor.Name,
        o.FontPair.Name,
        o.Density.Name,
        o.PhotoEnabled,
        o.PhotoShape.Name,
        o.EffectiveAtsSafe);

    public static ResumeDetailDto ToDetailDto(this Resume r, UnreadParts unread, bool importedFromPdf) => new(
        r.Id.Value,
        r.Name,
        r.CreatedAt,
        r.UpdatedAt,
        r.Versions
            .Where(v => v.DeletedAt is null)
            .Select(v => v.ToDto())
            .ToList(),
        r.TemplateOptions.ToDto(),
        r.Language.Name,
        UnreadPartsDto.From(unread),
        importedFromPdf);
}
