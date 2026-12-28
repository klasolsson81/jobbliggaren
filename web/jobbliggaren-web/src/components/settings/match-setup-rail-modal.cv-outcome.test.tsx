import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type {
  TaxonomyOccupationField,
  TaxonomyOption,
  TaxonomyRegion,
} from "@/lib/dto/taxonomy";
import type { UploadOutcome } from "@/components/resumes/cv-upload-form";
import type { CvProposalSource } from "@/lib/dto/parsed-resume";
import type { OccupationCandidate } from "@/lib/dto/match-preferences";
import type { SkillGroup } from "@/lib/dto/skills";

/**
 * #1060 — bekräftelse-plattan i välkomstmodulen säger vad som FAKTISKT hände.
 *
 * Egen fil, inte ett block i `match-setup-rail-modal.test.tsx`, av ett konkret skäl:
 * `vi.mock` hissas per fil, och den här sviten behöver stubba `CvUploadForm` för att kunna
 * driva `onUploaded`. Att göra det i den befintliga filen skulle byta ut den riktiga formen
 * under fyra beskrivningar som inte handlar om uppladdning alls.
 *
 * Stubben är seamen, och den är ärlig: testets subjekt är MODALENS gren, inte formens
 * uppladdning. `UploadOutcome` är produktionens egen typ och stubben emitterar exakt de två
 * former `handleCvUploaded` tar emot i produktion — den hittar inte på en tredje.
 */

const {
  updateMock,
  countMock,
  cvSuggestMock,
  parsedSuggestMock,
  skillSearchMock,
  skillSuggestMock,
  readKindsMock,
} = vi.hoisted(() => ({
  readKindsMock: vi.fn(),
  updateMock: vi.fn(),
  countMock: vi.fn(),
  cvSuggestMock: vi.fn(),
  parsedSuggestMock: vi.fn(),
  skillSearchMock: vi.fn(),
  skillSuggestMock: vi.fn(),
}));
vi.mock("@/lib/actions/match-preferences", () => ({
  updateMatchPreferencesAction: updateMock,
  suggestOccupationsFromCvAction: cvSuggestMock,
  suggestOccupationsFromParsedResumeAction: parsedSuggestMock,
  searchSkillsAction: skillSearchMock,
  suggestSkillsFromParsedResumeAction: skillSuggestMock,
  readCvProposalKindsAction: readKindsMock,
}));
// The modal imports the matching and e-mail step's server actions; this suite never saves.
vi.mock("@/lib/actions/me", () => ({
  updateNotificationConsentAction: vi.fn(),
  updateNotificationMailConsentAction: vi.fn(),
  updateTopMatchMailAction: vi.fn(),
  updatePeriodicReportMailAction: vi.fn(),
  updateDigestCadenceAction: vi.fn(),
}));
vi.mock("@/lib/hooks/use-draft-match-count", () => ({
  useDraftMatchCount: () => countMock(),
}));
vi.mock("next/navigation", () => ({
  useRouter: () => ({
    push: vi.fn(),
    replace: vi.fn(),
    refresh: vi.fn(),
    prefetch: vi.fn(),
    back: vi.fn(),
  }),
  useSearchParams: () => new URLSearchParams(),
  usePathname: () => "/",
}));

const { pendingUpload, READ_WHOLE, PAGE_2_UNREAD } = vi.hoisted(() => ({
  READ_WHOLE: { canStoreOriginal: true, unread: { pages: [], hasOtherPart: false } },
  PAGE_2_UNREAD: { canStoreOriginal: false, unread: { pages: [2], hasOtherPart: false } },
  pendingUpload: {
    current: null as ((outcome: UploadOutcome, fileName?: string) => void) | null,
  },
}));

// Stubbad uppladdningsform: två knappar, ett utfall var, och filfältet som guiden sätter fokus i.
//
// `UploadOutcome` importeras som TYP från produktionsmodulen i stället för att skrivas av
// strukturellt. `vi.mock` typkollas inte, så en handskriven kopia hade lämnat testet grönt
// om produktionsformen drev — och då hade stubben drivit modalen med ett utfall den aldrig
// får, vilket är precis "testa mocken" i stället för koden. Med `import type` bryter en drift
// i `tsc` i stället.
vi.mock("@/components/resumes/cv-upload-form", () => ({
  CvUploadForm: ({
    onUploaded,
  }: {
    onUploaded: (outcome: UploadOutcome, fileName?: string) => void;
  }) => {
    pendingUpload.current = onUploaded;
    return (
    <div>
      <input type="file" aria-label="stub-file" />
      <button
        type="button"
        onClick={() =>
          onUploaded(
            { kind: "promoted", resumeId: "r-1", parsedResumeId: "p-1", ...READ_WHOLE },
            "anna-cv.pdf",
          )
        }
      >
        stub-promoted
      </button>
      <button
        type="button"
        onClick={() =>
          onUploaded(
            {
              kind: "pending",
              parsedResumeId: "p-2",
              blockReason: "PersonnummerPresent",
              personnummerCount: 1,
              ...READ_WHOLE,
            },
            "anna-cv.pdf",
          )
        }
      >
        stub-pending
      </button>
      <button
        type="button"
        onClick={() =>
          onUploaded(
            {
              kind: "promoted",
              resumeId: "r-3",
              parsedResumeId: "p-3",
              ...PAGE_2_UNREAD,
            },
            "anna-cv.pdf",
          )
        }
      >
        stub-unread-page
      </button>
      <button
        type="button"
        onClick={() =>
          onUploaded(
            {
              kind: "pending",
              parsedResumeId: "p-4",
              blockReason: "PersonnummerPresent",
              personnummerCount: 1,
              ...PAGE_2_UNREAD,
            },
            "anna-cv.pdf",
          )
        }
      >
        stub-unread-page-pending
      </button>
    </div>
    );
  },
}));

import { MatchSetupRailModal } from "./match-setup-rail-modal";

const occupationFields: ReadonlyArray<TaxonomyOccupationField> = [
  {
    conceptId: "field_data",
    label: "Data/IT",
    occupationGroups: [
      { conceptId: "grp_backend", label: "Backendutvecklare" },
      { conceptId: "grp_frontend", label: "Frontendutvecklare" },
      { conceptId: "grp_test", label: "Testare" },
    ],
  },
];
const regions: ReadonlyArray<TaxonomyRegion> = [
  { conceptId: "region_sthlm", label: "Stockholms län", municipalities: [] },
];
const employmentTypes: ReadonlyArray<TaxonomyOption> = [
  { conceptId: "et_fast", label: "Tillsvidareanställning" },
];

function renderModal(
  overrides?: Partial<React.ComponentProps<typeof MatchSetupRailModal>>,
) {
  render(
    <MatchSetupRailModal
      open
      onOpenChange={vi.fn()}
      occupationFields={occupationFields}
      regions={regions}
      employmentTypes={employmentTypes}
      persistedOccupationGroups={[]}
      persistedRegions={[]}
      persistedMunicipalities={[]}
      persistedRemote={false}
      persistedEmploymentTypes={[]}
      persistedSkills={[]}
      persistedOccupationExperience={[]}
      importCvHref="/cv/importera"
      cvProposalSource={null}
      persistedNotices={{
        settings: {
          matchConsent: false,
          mailConsent: false,
          topMatchMail: true,
          reportMail: true,
          cadence: "Weekly",
        },
      }}
      onLeave={vi.fn()}
      {...overrides}
    />,
  );
}

beforeEach(() => {
  updateMock.mockReset();
  countMock.mockReset();
  countMock.mockReturnValue({ count: 42, loading: false });
  cvSuggestMock.mockResolvedValue({ kind: "noCv" });
  parsedSuggestMock.mockResolvedValue({ kind: "noCv" });
  skillSearchMock.mockResolvedValue({ success: true, options: [] });
  skillSuggestMock.mockResolvedValue({ kind: "noCv" });
  for (const mock of [cvSuggestMock, parsedSuggestMock, skillSuggestMock]) mock.mockClear();
  readKindsMock.mockReset().mockResolvedValue(null);
});

describe("MatchSetupRailModal — bekräftelse-plattan efter uppladdning (#1060)", () => {
  it("säger SPARAT när uppladdningen befordrades", async () => {
    // Efter att förords-grinden retirerats sparas den vanliga uppladdningen direkt.
    // "CV uppladdat" underdriver då det som hänt, på just den skärm vars hela uppgift är
    // att berätta vad som hände — och #1060 filades för att produkten sa mindre än den
    // gjort.
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-promoted" }));

    expect(screen.getByText("CV sparat: anna-cv.pdf")).toBeInTheDocument();
    expect(screen.queryByText("CV uppladdat: anna-cv.pdf")).not.toBeInTheDocument();
  });

  it("säger UPPLADDAT när uppladdningen blockerades — fortfarande sant om den", async () => {
    // Motbevisningen som gör raden ovan meningsfull: en grön "sparat"-assertion ensam
    // skulle passera lika bra på en platta som alltid säger sparat. VARFÖR den
    // blockerades ägs av PR C (D6), inte av den här grenen.
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-pending" }));

    expect(screen.getByText("CV uppladdat: anna-cv.pdf")).toBeInTheDocument();
    expect(screen.queryByText("CV sparat: anna-cv.pdf")).not.toBeInTheDocument();
  });
});

describe("MatchSetupRailModal — a file that was not stored (#2556)", () => {
  const NOT_SAVED = "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den.";

  it("says so beside the saved CV, and only for such a file", async () => {
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-unread-page" }));

    const title = screen.getByText("CV sparat: anna-cv.pdf");
    expect(within(title.parentElement!).getByRole("status")).toHaveTextContent(NOT_SAVED);

    await user.click(screen.getByRole("button", { name: "Ladda upp ett annat CV" }));
    await user.click(screen.getByRole("button", { name: "stub-promoted" }));
    expect(screen.queryByText(NOT_SAVED)).toBeNull();
  });

  it("reads the proposals of a CV with a personnummer, and says what each thing leads to", async () => {
    readKindsMock.mockResolvedValue({ occupations: true, skills: true });
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-unread-page-pending" }));

    expect(
      screen.getByText(
        "Vi hittade ett personnummer i filen. Ta bort det och ladda upp filen igen. Vi kunde inte läsa sida 2, så filen sparas inte.",
      ),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("Du får förslag på yrken och kompetenser i stegen."),
    ).toBeInTheDocument();
    expect(readKindsMock).toHaveBeenCalledWith("p-4");
  });

  it("says it on the Yrken step when the CV was uploaded there", async () => {
    const user = userEvent.setup();
    renderModal();

    await goTo(user, "Yrken");
    await user.click(await screen.findByRole("button", { name: "Ladda upp CV" }));
    await user.click(screen.getByRole("button", { name: "stub-unread-page" }));

    expect(screen.getByText(NOT_SAVED)).toBeInTheDocument();
  });

  // A screen reader announces a change in a region it already knows, not a region that arrives with its text.
  it("says it on the step the user is on when the upload ends, in a region that was there before", async () => {
    const user = userEvent.setup();
    renderModal();
    const finishUpload = pendingUpload.current!;
    await goTo(user, "Orter");
    const region = within(screen.getByRole("group", { name: "Orter" })).getAllByRole("status")[0]!;
    expect(region).toBeEmptyDOMElement();

    await act(async () =>
      finishUpload({ kind: "promoted", resumeId: "r-3", parsedResumeId: "p-3", ...PAGE_2_UNREAD }, "anna-cv.pdf"),
    );

    expect(region).toHaveTextContent(NOT_SAVED);
  });

  it("brings the notice into view and leaves the focus where it is", async () => {
    const scrollIntoView = vi.fn();
    Object.defineProperty(HTMLElement.prototype, "scrollIntoView", { configurable: true, value: scrollIntoView });
    try {
      const user = userEvent.setup();
      renderModal();
      const finishUpload = pendingUpload.current!;
      await goTo(user, "Orter");
      const focused = document.activeElement;

      await act(async () => finishUpload({ kind: "promoted", resumeId: "r-3", parsedResumeId: "p-3", ...READ_WHOLE }));
      expect(scrollIntoView).not.toHaveBeenCalled();

      await act(async () => finishUpload({ kind: "promoted", resumeId: "r-4", parsedResumeId: "p-4", ...PAGE_2_UNREAD }));
      expect(scrollIntoView).toHaveBeenCalledExactlyOnceWith({ block: "nearest" });
      expect(scrollIntoView.mock.contexts[0]).toHaveTextContent(NOT_SAVED);
      expect(document.activeElement).toBe(focused);
    } finally {
      Reflect.deleteProperty(HTMLElement.prototype, "scrollIntoView");
    }
  });

  it("says it on the last page, when the choices were saved before the upload ended", async () => {
    updateMock.mockResolvedValue({ success: true });
    const user = userEvent.setup();
    renderModal();
    const finishUpload = pendingUpload.current!;
    await goTo(user, "Granska");
    await user.click(screen.getByRole("button", { name: "Spara dina val" }));
    const title = await screen.findByRole("heading", { name: "Dina val är sparade" });
    const region = within(title.parentElement!).getByRole("status");
    expect(region).toBeEmptyDOMElement();

    await act(async () =>
      finishUpload({ kind: "promoted", resumeId: "r-3", parsedResumeId: "p-3", ...PAGE_2_UNREAD }, "anna-cv.pdf"),
    );

    expect(region).toHaveTextContent(NOT_SAVED);
  });

  it("says so for a scan, where no page is named", async () => {
    renderModal();

    await act(async () =>
      pendingUpload.current!(
        {
          kind: "pending",
          parsedResumeId: "p-5",
          blockReason: "ParseNotConfident",
          personnummerCount: 0,
          canStoreOriginal: false,
          unread: { pages: [], hasOtherPart: false },
        },
        "skannat.pdf",
      ),
    );

    expect(
      screen.getByText("Filen är inte sparad, eftersom vi inte kunde läsa hela filen."),
    ).toBeInTheDocument();
  });
});

describe("MatchSetupRailModal — förslagskällan efter uppladdning", () => {
  // Regressionsvakten för den halva av fixen som lever i FE. Går parse-id:t tillbaka till
  // null på den promotade armen faller yrkena tyst till latestRole-vägen och kompetenserna
  // till ingen väg alls — inget kastar, inget syns, sektionerna blir bara tomma. Det är
  // precis den formen defekten hade i produktion.
  it("matar parse-id:t till båda sektionerna när uppladdningen befordrades", async () => {
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-promoted" }));
    await user.click(screen.getByRole("button", { name: "Fortsätt" }));

    expect(parsedSuggestMock).toHaveBeenCalledWith("p-1");
    expect(cvSuggestMock).not.toHaveBeenCalled();

    await user.click(screen.getByRole("button", { name: "Nästa" }));

    expect(skillSuggestMock).toHaveBeenCalledWith("p-1");
  });

  it("matar parse-id:t till båda sektionerna när uppladdningen stannade i granskning", async () => {
    // Kontrollarmen: den här vägen fungerade före fixen, och måste fortsätta göra det.
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-pending" }));
    await user.click(screen.getByRole("button", { name: "Fortsätt" }));

    expect(parsedSuggestMock).toHaveBeenCalledWith("p-2");
    expect(cvSuggestMock).not.toHaveBeenCalled();

    await user.click(screen.getByRole("button", { name: "Nästa" }));

    expect(skillSuggestMock).toHaveBeenCalledWith("p-2");
  });
});

const occupation = (id: string, label: string): OccupationCandidate => ({
  occupationGroupConceptId: id,
  occupationGroupLabel: label,
});
const skill = (id: string, label: string): SkillGroup => ({
  conceptId: id,
  label,
  memberConceptIds: [id],
});
const BACKEND = occupation("grp_backend", "Backendutvecklare");
const FRONTEND = occupation("grp_frontend", "Frontendutvecklare");
const TESTER = occupation("grp_test", "Testare");
const CSHARP = skill("sk_csharp", "C#");
const DOCKER = skill("sk_docker", "Docker");

function source(over: Partial<CvProposalSource> = {}): CvProposalSource {
  return {
    parsedResumeId: "p-0",
    sourceFileName: "tidigare.pdf",
    isSaved: true,
    hasOccupationProposals: true,
    hasSkillProposals: true,
    ...READ_WHOLE,
    ...over,
  };
}

/** What each import proposes: the CV the user already had, and the one the stub uploads. */
function proposalsFromEveryImport() {
  parsedSuggestMock.mockImplementation(async (id: string) => ({
    kind: "candidates",
    candidates: id === "p-0" ? [BACKEND, FRONTEND] : [TESTER],
  }));
  skillSuggestMock.mockImplementation(async (id: string) => ({
    kind: "candidates",
    candidates: id === "p-0" ? [CSHARP, DOCKER] : [DOCKER],
  }));
}

type User = ReturnType<typeof userEvent.setup>;

async function goTo(user: User, step: string) {
  const rail = screen.getByRole("navigation");
  await user.click(within(rail).getByRole("button", { name: new RegExp(step) }));
}

const chip = (name: string) => screen.queryByRole("button", { name: new RegExp(`^Ta bort ${name}`) });

describe("MatchSetupRailModal — a CV uploaded outside this opening (#2369)", () => {
  it("shows the CV instead of asking for one, and proposes both occupations and skills from it", async () => {
    proposalsFromEveryImport();
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source() });

    expect(screen.getByText("CV sparat: tidigare.pdf")).toBeInTheDocument();
    expect(screen.queryByText("Ladda upp ditt CV så fyller vi i förslag åt dig")).toBeNull();
    expect(screen.queryByText("Fortsätt utan CV")).toBeNull();
    expect(screen.getByText("Du får förslag på yrken och kompetenser i stegen.")).toBeInTheDocument();

    await goTo(user, "Yrken");
    await waitFor(() => expect(chip("Backendutvecklare")).toBeInTheDocument());
    expect(screen.getByText("Välj de yrken du söker. Förslagen kommer från ditt CV.")).toBeInTheDocument();
    expect(parsedSuggestMock).toHaveBeenCalledWith("p-0");
    expect(cvSuggestMock).not.toHaveBeenCalled();

    await goTo(user, "Kompetenser");
    await waitFor(() => expect(chip("Docker")).toBeInTheDocument());
    expect(screen.getByText("Förslagen kommer från ditt CV.")).toBeInTheDocument();
    expect(skillSuggestMock).toHaveBeenCalledWith("p-0");
  });

  it("says on its first page, each time it is opened, that the file is not saved, when a page was not read (#2556)", () => {
    renderModal({ cvProposalSource: source(PAGE_2_UNREAD) });

    const title = screen.getByText("CV sparat: tidigare.pdf");
    expect(within(title.parentElement!).getByRole("status")).toHaveTextContent(
      "Filen är inte sparad, eftersom vi inte kunde läsa sida 2 i den.",
    );
  });

  it.each([
    ["tidigare.pdf", true],
    ["tidigare.docx", false],
  ])("still says that a new PDF may help when the guide opens again (%s)", (sourceFileName, says) => {
    renderModal({
      cvProposalSource: source({
        sourceFileName,
        canStoreOriginal: false,
        unread: { pages: [], hasOtherPart: true },
      }),
    });

    expect(screen.getByText(/^Filen är inte sparad/)).toBeInTheDocument();
    expect(screen.queryAllByText(/Det kan hjälpa att exportera CV:t som en ny PDF/)).toHaveLength(says ? 1 : 0);
  });

  it("calls a CV that waits for review uploaded, not saved", () => {
    renderModal({ cvProposalSource: source({ isSaved: false }) });

    expect(screen.getByText("CV uppladdat: tidigare.pdf")).toBeInTheDocument();
  });

  it.each([
    [{ hasSkillProposals: false }, "Du får förslag på yrken i stegen."],
    [{ hasOccupationProposals: false }, "Du får förslag på kompetenser i stegen."],
    [
      { hasOccupationProposals: false, hasSkillProposals: false },
      "Vi har inga förslag på yrken eller kompetenser utifrån ditt CV. Du väljer dem själv i stegen.",
    ],
  ])("promises only what the CV gave: %j", (flags, line) => {
    renderModal({ cvProposalSource: source(flags) });

    const title = screen.getByText("CV sparat: tidigare.pdf");
    expect(within(title.parentElement!).getByRole("status")).toHaveTextContent(line);
  });

  it("derives occupations from the saved CV's latest role when the import held none", async () => {
    cvSuggestMock.mockResolvedValue({ kind: "candidates", candidates: [BACKEND] });
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source({ hasOccupationProposals: false }) });

    await goTo(user, "Yrken");

    await waitFor(() => expect(chip("Backendutvecklare")).toBeInTheDocument());
    expect(parsedSuggestMock).not.toHaveBeenCalled();
  });

  it("says where occupations come from when the import is gone and only the saved CV is left", async () => {
    cvSuggestMock.mockResolvedValue({ kind: "candidates", candidates: [BACKEND] });
    const user = userEvent.setup();
    renderModal();

    await goTo(user, "Yrken");

    expect(
      await screen.findByText("Välj de yrken du söker. Förslagen kommer från ditt CV."),
    ).toBeInTheDocument();
  });

  it("does not put back a proposal the user removed when the step is visited again", async () => {
    proposalsFromEveryImport();
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source() });

    await goTo(user, "Yrken");
    await waitFor(() => expect(chip("Frontendutvecklare")).toBeInTheDocument());
    await user.click(chip("Frontendutvecklare")!);
    await goTo(user, "Kompetenser");
    await waitFor(() => expect(chip("Docker")).toBeInTheDocument());
    await user.click(chip("Docker")!);

    await goTo(user, "Yrken");
    expect(chip("Backendutvecklare")).toBeInTheDocument();
    expect(chip("Frontendutvecklare")).toBeNull();
    await goTo(user, "Kompetenser");
    expect(chip("C#")).toBeInTheDocument();
    expect(chip("Docker")).toBeNull();
    expect(parsedSuggestMock).toHaveBeenCalledTimes(1);
    expect(skillSuggestMock).toHaveBeenCalledTimes(1);
  });

  it("leaves saved skills alone, and brings the proposals when the user asks for them", async () => {
    proposalsFromEveryImport();
    const user = userEvent.setup();
    renderModal({
      cvProposalSource: source(),
      persistedSkills: ["sk_csharp"],
      persistedSkillGroups: [CSHARP],
    });
    expect(screen.getByText("Du får förslag på yrken i stegen.")).toBeInTheDocument();

    await goTo(user, "Kompetenser");
    expect(chip("C#")).toBeInTheDocument();
    expect(skillSuggestMock).not.toHaveBeenCalled();

    await user.click(chip("C#")!);
    await user.click(screen.getByRole("button", { name: "Återställ förslagen" }));
    await waitFor(() => expect(chip("Docker")).toBeInTheDocument());
  });

  it("offers no proposals back when the CV gave no skills", async () => {
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source({ hasSkillProposals: false }) });

    await goTo(user, "Kompetenser");

    expect(screen.queryByRole("button", { name: "Återställ förslagen" })).toBeNull();
  });
});

describe("MatchSetupRailModal — a CV uploaded inside the Yrken step (#2369)", () => {
  it("reaches the other steps too", async () => {
    skillSuggestMock.mockResolvedValue({ kind: "candidates", candidates: [DOCKER] });
    const user = userEvent.setup();
    renderModal();

    await goTo(user, "Yrken");
    await user.click(await screen.findByRole("button", { name: "Ladda upp CV" }));
    await user.click(screen.getByRole("button", { name: "stub-promoted" }));
    await goTo(user, "Kompetenser");

    await waitFor(() => expect(chip("Docker")).toBeInTheDocument());
    expect(skillSuggestMock).toHaveBeenCalledWith("p-1");
    await goTo(user, "Start");
    expect(screen.getByText("CV sparat: anna-cv.pdf")).toBeInTheDocument();
  });
});

describe("MatchSetupRailModal — another CV uploaded over the first (#2369)", () => {
  // The footer stays usable during an upload. The stub's button, kept after its form is gone, is that upload.
  async function startUploadThenGoTo(user: User, step: string) {
    await user.click(screen.getByRole("button", { name: "Ladda upp ett annat CV" }));
    const finishUpload = pendingUpload.current!;
    await goTo(user, step);
    return () => act(async () => finishUpload({ kind: "promoted", resumeId: "r-1", parsedResumeId: "p-1", ...READ_WHOLE }, "anna-cv.pdf"));
  }

  it("proposes from the new CV in the step that is open when the upload finishes", async () => {
    proposalsFromEveryImport();
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source() });
    const finishUpload = await startUploadThenGoTo(user, "Yrken");
    await waitFor(() => expect(chip("Backendutvecklare")).toBeInTheDocument());

    await finishUpload();

    await waitFor(() => expect(chip("Testare")).toBeInTheDocument());
    expect(chip("Backendutvecklare")).toBeNull();
  });

  it("ignores the first CV's proposals when they arrive after the new CV", async () => {
    proposalsFromEveryImport();
    let answerFirst: (result: unknown) => void = () => {};
    parsedSuggestMock.mockImplementationOnce(
      () => new Promise((resolve) => { answerFirst = resolve; }),
    );
    const user = userEvent.setup();
    renderModal({ cvProposalSource: source() });
    const finishUpload = await startUploadThenGoTo(user, "Yrken");
    await finishUpload();

    await act(async () => answerFirst({ kind: "candidates", candidates: [BACKEND] }));

    await waitFor(() => expect(chip("Testare")).toBeInTheDocument());
    expect(chip("Backendutvecklare")).toBeNull();
  });

  it("swaps the first CV's proposals for the new one's, and keeps the skills the user had", async () => {
    proposalsFromEveryImport();
    readKindsMock.mockResolvedValue({ occupations: true, skills: true });
    const user = userEvent.setup();
    renderModal({
      cvProposalSource: source(),
      persistedSkills: ["sk_csharp"],
      persistedSkillGroups: [CSHARP],
    });
    await goTo(user, "Yrken");
    await waitFor(() => expect(chip("Backendutvecklare")).toBeInTheDocument());

    await goTo(user, "Start");
    await user.click(screen.getByRole("button", { name: "Ladda upp ett annat CV" }));
    expect(screen.getByLabelText("stub-file")).toHaveFocus();
    await user.click(screen.getByRole("button", { name: "stub-promoted" }));

    const title = screen.getByText("CV sparat: anna-cv.pdf");
    expect(title).toHaveFocus();
    expect(screen.queryByLabelText("stub-file")).toBeNull();
    expect(
      await screen.findByText("Du får förslag på yrken och kompetenser i stegen."),
    ).toBeInTheDocument();

    await goTo(user, "Yrken");
    await waitFor(() => expect(chip("Testare")).toBeInTheDocument());
    expect(chip("Backendutvecklare")).toBeNull();
    expect(chip("Frontendutvecklare")).toBeNull();
    await goTo(user, "Kompetenser");
    await waitFor(() => expect(chip("Docker")).toBeInTheDocument());
    expect(chip("C#")).toBeInTheDocument();
  });

  it.each([
    ["cannot be read", async () => null],
    ["throws", async () => { throw new Error("stale build"); }],
  ])("says nothing about proposals when the answer %s", async (_case, read) => {
    readKindsMock.mockImplementation(read);
    const user = userEvent.setup();
    renderModal();

    await user.click(screen.getByRole("button", { name: "stub-promoted" }));

    expect(screen.getByText("CV sparat: anna-cv.pdf")).toBeInTheDocument();
    await waitFor(() => expect(readKindsMock).toHaveBeenCalledTimes(1));
    expect(screen.queryByText(/i stegen\.$/)).toBeNull();
  });
});
