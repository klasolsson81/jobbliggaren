namespace Jobbliggaren.Application.Common.Abstractions;

/// <summary>
/// EN Toppmatch i ett mejl. ENBART icke-PII, namngivna fält: annonsens interna id (ett mejl om en enda
/// matchning länkar <c>/jobb/{id}</c>, #2094 — id:t pekar på samma publika annons som titel och företag
/// redan namnger) + jobbtitel + företagsnamn (publika annons-fält) + grad-LABEL (svensk namngiven
/// kategori, "Toppmatch" — ALDRIG en siffra/procent; Goodhart, ADR 0071/0080).
/// Inget CV-innehåll, inga concept-ids, ingen mottagar-adress.
/// </summary>
public sealed record MatchNotificationItem(
    Guid JobAdId,
    string JobTitle,
    string CompanyName,
    string GradeLabel);

/// <summary>
/// The content of a Toppmatch mail (ADR 0080, ADR 0161): one or more Top matches, all of them listed. Strong and
/// Good matches are a section of <see cref="PeriodicReportEmail"/> (ADR 0211).
/// <para>
/// <b>Icke-PII per konstruktion:</b> <see cref="IEmailSender.SendMatchNotificationEmailAsync"/>
/// tar mottagar-adressen som ett SEPARAT argument — denna typ bär den ALDRIG (eller annan PII).
/// Inställningslänken byggs template-side ur <c>EmailOptions.BaseUrl</c>.
/// </para>
/// </summary>
public sealed record MatchNotificationEmail(IReadOnlyList<MatchNotificationItem> Items);
