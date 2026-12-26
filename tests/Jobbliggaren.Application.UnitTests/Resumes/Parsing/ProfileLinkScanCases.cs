namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2356: links with the published test number 811218-9876, for the reader and the write guard alike.</summary>
public static class ProfileLinkScanCases
{
    public static TheoryData<string> WithAPersonnummer() =>
    [
        "LinkedIn: testa-811218-9876",
        "LinkedIn: testa-1981-12-18-9876",
        "LinkedIn: testa_1981_12_18_9876",
        "LinkedIn: testa-2-1981-12-18-9876",
        "LinkedIn: testa-1981-12-18-9876-2",
        "https://example.com/811218%2D9876",
        "https://example.com/811218%252D9876",
        "https://example.com/811218%25252D9876",
        "https://example.com/811218/9876",
        "https://example.com/811218_9876",
        "https://example.com/?id=811218+9876",
        "https://example.com/1981/12/18/9876",
        "https://example.com/1981.12.18.9876",
        "https://example.com/1981+12+18+9876",
        "https://example.com/1981%2012%2018%209876",
        "https://example.com/1981\u201112\u201118\u20119876",
        "https://example.com/1981\u201312\u201318\u20139876",
        "https://example.com/070-1981-12-18-9876",
        "https://example.com/8112%31%38-9876",
        "https://example.com/811218%E2%80%8B-9876",
        "https://example.com/811278-9873",
        "https://example.com/\uFF18\uFF11\uFF11\uFF12\uFF11\uFF18-\uFF19\uFF18\uFF17\uFF16", // full-width digits
    ];
}
