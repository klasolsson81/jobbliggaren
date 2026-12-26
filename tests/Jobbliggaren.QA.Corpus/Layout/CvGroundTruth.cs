namespace Jobbliggaren.QA.Corpus.Layout;

/// <summary>
/// Validates that a <see cref="CvModel"/>'s markers can actually carry the oracle.
///
/// <para>The whole content-loss measurement is a substring trace: an employer string is looked for
/// in the extracted bytes, then inside the parsed artifact, then inside the promoted CV's
/// experience span. Every step of that is meaningless if a marker is ambiguous — if "Sigma IT"
/// were also a substring of a project line, a marker that was genuinely dropped would still be
/// FOUND and the row would report survival. So an ambiguous marker is a hard INSTRUMENT failure,
/// not a finding: the corpus refuses to report rather than reporting a number it cannot stand
/// behind.</para>
/// </summary>
public static class CvGroundTruth
{
    /// <summary>Returns one message per violation; empty means the model can carry the oracle.</summary>
    public static IReadOnlyList<string> Validate(CvModel m)
    {
        ArgumentNullException.ThrowIfNull(m);

        var problems = new List<string>();
        var markers = m.EmploymentMarkers.Concat(m.EducationMarkers).ToList();

        if (markers.Distinct(StringComparer.Ordinal).Count() != markers.Count)
            problems.Add("two markers are identical, so a trace cannot tell them apart");

        // No marker may be a substring of another: "Sigma" inside "Sigma IT" would make a lost
        // marker read as present.
        foreach (var a in markers)
        {
            foreach (var b in markers)
            {
                if (!ReferenceEquals(a, b) && a != b && b.Contains(a, StringComparison.Ordinal))
                    problems.Add($"marker '{a}' is a substring of marker '{b}'");
            }
        }

        // A marker inside a heading, a profile line or a project line would survive the trace
        // even when its own entry was dropped, because those texts land in other fields.
        var otherText = new List<string>(m.ProfileLines)
        {
            m.Headings.Profile, m.Headings.Experience, m.Headings.Education,
            m.Headings.Skills, m.Headings.Languages, m.Headings.KnownProjects,
            m.Headings.UnknownProjects, m.PersonName, m.Email, m.Phone, m.City,
        };
        otherText.AddRange(m.ProjectLines);
        otherText.AddRange(m.Skills);
        otherText.AddRange(m.Languages);
        otherText.AddRange(m.Employments.Select(e => e.Role));
        otherText.AddRange(m.Employments.Select(e => e.Bullet));
        otherText.AddRange(m.Employments.Select(e => e.Period));
        otherText.AddRange(m.Educations.Select(e => e.Degree));
        otherText.AddRange(m.Educations.Select(e => e.Period));
        otherText.AddRange(m.Educations.Select(e => e.Detail).OfType<string>());
        otherText.AddRange(m.Links);

        // #1060 D3(β-3): an UnattributedBlock carries no marker of its own — it has no employer,
        // which is the whole point of it — but its text is rendered under the experience heading
        // and therefore lands in the same document every marker is traced through. It is folded
        // in here rather than exempted, because the failure it would otherwise enable is the one
        // this class exists to refuse: an employer that was genuinely dropped could be found
        // inside a freelance role line or bullet and read as present.
        otherText.AddRange(m.UnattributedExperience.Select(e => e.Role));
        otherText.AddRange(m.UnattributedExperience.Select(e => e.Bullet));
        otherText.AddRange(m.UnattributedExperience.Select(e => e.Period));

        // #2347: an intro paragraph and an undated role-only block carry no marker either, and
        // they are folded in for the same reason.
        otherText.AddRange(m.ExperienceIntro.SelectMany(i => i.Lines));
        otherText.AddRange(m.UndatedRoleOnlyExperience.Select(e => e.Role));
        otherText.AddRange(m.UndatedRoleOnlyExperience.Select(e => e.Description));

        foreach (var marker in markers)
        {
            foreach (var text in otherText)
            {
                if (text.Contains(marker, StringComparison.Ordinal))
                    problems.Add($"marker '{marker}' also occurs in non-entry text '{Trim(text)}'");
            }
        }

        // #2357: the §2b axis traces a block with no employer by its ROLE, so a role key carries the
        // same oracle duty a marker does. Two equal keys could not be told apart, and a key inside any
        // other authored text (another block's role, a bullet, a heading) would let a block that was
        // dropped read as held — or read as its own field off an employment's equal role.
        var roleKeys = m.UnattributedExperience.Select(u => u.Role)
            .Concat(m.UndatedRoleOnlyExperience.Select(r => r.Role))
            .Concat(m.Educations.Select(e => e.Detail).OfType<string>())
            .Concat(m.Links)
            .ToList();

        if (roleKeys.Distinct(StringComparer.Ordinal).Count() != roleKeys.Count)
            problems.Add("two role keys are identical, so §2b cannot tell the blocks apart");

        // Built field by field rather than by removing the keys from otherText: a value-based removal
        // would also drop an employment role EQUAL to a key, which is the collision this must see.
        var textOutsideTheRoleKeys = new List<string>(m.ProfileLines)
        {
            m.Headings.Profile, m.Headings.Experience, m.Headings.Education,
            m.Headings.Skills, m.Headings.Languages, m.Headings.KnownProjects,
            m.Headings.UnknownProjects, m.PersonName, m.Email, m.Phone, m.City,
        };
        textOutsideTheRoleKeys.AddRange(m.ProjectLines);
        textOutsideTheRoleKeys.AddRange(m.Skills);
        textOutsideTheRoleKeys.AddRange(m.Languages);
        textOutsideTheRoleKeys.AddRange(markers);
        textOutsideTheRoleKeys.AddRange(m.Employments.SelectMany(e => new[] { e.Role, e.Bullet, e.Period }));
        textOutsideTheRoleKeys.AddRange(m.Educations.SelectMany(e => new[] { e.Degree, e.Period }));
        textOutsideTheRoleKeys.AddRange(m.UnattributedExperience.SelectMany(u => new[] { u.Bullet, u.Period }));
        textOutsideTheRoleKeys.AddRange(m.UndatedRoleOnlyExperience.Select(r => r.Description));
        textOutsideTheRoleKeys.AddRange(m.ExperienceIntro.SelectMany(i => i.Lines));
        foreach (var key in roleKeys)
        {
            foreach (var text in textOutsideTheRoleKeys)
            {
                if (text.Contains(key, StringComparison.Ordinal))
                    problems.Add($"role key '{Trim(key)}' also occurs in other authored text '{Trim(text)}'");
            }

            foreach (var other in roleKeys)
            {
                if (!ReferenceEquals(key, other) && key != other && other.Contains(key, StringComparison.Ordinal))
                    problems.Add($"role key '{Trim(key)}' is a substring of role key '{Trim(other)}'");
            }
        }

        // The count-only half of the oracle needs an asymmetric seed: with equal cardinalities a
        // bug that reads the education list while reporting experience scores green.
        if (m.GroundTruthEmployments == m.GroundTruthEducations)
        {
            problems.Add(
                $"employments and educations are both {m.GroundTruthEmployments}; the counts must "
                + "differ or a count-only reading cannot tell which side it measured");
        }

        return problems;
    }

    private static string Trim(string s) => s.Length <= 40 ? s : s[..40] + "…";
}
