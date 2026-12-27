import { describe, it, expect, vi, beforeEach } from "vitest";
import { useState } from "react";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { TaxonomyOccupationField } from "@/lib/dto/taxonomy";
import type { CvSuggestResult } from "@/lib/actions/match-preferences";
import type { UploadOutcome } from "@/components/resumes/cv-upload-form";
import type { OccupationSearchResolver } from "@/lib/occupation-search/resolve-occupation-search";
import {
  EL_GROUP,
  IT_GROUP,
  answer,
  groupRow,
  projektledareRow,
  ruleAnswer,
} from "@/test/fixtures/occupation-search";

const { cvSuggestMock, parsedSuggestMock } = vi.hoisted(() => ({
  cvSuggestMock: vi.fn(),
  parsedSuggestMock: vi.fn(),
}));
vi.mock("@/lib/actions/match-preferences", () => ({
  suggestOccupationsFromCvAction: cvSuggestMock,
  suggestOccupationsFromParsedResumeAction: parsedSuggestMock,
}));
// #2198: the search's client read, so no test reaches a network.
const { resolveSearchMock } = vi.hoisted(() => ({
  resolveSearchMock: vi.fn<OccupationSearchResolver>(),
}));
vi.mock("@/lib/occupation-search/resolve-occupation-search", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/occupation-search/resolve-occupation-search")>()),
  resolveOccupationSearch: resolveSearchMock,
}));

// Stub CvUploadForm (Spår 4 inline-upload) — the real one uses next/navigation +
// fetch which jsdom lacks. The stub exposes one button per outcome so BOTH arms of
// the inline-upload → suggest flow are testable.
//
// `UploadOutcome` is imported as a TYPE from the production module rather than written
// out structurally. `vi.mock` is not type-checked, so a hand-written union would keep
// this file green while drifting from what production actually emits — and a union
// that only carried `kind: "pending"` is precisely what let the promoted arm go
// untested through the defect this file now guards. Same reasoning, and the same
// remedy, as `match-setup-rail-modal.cv-outcome.test.tsx`.
vi.mock("@/components/resumes/cv-upload-form", () => ({
  CvUploadForm: ({
    onUploaded,
  }: {
    onUploaded?: (outcome: UploadOutcome, fileName?: string) => void;
  }) => (
    <div>
      <button
        type="button"
        onClick={() =>
          onUploaded?.(
            {
              kind: "pending",
              parsedResumeId: "parsed-uploaded",
              blockReason: "ParseNotConfident",
              personnummerCount: 0,
              canStoreOriginal: true,
              unread: { pages: [], hasOtherPart: false },
            },
            "cv.pdf"
          )
        }
      >
        Ladda upp (stub)
      </button>
      <button
        type="button"
        onClick={() =>
          onUploaded?.(
            {
              kind: "promoted",
              resumeId: "resume-1",
              parsedResumeId: "parsed-promoted",
              canStoreOriginal: false,
              unread: { pages: [2], hasOtherPart: false },
            },
            "cv.pdf"
          )
        }
      >
        Ladda upp promoted (stub)
      </button>
    </div>
  ),
}));

import { OccupationSection } from "./occupation-section";

const occupationFields: ReadonlyArray<TaxonomyOccupationField> = [
  {
    conceptId: "field_data",
    label: "Data/IT",
    occupationGroups: [
      { conceptId: "grp_backend", label: "Backendutvecklare" },
      { conceptId: "grp_frontend", label: "Frontendutvecklare" },
    ],
  },
];

/**
 * Mini-host: håller draft-state och speglar hur dialogen/wizarden wirar
 * onToggle/onReplace/onClear så testet kan observera pre-add och chip-borttagning.
 */
function HostHarness(
  props: Partial<React.ComponentProps<typeof OccupationSection>> & {
    initial?: ReadonlyArray<string>;
  }
) {
  const { initial = [], ...rest } = props;
  return <Host initial={initial} rest={rest} />;
}

function Host({
  initial,
  rest,
}: {
  initial: ReadonlyArray<string>;
  rest: Partial<React.ComponentProps<typeof OccupationSection>>;
}) {
  const [selected, setSelected] = useState<ReadonlyArray<string>>(initial);
  return (
    <OccupationSection
      occupationFields={occupationFields}
      selected={selected}
      onToggle={(id) =>
        setSelected((prev) =>
          prev.includes(id) ? prev.filter((v) => v !== id) : [...prev, id]
        )
      }
      onReplace={(next) => setSelected(next)}
      onClear={() => setSelected([])}
      importCvHref="/cv/importera"
      {...rest}
    />
  );
}

beforeEach(() => {
  resolveSearchMock.mockReset();
  resolveSearchMock.mockResolvedValue({ kind: "ok", result: answer([]) });
  cvSuggestMock.mockReset();
  parsedSuggestMock.mockReset();
  cvSuggestMock.mockResolvedValue({ kind: "noCv" } satisfies CvSuggestResult);
  parsedSuggestMock.mockResolvedValue({ kind: "noCv" } satisfies CvSuggestResult);
});

describe("OccupationSection — ingen egen rubrik (#1918)", () => {
  it("renderar ingen rubrik: dialogens eller stegets titel namnger sektionen", () => {
    render(<HostHarness />);
    expect(screen.queryByText("Yrken")).toBeNull();
    expect(screen.queryByRole("heading")).toBeNull();
  });

  it("visar bara Rensa-länken när något är valt", () => {
    render(<HostHarness initial={["grp_backend"]} />);
    expect(screen.getByRole("button", { name: "Rensa" })).toBeInTheDocument();
  });

  it("initialPickerOpen öppnar väljaren utan att flytta fokus dit", () => {
    render(<HostHarness initialPickerOpen />);
    expect(screen.getByRole("button", { name: "Lägg till yrken" })).toHaveAttribute(
      "aria-expanded",
      "true"
    );
    expect(screen.getByLabelText("Sök yrke")).not.toHaveFocus();
  });
});

// #1918 B1 as it reaches the dialogs (senior-cto-advisor 6.8): the chip's ⨯ and "Rensa" remove
// themselves, so focus moves on, whichever key or pointer did it — never to <body>.
describe("OccupationSection — fokus efter borttagning (WCAG 2.4.3)", () => {
  it.each([
    ["Enter", "{Enter}"],
    ["Space", " "],
    ["Delete", "{Delete}"],
  ])("%s på ⨯ flyttar fokus till nästa chips ⨯", async (_key, keys) => {
    const user = userEvent.setup();
    render(<YearsHost initial={["grp_backend", "grp_frontend"]} />);

    screen.getByRole("button", { name: "Ta bort Backendutvecklare" }).focus();
    await user.keyboard(keys);

    expect(screen.getByRole("button", { name: "Ta bort Frontendutvecklare" })).toHaveFocus();
  });

  it("utan nästa chip landar fokus på föregående chips ⨯", async () => {
    const user = userEvent.setup();
    render(<HostHarness initial={["grp_backend", "grp_frontend"]} />);

    screen.getByRole("button", { name: "Ta bort Frontendutvecklare" }).focus();
    await user.keyboard("{Delete}");

    expect(screen.getByRole("button", { name: "Ta bort Backendutvecklare" })).toHaveFocus();
  });

  it("den sista chippen lämnar fokus på 'Lägg till yrken'", async () => {
    const user = userEvent.setup();
    render(<YearsHost initial={["grp_backend"]} />);

    await user.click(screen.getByRole("button", { name: "Ta bort Backendutvecklare" }));

    expect(screen.getByRole("button", { name: "Lägg till yrken" })).toHaveFocus();
  });

  it("Rensa lämnar fokus på 'Lägg till yrken'", async () => {
    const user = userEvent.setup();
    render(<HostHarness initial={["grp_backend", "grp_frontend"]} />);

    await user.click(screen.getByRole("button", { name: "Rensa" }));

    expect(screen.getByRole("button", { name: "Lägg till yrken" })).toHaveFocus();
    expect(document.body).not.toHaveFocus();
  });
});

describe("OccupationSection — yrkestitel-fältet borttaget", () => {
  it("renderar inte längre 'Föreslå utifrån en yrkestitel'-fältet eller dess knapp", () => {
    render(<HostHarness />);
    expect(
      screen.queryByLabelText("Föreslå utifrån en yrkestitel")
    ).toBeNull();
    expect(screen.queryByRole("button", { name: "Föreslå" })).toBeNull();
  });
});

describe("OccupationSection — 'Lägg till yrken'-disclosure", () => {
  it("kaskaden är dold tills CTA:n klickas (inget skrivs ut på en gång)", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);

    // Filterfältet/kaskaden finns inte i DOM:en förrän disclosuren öppnas.
    expect(screen.queryByLabelText("Sök yrke")).toBeNull();
    const cta = screen.getByRole("button", { name: "Lägg till yrken" });
    expect(cta).toHaveAttribute("aria-expanded", "false");

    await user.click(cta);
    expect(cta).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByLabelText("Sök yrke")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Data\/IT/ })).toBeInTheDocument();
  });

  it("välja ett yrke i kaskaden pinnar det som borttagbar chip", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);

    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));
    await user.click(screen.getByRole("button", { name: /Data\/IT/ }));
    await user.click(
      screen.getByRole("checkbox", { name: "Backendutvecklare" })
    );

    expect(
      screen.getByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
  });

  it("ett yrkesområde flyttar fokus till yrkesgruppernas rubrik och rullar fram kolumnen (#2198 design-reviewer Blocker 1)", async () => {
    const scrollIntoView = vi.fn();
    Object.defineProperty(HTMLElement.prototype, "scrollIntoView", { configurable: true, value: scrollIntoView });
    try {
      const user = userEvent.setup();
      render(<HostHarness />);
      await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));

      await user.click(screen.getByRole("button", { name: /Data\/IT/ }));

      const column = screen.getByRole("group", { name: "Yrkesgrupper" });
      const heading = within(column).getByText("Yrkesgrupper");
      expect(heading).toHaveFocus();
      expect(heading).toHaveAttribute("tabindex", "-1");
      expect(heading).toHaveClass("jp-occsearch__heading");
      expect(scrollIntoView).toHaveBeenCalledTimes(1);
      expect(scrollIntoView).toHaveBeenCalledWith({ block: "nearest" });
      expect(scrollIntoView.mock.contexts[0]).toBe(column);
    } finally {
      delete (HTMLElement.prototype as { scrollIntoView?: unknown }).scrollIntoView;
    }
  });

  it("samma yrkesområde igen flyttar fokus till rubriken och lämnar ingen fokusflytt kvar", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);
    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));
    const field = screen.getByRole("button", { name: /Data\/IT/ });

    await user.click(field);
    await user.click(field);
    expect(
      within(screen.getByRole("group", { name: "Yrkesgrupper" })).getByText("Yrkesgrupper")
    ).toHaveFocus();

    const group = screen.getByRole("checkbox", { name: "Backendutvecklare" });
    await user.click(group);
    expect(group).toHaveFocus();
  });
});

describe("OccupationSection — CV-förslag pre-addas som chips", () => {
  it("auto-suggest pre-addar kandidaterna till draften (chips), ingen kandidat-checklista", async () => {
    cvSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
        },
      ],
    } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv />);

    await waitFor(() => expect(cvSuggestMock).toHaveBeenCalledTimes(1));
    expect(
      await screen.findByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("group", { name: "Föreslagna yrkesgrupper" })
    ).toBeNull();
  });

  it("pre-add MERGAR med befintligt manuellt val (dedupe, ingen dubblett)", async () => {
    cvSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
        },
        {
          occupationGroupConceptId: "grp_frontend",
          occupationGroupLabel: "Frontendutvecklare",
        },
      ],
    } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv initial={["grp_backend"]} />);

    await waitFor(() => expect(cvSuggestMock).toHaveBeenCalledTimes(1));
    // Bägge syns; grp_backend förblir EN chip (mängd-dedupe).
    expect(
      await screen.findByRole("button", { name: "Ta bort Frontendutvecklare" })
    ).toBeInTheDocument();
    expect(
      screen.getAllByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toHaveLength(1);
  });

  it("noRole → lugn inline-rad, ingen kandidat-checklista", async () => {
    cvSuggestMock.mockResolvedValue({ kind: "noRole" } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv />);
    expect(
      await screen.findByText(/Vi har inget yrke att föreslå utifrån ditt CV/)
    ).toBeInTheDocument();
  });

  it("noCv → 'Ladda upp CV' öppnar inline-uppladdning, ingen sid-navigering", async () => {
    const user = userEvent.setup();
    cvSuggestMock.mockResolvedValue({ kind: "noCv" } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv />);

    // Ingen sid-länk till /cv/importera längre — en knapp som öppnar inline-upload.
    expect(screen.queryByRole("link", { name: "Importera CV" })).toBeNull();
    const uploadBtn = await screen.findByRole("button", { name: "Ladda upp CV" });
    await user.click(uploadBtn);

    // Inline-upload-ytan visas; importsidan finns kvar som sekundär utväg.
    expect(
      screen.getByRole("group", { name: "Ladda upp CV" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Öppna importsidan i stället" })
    ).toHaveAttribute("href", "/cv/importera");
  });

  it("inline-upload → kör CV-förslaget mot det uppladdade CV:t och pre-addar chips", async () => {
    const user = userEvent.setup();
    // Första suggest (autoSuggest, ingen CV) → noCv; efter upload → kandidater.
    cvSuggestMock.mockResolvedValue({ kind: "noCv" } satisfies CvSuggestResult);
    parsedSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
        },
      ],
    } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv />);

    await user.click(await screen.findByRole("button", { name: "Ladda upp CV" }));
    // Stubbens knapp fyrar onUploaded("parsed-uploaded").
    await user.click(screen.getByRole("button", { name: "Ladda upp (stub)" }));

    // Förslaget körs mot det just uppladdade parsed_resume:t (inte latestRole-vägen).
    await waitFor(() =>
      expect(parsedSuggestMock).toHaveBeenCalledWith("parsed-uploaded")
    );
    expect(
      await screen.findByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
  });

  it("kör förslaget mot parsen även när uppladdningen befordrades direkt", async () => {
    // Den arm defekten satt i. Auto-promote är det VANLIGA utfallet, och tidigare nollade
    // den här handlern parse-id:t och föll till latestRole — en enda denormaliserad
    // sträng som på ett riktigt CV bär arbetsgivaren, inte titeln. Inget kastar när det
    // sker; sektionen blir bara tom, vilket är varför den behöver en vakt.
    const user = userEvent.setup();
    cvSuggestMock.mockResolvedValue({ kind: "noCv" } satisfies CvSuggestResult);
    parsedSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
        },
      ],
    } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv />);

    await user.click(await screen.findByRole("button", { name: "Ladda upp CV" }));
    // Mount-effekten har redan kört latestRole-vägen en gång (inget parse-id fanns då).
    // Det är rätt beteende, så vakten mäter vad UPPLADDNINGEN gjorde: räknaren får inte
    // röra sig efter den, för det vore återfallet.
    const cvCallsBeforeUpload = cvSuggestMock.mock.calls.length;
    const region = screen.getAllByRole("status").find((status) => status.childElementCount === 0)!;
    await user.click(
      screen.getByRole("button", { name: "Ladda upp promoted (stub)" })
    );

    await waitFor(() =>
      expect(parsedSuggestMock).toHaveBeenCalledWith("parsed-promoted")
    );
    expect(cvSuggestMock.mock.calls.length).toBe(cvCallsBeforeUpload);
    // #2556: its page 2 was not read, so the file is not stored, and the settings never open the review that says so.
    // The region was there before the text, so a screen reader announces it.
    expect(region).toHaveTextContent("Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den.");

    // Another file is uploaded in the same place. The region is empty meanwhile, so the same answer is said again.
    await user.click(screen.getByRole("button", { name: "Ladda upp CV" }));
    expect(region).toBeEmptyDOMElement();
    await user.click(screen.getByRole("button", { name: "Ladda upp promoted (stub)" }));
    expect(region).toHaveTextContent("Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den.");

    // The corrected file, and then nothing more is said.
    await user.click(screen.getByRole("button", { name: "Ladda upp CV" }));
    await user.click(screen.getByRole("button", { name: "Ladda upp (stub)" }));
    expect(region).toBeEmptyDOMElement();
    expect(screen.queryByRole("button", { name: "Ladda upp CV" })).toBeNull();
  });

  it("dialog-läget (autoSuggestFromCv=false) har en knapp som triggar CV-förslaget", async () => {
    const user = userEvent.setup();
    cvSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
        },
      ],
    } satisfies CvSuggestResult);
    render(<HostHarness />);

    // Ingen auto-körning utan autoSuggestFromCv.
    expect(cvSuggestMock).not.toHaveBeenCalled();
    await user.click(
      screen.getByRole("button", { name: "Föreslå utifrån mitt CV" })
    );
    expect(
      await screen.findByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
  });

  it("welcome-flödet (parsedResumeId) läser parsed-vägen, aldrig latestRole-vägen", async () => {
    parsedSuggestMock.mockResolvedValue({ kind: "noRole" } satisfies CvSuggestResult);
    render(<HostHarness autoSuggestFromCv parsedResumeId="parsed-1" />);
    await waitFor(() =>
      expect(parsedSuggestMock).toHaveBeenCalledWith("parsed-1")
    );
    expect(cvSuggestMock).not.toHaveBeenCalled();
  });
});

/**
 * exp-per-occ (ADR 0079-amendment PR-4): en host som även håller
 * erfarenhets-overlayn (precis som wizarden/dialogen), så testet kan observera
 * att fältet renderas, redigerar mapen, och att CV-seeden (0/null) bevaras.
 */
function YearsHost({
  initial = [],
  initialExperience = {},
  rest = {},
}: {
  initial?: ReadonlyArray<string>;
  initialExperience?: Readonly<Record<string, number | null>>;
  rest?: Partial<React.ComponentProps<typeof OccupationSection>>;
}) {
  const [selected, setSelected] = useState<ReadonlyArray<string>>(initial);
  const [experience, setExperience] =
    useState<Readonly<Record<string, number | null>>>(initialExperience);
  return (
    <OccupationSection
      occupationFields={occupationFields}
      selected={selected}
      onToggle={(id) =>
        setSelected((prev) =>
          prev.includes(id) ? prev.filter((v) => v !== id) : [...prev, id]
        )
      }
      onReplace={(next) => setSelected(next)}
      onClear={() => setSelected([])}
      importCvHref="/cv/importera"
      experienceByConceptId={experience}
      onExperienceChange={(id, years) =>
        setExperience((prev) => ({ ...prev, [id]: years }))
      }
      onSeedExperience={(seed) =>
        setExperience((prev) => {
          const next = { ...prev };
          for (const [id, years] of Object.entries(seed)) {
            if (!(id in next)) next[id] = years;
          }
          return next;
        })
      }
      {...rest}
    />
  );
}

describe("OccupationSection — per-yrke-erfarenhet (exp-per-occ PR-4)", () => {
  it("renderar ett 'ungefärliga år'-fält per pinnat yrke (per-yrke aria-label)", () => {
    render(<YearsHost initial={["grp_backend"]} />);
    expect(
      screen.getByRole("spinbutton", {
        name: "År i yrket Backendutvecklare",
      })
    ).toBeInTheDocument();
  });

  it("inget år-fält när onExperienceChange inte ges (kortets läs-läge)", () => {
    render(<HostHarness initial={["grp_backend"]} />);
    expect(
      screen.queryByRole("spinbutton", {
        name: "År i yrket Backendutvecklare",
      })
    ).toBeNull();
  });

  it("redigering av fältet uppdaterar overlay-mapen", async () => {
    const user = userEvent.setup();
    render(<YearsHost initial={["grp_backend"]} />);
    const field = screen.getByRole("spinbutton", {
      name: "År i yrket Backendutvecklare",
    });
    await user.type(field, "7");
    expect(field).toHaveValue(7);
  });

  it("seedar CV-härledda år (0 och null bevaras skilt)", async () => {
    cvSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
          approximateYears: 0,
        },
        {
          occupationGroupConceptId: "grp_frontend",
          occupationGroupLabel: "Frontendutvecklare",
          approximateYears: null,
        },
      ],
    } satisfies CvSuggestResult);
    render(<YearsHost rest={{ autoSuggestFromCv: true }} />);

    const backend = await screen.findByRole("spinbutton", {
      name: "År i yrket Backendutvecklare",
    });
    const frontend = screen.getByRole("spinbutton", {
      name: "År i yrket Frontendutvecklare",
    });
    // 0 seedas som "0" (skilt), null som tomt.
    expect(backend).toHaveValue(0);
    expect(frontend).toHaveValue(null);
  });

  it("CV-seeden skriver aldrig över ett befintligt användar-värde", async () => {
    cvSuggestMock.mockResolvedValue({
      kind: "candidates",
      candidates: [
        {
          occupationGroupConceptId: "grp_backend",
          occupationGroupLabel: "Backendutvecklare",
          approximateYears: 9,
        },
      ],
    } satisfies CvSuggestResult);
    render(
      <YearsHost
        initial={["grp_backend"]}
        initialExperience={{ grp_backend: 3 }}
        rest={{ autoSuggestFromCv: true }}
      />
    );

    await waitFor(() => expect(cvSuggestMock).toHaveBeenCalledTimes(1));
    const backend = screen.getByRole("spinbutton", {
      name: "År i yrket Backendutvecklare",
    });
    // Befintliga 3 bevaras — seedens 9 skriver inte över.
    expect(backend).toHaveValue(3);
  });

  it("?:et står vid etiketten 'År i yrket', en gång, på första raden (#1918 m7)", () => {
    render(<YearsHost initial={["grp_backend", "grp_frontend"]} />);

    const help = screen.getAllByRole("button", { name: "Om år i yrket" });
    expect(help).toHaveLength(1);
    const labelled = help[0]!.closest(".jp-labelhelp");
    expect(labelled).toHaveTextContent("År i yrket");
    const rows = screen.getAllByRole("listitem");
    expect(rows[0]).toContainElement(help[0]!);
  });

  it("varje rads årsgrupp håller ?:ets plats, så fälten står på samma x (#1918 design-reviewer Minor 3)", () => {
    render(<YearsHost initial={["grp_backend", "grp_frontend"]} />);

    const groups = screen
      .getAllByRole("listitem")
      .map((row) => row.querySelector(".jp-occexp__years > .jp-labelhelp"));
    expect(groups).toHaveLength(2);
    expect(groups[0]?.querySelector(".jp-labelhelp__trigger")).not.toBeNull();
    const spacer = groups[1]?.querySelector(".jp-labelhelp__spacer");
    expect(spacer).toHaveAttribute("aria-hidden", "true");
    expect(spacer).toBeEmptyDOMElement();
  });

  it("att ta bort en yrkes-chip tar bort dess år-fält (lokalitet)", async () => {
    const user = userEvent.setup();
    render(<YearsHost initial={["grp_backend"]} />);
    await user.click(
      screen.getByRole("button", { name: "Ta bort Backendutvecklare" })
    );
    expect(
      screen.queryByRole("spinbutton", {
        name: "År i yrket Backendutvecklare",
      })
    ).toBeNull();
  });
});

describe("OccupationSection — 'Välj alla yrkesgrupper'", () => {
  async function openField(user: ReturnType<typeof userEvent.setup>) {
    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));
    await user.click(screen.getByRole("button", { name: /Data\/IT/ }));
  }

  it("markerar alla grupper i det aktiva yrkesområdet i ett klick", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);
    await openField(user);

    await user.click(
      screen.getByRole("checkbox", { name: "Välj alla yrkesgrupper" })
    );

    expect(
      screen.getByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Ta bort Frontendutvecklare" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("checkbox", { name: "Välj alla yrkesgrupper" })
    ).toHaveAttribute("aria-checked", "true");
  });

  it("avmarkerar alla när allt redan är valt (toggle)", async () => {
    const user = userEvent.setup();
    render(<HostHarness initial={["grp_backend", "grp_frontend"]} />);
    await openField(user);

    const selectAll = screen.getByRole("checkbox", {
      name: "Välj alla yrkesgrupper",
    });
    expect(selectAll).toHaveAttribute("aria-checked", "true");
    await user.click(selectAll);

    expect(
      screen.queryByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeNull();
    expect(
      screen.queryByRole("button", { name: "Ta bort Frontendutvecklare" })
    ).toBeNull();
  });

  it("annonserar tri-state 'mixed' vid partiellt val", async () => {
    const user = userEvent.setup();
    render(<HostHarness initial={["grp_backend"]} />);
    await openField(user);

    expect(
      screen.getByRole("checkbox", { name: "Välj alla yrkesgrupper" })
    ).toHaveAttribute("aria-checked", "mixed");
  });

  it("bevarar val i andra yrkesområden (merge, inte ersätt)", async () => {
    const twoFields: ReadonlyArray<TaxonomyOccupationField> = [
      {
        conceptId: "field_data",
        label: "Data/IT",
        occupationGroups: [
          { conceptId: "grp_backend", label: "Backendutvecklare" },
          { conceptId: "grp_frontend", label: "Frontendutvecklare" },
        ],
      },
      {
        conceptId: "field_vard",
        label: "Hälsa och sjukvård",
        occupationGroups: [
          { conceptId: "grp_ssk", label: "Sjuksköterskor" },
        ],
      },
    ];
    const user = userEvent.setup();
    render(
      <HostHarness occupationFields={twoFields} initial={["grp_ssk"]} />
    );

    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));
    await user.click(screen.getByRole("button", { name: /Data\/IT/ }));
    await user.click(
      screen.getByRole("checkbox", { name: "Välj alla yrkesgrupper" })
    );

    // Data/IT-gruppen valdes, men vård-valet finns kvar (merge via onReplace).
    expect(
      screen.getByRole("button", { name: "Ta bort Backendutvecklare" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Ta bort Sjuksköterskor" })
    ).toBeInTheDocument();
  });
});

// #2198 — the structured occupation search in the picker's one box.
describe("OccupationSection — yrkessök (#2198)", () => {
  // The section also has an empty region for the notice about an uploaded file.
  const searchStatus = () =>
    within(screen.getByRole("group", { name: "Lägg till yrken" })).getByRole("status");

  // Fields holding the fixtures' real groups, so chips resolve to their group labels.
  const realFields: ReadonlyArray<TaxonomyOccupationField> = [
    {
      conceptId: "field_data",
      label: "Data/IT",
      occupationGroups: [{ conceptId: IT_GROUP.id, label: IT_GROUP.label }],
    },
    {
      conceptId: "field_teknik",
      label: "Tekniskt arbete",
      occupationGroups: [{ conceptId: EL_GROUP.id, label: EL_GROUP.label }],
    },
  ];

  async function openAndType(user: ReturnType<typeof userEvent.setup>, word: string) {
    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));
    await user.type(screen.getByLabelText("Sök yrke"), word);
  }

  it("opening the picker puts focus in the search field", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);

    await user.click(screen.getByRole("button", { name: "Lägg till yrken" }));

    await waitFor(() => expect(screen.getByRole("searchbox", { name: "Sök yrke" })).toHaveFocus());
  });

  it("sends the typed word once, then shows the answer in place of the browse cascade", async () => {
    const user = userEvent.setup();
    resolveSearchMock.mockResolvedValue({
      kind: "ok",
      result: answer([groupRow(IT_GROUP, ["Backend-utvecklare"])]),
    });
    render(<HostHarness occupationFields={realFields} />);

    await openAndType(user, "backend");

    expect(
      await screen.findByRole("checkbox", { name: IT_GROUP.label }),
    ).toHaveAccessibleDescription("träff på Backend-utvecklare");
    expect(searchStatus()).toHaveTextContent("1 träff");
    expect(screen.queryByRole("group", { name: "Yrkesområde" })).toBeNull();
    expect(resolveSearchMock).toHaveBeenCalledTimes(1);
    expect(resolveSearchMock).toHaveBeenCalledWith("backend", expect.any(AbortSignal));
  });

  it("keeps the typed word in component state: no Server Action, URL or storage receives it", async () => {
    const user = userEvent.setup();
    window.localStorage.clear();
    window.sessionStorage.clear();
    const searchBefore = window.location.search;
    render(<HostHarness autoSuggestFromCv />);

    await openAndType(user, "sjuksköterska");
    await waitFor(() => expect(resolveSearchMock).toHaveBeenCalledTimes(1));

    for (const action of [cvSuggestMock, parsedSuggestMock]) {
      expect(JSON.stringify(action.mock.calls)).not.toContain("sjuksköterska");
    }
    expect(window.location.search).toBe(searchBefore);
    expect(window.localStorage).toHaveLength(0);
    expect(window.sessionStorage).toHaveLength(0);
  });

  it("stays idle below two characters: the cascade stays and the status is silent", async () => {
    const user = userEvent.setup();
    render(<HostHarness />);

    await openAndType(user, "s");
    await new Promise((r) => setTimeout(r, 400));

    expect(screen.getByRole("group", { name: "Yrkesområde" })).toBeInTheDocument();
    expect(searchStatus().textContent).toBe("");
    expect(resolveSearchMock).not.toHaveBeenCalled();
  });

  it("while pending shows Söker… and no row from the earlier word", async () => {
    const user = userEvent.setup();
    resolveSearchMock.mockImplementation((word) =>
      word === "proj"
        ? Promise.resolve({ kind: "ok", result: answer([groupRow(IT_GROUP, ["Projektledare, IT"])]) })
        : new Promise(() => {}),
    );
    render(<HostHarness occupationFields={realFields} />);

    await openAndType(user, "proj");
    await screen.findByRole("checkbox", { name: IT_GROUP.label });

    await user.type(screen.getByLabelText("Sök yrke"), "ektledare");

    expect(searchStatus()).toHaveTextContent("Söker…");
    expect(screen.queryByRole("checkbox", { name: IT_GROUP.label })).toBeNull();
    expect(screen.queryByRole("group", { name: "Yrkesområde" })).toBeNull();
  });

  it.each([
    ["no hits", { kind: "ok", result: answer([]) } as const, "Inga träffar. Välj bland yrkesområdena nedan."],
    [
      "an unavailable search",
      { kind: "unavailable" } as const,
      "Sökningen fungerar inte just nu. Välj bland yrkesområdena nedan.",
    ],
    ["a missing session", { kind: "unauthorized" } as const, "Du är inte inloggad. Logga in och försök igen."],
  ])("gives the box back to browsing on %s, and the status says why", async (_name, outcome, text) => {
    const user = userEvent.setup();
    resolveSearchMock.mockResolvedValue(outcome);
    render(<HostHarness />);

    await openAndType(user, "chaufför");

    await waitFor(() => expect(searchStatus()).toHaveTextContent(text));
    expect(screen.getByRole("group", { name: "Yrkesområde" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Data\/IT/ })).toBeInTheDocument();
  });

  it("opens an exact Word row by itself and selects nothing (security-auditor Minor 5)", async () => {
    const user = userEvent.setup();
    const onToggle = vi.fn();
    const onReplace = vi.fn();
    resolveSearchMock.mockResolvedValue({ kind: "ok", result: ruleAnswer.elingenjor });
    render(
      <OccupationSection
        occupationFields={realFields}
        selected={[]}
        onToggle={onToggle}
        onReplace={onReplace}
        onClear={vi.fn()}
        importCvHref="/cv/importera"
      />,
    );

    await openAndType(user, "Elingenjör");

    expect(await screen.findByRole("group", { name: "Elingenjör" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Elingenjör" })).toHaveAttribute("aria-pressed", "true");
    expect(onToggle).toHaveBeenCalledTimes(0);
    expect(onReplace).toHaveBeenCalledTimes(0);
    // The field keeps focus: opening by default is not a move.
    expect(screen.getByLabelText("Sök yrke")).toHaveFocus();
  });

  it("a variant selects its group: the chip is the group, and browsing shows the same group checked", async () => {
    const user = userEvent.setup();
    resolveSearchMock.mockResolvedValue({ kind: "ok", result: answer([projektledareRow]) });
    render(<HostHarness occupationFields={realFields} />);

    await openAndType(user, "projektledare");
    await user.click(await screen.findByRole("checkbox", { name: "Projektledare, el" }));

    expect(screen.getByRole("button", { name: `Ta bort ${EL_GROUP.label}` })).toBeInTheDocument();
    expect(screen.getByRole("checkbox", { name: "Projektledare, telekom" })).toHaveAttribute(
      "aria-checked",
      "true",
    );
    expect(
      screen.getByRole("button", { name: "Projektledare" }).querySelector(".rounded-full"),
    ).not.toBeNull();

    await user.clear(screen.getByLabelText("Sök yrke"));
    await user.click(screen.getByRole("button", { name: /Tekniskt arbete/ }));
    expect(screen.getByRole("checkbox", { name: EL_GROUP.label })).toHaveAttribute(
      "aria-checked",
      "true",
    );
  });
});
