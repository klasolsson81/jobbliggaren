import { describe, it, expect, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { ResumeCard } from "./resume-card";
import type { ResumeListItemDto } from "@/lib/types/resumes";

/**
 * CvPreview is mocked so its PROPS can be asserted. Without this the card's wiring is
 * untested: changing `originalUrl` back to the old `/preview` render path compiles and
 * passes every other test in the suite, silently restoring the generated-PDF regression
 * this whole change exists to fix (measured by test-writer on PR #1684). The trigger's
 * own label is asserted from the real component elsewhere.
 */
const cvPreviewProps = vi.fn();
vi.mock("@/components/resumes/cv-preview", () => ({
  CvPreview: (props: Record<string, unknown>) => {
    cvPreviewProps(props);
    return <button type="button">{String(props.triggerAriaLabel ?? "")}</button>;
  },
}));

const baseResume: ResumeListItemDto = {
  id: "resume-1",
  name: "Backend & molnplattform",
  versionCount: 3,
  createdAt: "2026-01-15T08:00:00Z",
  updatedAt: "2026-05-13T08:00:00Z",
  isPrimary: false,
  language: "Sv",
  latestRole: "Backend-utvecklare",
  sectionCount: 4,
  topSkills: ["C#", ".NET", "Azure", "EF Core", "DDD"],
  openFindingCount: null,
  origin: "Import",
  template: "Klar",
};

describe("ResumeCard (F6 P3a v3)", () => {
  it("renderar titel + roll + sektioner + språk + datum", () => {
    render(<ResumeCard resume={baseResume} />);
    expect(
      screen.getByRole("heading", { name: "Backend & molnplattform" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Backend-utvecklare")).toBeInTheDocument();
    expect(screen.getByText("4 sektioner")).toBeInTheDocument();
    expect(screen.getByText("SV")).toBeInTheDocument();
    expect(screen.getByText(/Uppd\./)).toBeInTheDocument();
  });

  it("singular 'sektion' vid sectionCount=1", () => {
    render(
      <ResumeCard resume={{ ...baseResume, sectionCount: 1 }} />,
    );
    expect(screen.getByText("1 sektion")).toBeInTheDocument();
  });

  it("shows no count when it is 0: every section may be saved as free text, which it leaves out", () => {
    const { container } = render(
      <ResumeCard resume={{ ...baseResume, sectionCount: 0, latestRole: null, topSkills: [] }} />,
    );
    expect(screen.queryByText(/sektion/)).not.toBeInTheDocument();
    expect(container.querySelector(".jp-cv__meta")).toHaveTextContent(/^SVUppd\./);
  });

  it("renderar Standard-pill när isPrimary=true", () => {
    render(<ResumeCard resume={{ ...baseResume, isPrimary: true }} />);
    expect(screen.getByText("Standard")).toBeInTheDocument();
  });

  it("renderar INTE Standard-pill när isPrimary=false", () => {
    render(<ResumeCard resume={baseResume} />);
    expect(screen.queryByText("Standard")).not.toBeInTheDocument();
  });

  it("renderar EN-språkkod när language=En", () => {
    render(<ResumeCard resume={{ ...baseResume, language: "En" }} />);
    expect(screen.getByText("EN")).toBeInTheDocument();
    expect(screen.queryByText("SV")).not.toBeInTheDocument();
  });

  it("renderar alla topSkills som chips (max 5)", () => {
    const { container } = render(<ResumeCard resume={baseResume} />);
    const chips = container.querySelectorAll(".jp-skill-chip");
    expect(chips).toHaveLength(5);
    for (const skill of baseResume.topSkills) {
      expect(screen.getByText(skill)).toBeInTheDocument();
    }
  });

  it("renderar INGA skill-chips när topSkills är tom", () => {
    const { container } = render(
      <ResumeCard resume={{ ...baseResume, topSkills: [] }} />,
    );
    expect(container.querySelector(".jp-skill-chip")).toBeNull();
  });

  it("omitar role-rad när latestRole är null", () => {
    render(<ResumeCard resume={{ ...baseResume, latestRole: null }} />);
    expect(screen.queryByText("Backend-utvecklare")).not.toBeInTheDocument();
  });

  // #1373 inverterar den tidigare pinnen ("Redigera-länk pekar mot /cv/[id]"). Assertionen
  // är på HREF:en och inte på etiketten "Redigera": nyckeln `card.edit` ligger kvar inert i
  // trädet, så en etikett-baserad negation hade kunnat bli grön av att texten byttes medan
  // länken stod kvar. Det är målet som är pausat, inte ordet.
  it("renderar INGEN länk till redigeringsvyn /cv/[id] (pausad, #1373)", () => {
    render(<ResumeCard resume={baseResume} />);
    const hrefs = screen
      .getAllByRole("link")
      .map((a) => a.getAttribute("href"));
    expect(hrefs).not.toContain("/cv/resume-1");
    // Positiv motpol: sonden ser faktiskt kortets länkar. Utan den vore testet grönt
    // även om kortet slutat rendera länkar helt.
    expect(hrefs).toContain("/cv/resume-1/granska");
  });

  it("Granska är actions-radens primära kontroll och pekar mot granskningen", () => {
    render(<ResumeCard resume={baseResume} />);
    const cta = screen.getByRole("link", { name: /Granska CV/ });
    expect(cta).toHaveAttribute("href", "/cv/resume-1/granska");
    // Prominensen bärs av klassen, inte av ordningen i DOM:en — den destruktiva
    // kontrollen får aldrig vara radens mest framträdande element (CTO-bind #1373).
    // Nivån är `--emphasis` och INTE `--primary`: kortet renderas en gång per CV,
    // så en solid fyllning här ger N primärer i samma grid, vilket DESIGN.md §6
    // förbjuder uttryckligen (CTO-bind #788). Båda leden pinnas — utan negationen
    // hade en återgång till solid fyllning passerat.
    expect(cta.className).toContain("jp-btn--emphasis");
    expect(cta.className).not.toContain("jp-btn--primary");
  });

  // Kontrollerna upprepas en gång per CV på /cv, så ett tillgängligt namn utan
  // objektet lämnar N identiska poster i en skärmläsares knapp-rotor.
  it("ger varje kontroll ett objekt-specifikt tillgängligt namn", () => {
    render(<ResumeCard resume={baseResume} />);
    const cv = "Backend & molnplattform";
    expect(
      screen.getByRole("link", { name: `Granska CV: ${cv}` }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: `Öppna CV-filen: ${cv}` }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: `Byt namn på ${cv}` }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: `Radera CV: ${cv}` }),
    ).toBeInTheDocument();
  });

  it("nedladdnings-triggern får ORIGINALFILENS väg, aldrig render-vägen", () => {
    cvPreviewProps.mockClear();
    render(<ResumeCard resume={baseResume} />);

    expect(cvPreviewProps).toHaveBeenCalledTimes(1);
    const props = cvPreviewProps.mock.calls[0]![0] as Record<string, unknown>;
    // Klas-direktiv 2026-09-06: kortet ska ge användaren HENNES EGEN fil. `/preview` är
    // vår genererade rendering och är precis det som skulle bort.
    expect(props.originalUrl).toBe(`/api/cv/${baseResume.id}/original`);
    expect(String(props.originalUrl)).not.toContain("/preview");
    expect(props.atsTextUrl).toBe(`/api/cv/${baseResume.id}/ats-text`);
    // Namnet gör den hämtade filen identifierbar i nedladdningsmappen.
    expect(props.fileName).toBe(baseResume.name);
  });

  // #1373: dessa två pinnar är rättighetsgarantier, inte layout. Grunden bor i den
  // grindade routens doc-kommentar (`app/(app)/cv/[id]/page.tsx`).
  it("bär raderingskontrollen — den finkorniga Art. 17/7(3)-vägen överlever grinden", () => {
    render(<ResumeCard resume={baseResume} />);
    expect(
      screen.getByRole("button", { name: /Radera CV/ }),
    ).toBeInTheDocument();
  });

  it("bär namnbyteskontrollen (Klas-beslut 2026-08-17: namnet är etikett, inte innehåll)", () => {
    render(<ResumeCard resume={baseResume} />);
    expect(
      screen.getByRole("button", { name: /Byt namn/ }),
    ).toBeInTheDocument();
  });
});

// Fas 4b PR-8 (CTO-bind Q1) — granskningsstatus-badge ur den DEK-fria finding-
// ledgern. §5-ärlighet: "0" får ALDRIG betyda "inte granskad".
describe("ResumeCard — granskningsstatus-badge (§5-ärlighet)", () => {
  it("openFindingCount null → 'Granska', och VARKEN 'Inga åtgärder' ELLER '0 att åtgärda' (honesty pin)", () => {
    render(<ResumeCard resume={{ ...baseResume, openFindingCount: null }} />);
    expect(screen.getByText("Granska")).toBeInTheDocument();
    // Det centrala §5-pinnet: en icke-granskad status renderar aldrig en noll-signal.
    expect(screen.queryByText("Inga åtgärder")).not.toBeInTheDocument();
    expect(screen.queryByText("0 att åtgärda")).not.toBeInTheDocument();
    expect(screen.queryByText(/att åtgärda/)).not.toBeInTheDocument();
  });

  it("openFindingCount 0 → 'Inga åtgärder' (granskad-och-ren), inte 'Granska'", () => {
    render(<ResumeCard resume={{ ...baseResume, openFindingCount: 0 }} />);
    expect(screen.getByText("Inga åtgärder")).toBeInTheDocument();
    expect(screen.queryByText("Granska")).not.toBeInTheDocument();
    expect(screen.queryByText(/att åtgärda/)).not.toBeInTheDocument();
  });

  it("openFindingCount 3 → '3 att åtgärda', inte 'Granska'/'Inga åtgärder'", () => {
    render(<ResumeCard resume={{ ...baseResume, openFindingCount: 3 }} />);
    expect(screen.getByText("3 att åtgärda")).toBeInTheDocument();
    expect(screen.queryByText("Granska")).not.toBeInTheDocument();
    expect(screen.queryByText("Inga åtgärder")).not.toBeInTheDocument();
  });
});

// Ursprungs-badge (ADR 0096): Import → "Importerad", Template → "Skapad" + mallnamn,
// Legacy → ingen badge.
describe("ResumeCard — ursprungs-badge", () => {
  it("origin Import → 'Importerad'-badge, ingen 'Skapad'", () => {
    render(<ResumeCard resume={{ ...baseResume, origin: "Import" }} />);
    expect(screen.getByText("Importerad")).toBeInTheDocument();
    expect(screen.queryByText("Skapad")).not.toBeInTheDocument();
    // Mall-metaraden visas bara för Template-ursprung.
    expect(screen.queryByText(/^Mall:/)).not.toBeInTheDocument();
  });

  it("origin Template → 'Skapad'-badge + 'Mall: Klar' (templateName-map)", () => {
    render(
      <ResumeCard
        resume={{ ...baseResume, origin: "Template", template: "Klar" }}
      />,
    );
    expect(screen.getByText("Skapad")).toBeInTheDocument();
    expect(screen.getByText("Mall: Klar")).toBeInTheDocument();
    expect(screen.queryByText("Importerad")).not.toBeInTheDocument();
  });

  it("origin Template med MorkPanel → 'Mall: Mörk panel' (templateName-map)", () => {
    render(
      <ResumeCard
        resume={{ ...baseResume, origin: "Template", template: "MorkPanel" }}
      />,
    );
    expect(screen.getByText("Mall: Mörk panel")).toBeInTheDocument();
  });

  it("origin Legacy → ingen ursprungs-badge (varken 'Importerad' eller 'Skapad')", () => {
    render(<ResumeCard resume={{ ...baseResume, origin: "Legacy" }} />);
    expect(screen.queryByText("Importerad")).not.toBeInTheDocument();
    expect(screen.queryByText("Skapad")).not.toBeInTheDocument();
    expect(screen.queryByText(/^Mall:/)).not.toBeInTheDocument();
  });
});
