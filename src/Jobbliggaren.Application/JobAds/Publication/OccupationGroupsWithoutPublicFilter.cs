namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// #2394 (ADR 0166, trigger 12) — the occupation groups the public catalogue offers no filter for. Their ads can describe
/// the person who is to receive the assistance, health included, and a list of one such group in one kommun would gather
/// them for anyone. The ads stay in the list and on their own pages, as Klas decided for the free text
/// (ADR 0166, Amendment 2026-10-11, which names these three groups and their readings).
/// </summary>
public static class OccupationGroupsWithoutPublicFilter
{
    public static readonly IReadOnlySet<string> ConceptIds = new HashSet<string>(StringComparer.Ordinal)
    {
        "sq3e_WVv_Fjd", // Personliga assistenter
        "XW9L_tA9_WaX", // Elevassistenter
        "BWwk_fYX_S5B", // Behandlingsassistenter och socialpedagoger m.fl.
    };
}
