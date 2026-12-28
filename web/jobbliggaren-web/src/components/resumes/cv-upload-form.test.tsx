import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { CvUploadForm } from "./cv-upload-form";

const { pushMock } = vi.hoisted(() => ({ pushMock: vi.fn() }));
vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: pushMock }),
}));

const PARSED_ID = "11111111-1111-4111-8111-111111111111";
const RESUME_ID = "22222222-2222-4222-8222-222222222222";

/** Sammansatt utfall (CV-pivot 5c): BFF:ens ImportOutcomeResponse-shape. */
function promotedResponse(file: object = {}) {
  return new Response(
    JSON.stringify({
      parsedResumeId: PARSED_ID,
      outcome: "Promoted",
      resumeId: RESUME_ID,
      blockReason: null,
      personnummer: { found: false, count: 0, kinds: [] },
      ...file,
    }),
    { status: 201, headers: { "content-type": "application/json" } }
  );
}

function pendingResponse(
  blockReason: string,
  count = 0,
  canStoreOriginal = true,
  unread: { pages: number[]; hasOtherPart: boolean } | undefined = undefined,
  foundOutsideText: boolean | undefined = undefined,
) {
  return new Response(
    JSON.stringify({
      parsedResumeId: PARSED_ID,
      outcome: "LeftPending",
      resumeId: null,
      blockReason,
      personnummer: { found: count > 0, count, kinds: count > 0 ? ["Full"] : [], foundOutsideText },
      canStoreOriginal,
      unread,
    }),
    { status: 200, headers: { "content-type": "application/json" } }
  );
}

function selectWordFile(input: HTMLInputElement) {
  const type = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
  return userEvent.upload(input, new File(["cv-bytes"], "cv.docx", { type }));
}

function selectFile(input: HTMLInputElement) {
  const file = new File(["cv-bytes"], "cv.pdf", { type: "application/pdf" });
  return userEvent.upload(input, file);
}

function fileInput(): HTMLInputElement {
  return document.querySelector<HTMLInputElement>('input[type="file"]')!;
}

/** Läser FormData-kroppen ur ett fetch-mockanrop (strict-säkert index). */
function formDataOfCall(
  fetchMock: ReturnType<typeof vi.fn>,
  index: number
): FormData {
  const call = fetchMock.mock.calls[index];
  expect(call).toBeDefined();
  return (call![1] as RequestInit).body as FormData;
}

async function submit(user: ReturnType<typeof userEvent.setup>) {
  await user.click(
    screen.getByRole("button", { name: "Ladda upp och granska CV" })
  );
}

describe("CvUploadForm — ärlig upload-copy", () => {
  it("knappen namnger uppladdningen ('Ladda upp och granska CV'), inte 'Tolka'", () => {
    render(<CvUploadForm />);
    const button = screen.getByRole("button", {
      name: "Ladda upp och granska CV",
    });
    expect(button).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Tolka och granska CV" })
    ).not.toBeInTheDocument();
  });

  it("knappen är disabled tills en fil valts", () => {
    render(<CvUploadForm />);
    expect(
      screen.getByRole("button", { name: "Ladda upp och granska CV" })
    ).toBeDisabled();
  });

  it("har label kopplad till filväljaren och ingen exempel-placeholder", () => {
    render(<CvUploadForm />);
    const input = fileInput();
    expect(input).not.toBeNull();
    expect(input).not.toHaveAttribute("placeholder");
  });

  it("namnfältet renderas med label + hint, utan placeholder (5c)", () => {
    render(<CvUploadForm />);
    const name = screen.getByRole("textbox", { name: "Namn på CV (valfritt)" });
    // Tomt = "ingen människa döpte det här" → servern genererar ett icke-PII-namn (#1060).
    expect(name).toHaveValue("");
    expect(name).not.toHaveAttribute("placeholder");
    expect(
      screen.getByText(
        "Namnet visas i din CV-lista. Lämnar du det tomt döper vi CV:t efter dagens datum."
      )
    ).toBeInTheDocument();
  });

  // #1060: webbläsarens autofyll erbjuder kontoinnehavarens namn på ett fält märkt
  // autoComplete="name" — och skulle därmed skriva personuppgiften rakt in i den
  // okrypterade etikett-kolumnen ändringen finns till för att hålla fri från den.
  // Risken ökade av att fältet numera startar tomt.
  it("namnfältet är INTE autofyllbart som personnamn", () => {
    render(<CvUploadForm />);
    expect(screen.getByRole("textbox", { name: "Namn på CV (valfritt)" })).toHaveAttribute(
      "autocomplete",
      "off"
    );
  });

  // #1060 (Klas 2026-07-26, alternativ 1): auto-läget behåller sitt ett-klick och visar
  // inget namnfält. Servern genererar etiketten; namnbyte sker på /cv.
  it("auto-läget visar inget namnfält (servern genererar etiketten)", () => {
    render(<CvUploadForm autoUpload />);
    expect(
      screen.queryByRole("textbox", { name: "Namn på CV (valfritt)" })
    ).not.toBeInTheDocument();
  });
});

describe("CvUploadForm — utfalls-baserad ruttning (CV-pivot 5c)", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    pushMock.mockReset();
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
  });

  it("Promoted (201) navigerar till det nya CV:ts granskning", async () => {
    const user = userEvent.setup();
    global.fetch = vi.fn().mockResolvedValue(promotedResponse());

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/${RESUME_ID}/granska`)
    );
  });

  it("LeftPending utan personnummer navigerar till staging-granskningen", async () => {
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("ParseNotConfident", 0, false));

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`)
    );
  });

  it("skickar det redigerade namnet som formfält", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn().mockResolvedValue(promotedResponse());
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await user.type(
      screen.getByRole("textbox", { name: "Namn på CV (valfritt)" }),
      "Backend-CV 2026"
    );
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    const body = formDataOfCall(fetchMock, 0);
    expect(body.get("name")).toBe("Backend-CV 2026");
    // Fail-closed: flaggan skickas ALDRIG utan uttryckligt samtycke.
    expect(body.get("personnummerAcknowledged")).toBeNull();
  });

  // #1060: ett ORÖRT fält skickas ALDRIG. Det är den regel som håller det råa filnamnet
  // ute ur etikett-kanalen — masken mot personnummer i filnamn sitter server-side, så ett
  // klient-härlett förslag hade kunnat bära ett personnummer in i handlerns etikett-scan
  // och rest samtyckesdialogen på ett fynd serverns kroppsscan säger inte finns.
  it("orört namnfält skickar inget name-fält alls", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn().mockResolvedValue(promotedResponse());
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    expect(formDataOfCall(fetchMock, 0).get("name")).toBeNull();
  });

  it("auto-läget skickar inget namn (servern genererar det)", async () => {
    const fetchMock = vi.fn().mockResolvedValue(promotedResponse());
    global.fetch = fetchMock;

    render(<CvUploadForm onUploaded={vi.fn()} autoUpload />);
    await selectFile(fileInput());

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    expect(formDataOfCall(fetchMock, 0).get("name")).toBeNull();
  });

  // Samtyckesdialogen är juridiskt bärande (ADR 0114) och dess copy säger "Vi hittade N
  // personnummer i FILEN". Samma orsaks-token kan komma från ett fynd i ETIKETTEN, och då
  // är serverns kroppsscan ren (count = 0) — att resa dialogen då vore ett felrapporterat
  // verdikt och ett samtycke inhämtat på fel premiss.
  it("etikett-fynd (count 0) reser INTE samtyckesdialogen — och rutar inte längre bort från felet", async () => {
    // ÄNDRAT i #1060 PR C (CTO-bind D1.4). Tidigare rutade det här fallet till granskningen.
    // Det var precis loopen: granska-vyn utvärderar etikett-kanalen mot den GENERERADE
    // default:en, så den kan inte säga något om namnet användaren skrev — hon fick beskedet
    // att inget hindrar filen, laddade upp igen med samma namn och blockerades igen.
    //
    // The error belongs on the field that caused it: the user sent a name, and that is the name
    // the server refused.
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 0));

    render(<CvUploadForm />);
    await user.type(
      screen.getByRole("textbox", { name: "Namn på CV (valfritt)" }),
      "CV 811218-9876"
    );
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(
        "Ta bort personnummer ur CV-namnet."
      )
    );
    // Ingen navigation: sidan hon skulle skickats till kan inte besvara det här.
    expect(pushMock).not.toHaveBeenCalled();
    // Och fortfarande ingen samtyckesdialog — kroppsscanen är ren, så en dialog som säger
    // "Vi hittade 0 personnummer i filen" vore ett felrapporterat verdikt (§5) och ett
    // samtycke inhämtat på fel premiss (GDPR art. 7(2)).
    expect(
      screen.queryByText("Filen innehåller ett personnummer")
    ).not.toBeInTheDocument();
    // Fältet är markerat ogiltigt för skärmläsare, inte bara visuellt.
    expect(screen.getByLabelText(/namn/i)).toHaveAttribute("aria-invalid", "true");
    // …och fokus står i fältet vars värde måste ändras. Mekanismen är avsiktligt
    // icke-uppenbar — `showSpinner` avmonterar formuläret under uppladdningen, så en
    // `.focus()` vid anropstillfället hade träffat en avmonterad nod, och en effekt nyckelad
    // ENBART på felet hade fyrat mot samma avmonterade nod och aldrig kört om. Det är
    // `showSpinner` i beroendelistan som får effekten att köra igen när fältet kommer
    // tillbaka. Opinnad skulle den depen "förenklas" bort. `react-hooks/exhaustive-deps`
    // namnger den visserligen (missing dependency) sedan den läses i effektkroppen, men
    // regeln är `warn` och varken pre-commit eller CI kör med `--max-warnings` — inget
    // lint-utfall blir rött. Den här assertionen är det enda som gör en sådan förenkling röd.
    expect(screen.getByLabelText(/namn/i)).toHaveFocus();
  });

  // Declared unreachable on the write path: with no name sent, a clean body scan and this token
  // have no known producer once the preamble cut can no longer mint a personnummer (#1798). This
  // pins only that the flow degrades safely if one appears: it routes on, with no field error.
  it("PersonnummerPresent (count 0) utan skickat namn rutar till granskningen, utan fältfel", async () => {
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 0));

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`)
    );
    expect(screen.queryByText("Ta bort personnummer ur CV-namnet.")).not.toBeInTheDocument();
  });

  it("onUploaded får det sammansatta utfallet + filnamnet i stället för navigation", async () => {
    const user = userEvent.setup();
    const onUploaded = vi.fn();
    global.fetch = vi.fn().mockResolvedValue(promotedResponse());

    render(<CvUploadForm onUploaded={onUploaded} />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() => expect(onUploaded).toHaveBeenCalledTimes(1));
    expect(onUploaded).toHaveBeenCalledWith(
      {
        kind: "promoted",
        resumeId: RESUME_ID,
        parsedResumeId: PARSED_ID,
        isPdf: true,
        canStoreOriginal: true,
        unread: { pages: [], hasOtherPart: false },
      },
      "cv.pdf"
    );
    expect(pushMock).not.toHaveBeenCalled();
  });

  it("hands on what the server could not read of a CV that was saved (#2556)", async () => {
    const user = userEvent.setup();
    const onUploaded = vi.fn();
    const file = { canStoreOriginal: false, unread: { pages: [2], hasOtherPart: false } };
    global.fetch = vi.fn().mockResolvedValue(promotedResponse(file));

    render(<CvUploadForm onUploaded={onUploaded} />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() => expect(onUploaded).toHaveBeenCalledTimes(1));
    expect(onUploaded).toHaveBeenCalledWith(
      { kind: "promoted", resumeId: RESUME_ID, parsedResumeId: PARSED_ID, isPdf: true, ...file },
      "cv.pdf"
    );
  });

  it("autoUpload: filval laddar upp direkt utan submit-klick (ingen submit-rad)", async () => {
    const onUploaded = vi.fn();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("ParseNotConfident", 0, false));

    render(<CvUploadForm onUploaded={onUploaded} autoUpload showHelp={false} />);
    expect(
      screen.queryByRole("button", { name: "Ladda upp och granska CV" })
    ).not.toBeInTheDocument();

    await selectFile(fileInput());

    await waitFor(() => expect(onUploaded).toHaveBeenCalledTimes(1));
    expect(onUploaded).toHaveBeenCalledWith(
      {
        kind: "pending",
        parsedResumeId: PARSED_ID,
        blockReason: "ParseNotConfident",
        personnummerCount: 0,
        personnummerOutsideText: false,
        isPdf: true,
        canStoreOriginal: false,
        unread: { pages: [], hasOtherPart: false },
      },
      "cv.pdf"
    );
    expect(pushMock).not.toHaveBeenCalled();
  });
});

const EARLIER_VERSION = /Det kan också finnas kvar från en tidigare version av filen\. Exportera då CV:t som en ny PDF\./;
const OUTSIDE_TEXT = /Personnumret står utanför CV:ts huvudtext\. Det kan till exempel stå i sidhuvudet eller sidfoten/;

describe("CvUploadForm — personnummer-samtycket (ADR 0114, 5b B6)", () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    pushMock.mockReset();
  });
  afterEach(() => {
    global.fetch = originalFetch;
    vi.restoreAllMocks();
  });

  it("personnummer-fyndet reser dialogen och rutar INTE förrän användaren valt", async () => {
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1));

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    // Dialogen namnger fyndet — utan att rendera värdet (B6 i).
    expect(
      await screen.findByRole("heading", {
        name: "Filen innehåller ett personnummer",
      })
    ).toBeInTheDocument();
    expect(pushMock).not.toHaveBeenCalled();
    // An answer from before the field: nothing is said about where the number stands.
    expect(screen.queryByText(OUTSIDE_TEXT)).not.toBeInTheDocument();
  });

  it("says in the question that the number stands outside the CV's main text", async () => {
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, true, undefined, true));

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveAccessibleDescription(OUTSIDE_TEXT);
    expect(dialog).toHaveAccessibleDescription(EARLIER_VERSION);
  });

  it("says nothing about an earlier version of a Word file", async () => {
    const user = userEvent.setup();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, true, undefined, true));

    render(<CvUploadForm />);
    await selectWordFile(fileInput());
    await submit(user);

    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveAccessibleDescription(OUTSIDE_TEXT);
    expect(dialog).not.toHaveTextContent(EARLIER_VERSION);
  });

  it("says it in the form too, when none of the CV's text was read", async () => {
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, false, undefined, true));

    render(<CvUploadForm onUploaded={vi.fn()} autoUpload showHelp={false} />);
    await selectFile(fileInput());

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(OUTSIDE_TEXT);
    expect(alert).toHaveTextContent(EARLIER_VERSION);
  });

  it("tells the user in the form when a host takes the outcome, because a host never opens the review", async () => {
    const onUploaded = vi.fn();
    global.fetch = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, false));

    render(<CvUploadForm onUploaded={onUploaded} autoUpload showHelp={false} />);
    await selectFile(fileInput());

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Vi hittade ett personnummer i filen och kunde inte läsa CV-texten i den.",
    );
    // It stands in the scan's own text.
    expect(screen.getByRole("alert")).not.toHaveTextContent(OUTSIDE_TEXT);
    expect(onUploaded).not.toHaveBeenCalled();
    expect(pushMock).not.toHaveBeenCalled();
  });

  // The CV's own text was read, so its proposals are there for the host to read.
  it.each([
    { pages: [2], hasOtherPart: false },
    { pages: [], hasOtherPart: true },
  ])("hands a CV with a personnummer to the host when only a part was not read (%o)", async (unread) => {
    const onUploaded = vi.fn();
    const fetchMock = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, false, unread));
    global.fetch = fetchMock;

    render(<CvUploadForm onUploaded={onUploaded} autoUpload showHelp={false} />);
    await selectFile(fileInput());

    await waitFor(() =>
      expect(onUploaded).toHaveBeenCalledWith(
        {
          kind: "pending",
          parsedResumeId: PARSED_ID,
          blockReason: "PersonnummerPresent",
          personnummerCount: 1,
          personnummerOutsideText: false,
          isPdf: true,
          canStoreOriginal: false,
          unread,
        },
        "cv.pdf",
      ),
    );
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("asks nothing about a file that is never stored, and goes to the review", async () => {
    const user = userEvent.setup();
    const fetchMock = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1, false));
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`),
    );
    expect(
      screen.queryByRole("heading", { name: "Filen innehåller ett personnummer" }),
    ).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("samtycke JA re-POST:ar samma fil med personnummerAcknowledged=true och rutar sedan", async () => {
    const user = userEvent.setup();
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(pendingResponse("PersonnummerPresent", 1))
      .mockResolvedValueOnce(pendingResponse("PersonnummerPresent", 1));
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await screen.findByRole("heading", {
      name: "Filen innehåller ett personnummer",
    });
    // Distinkt aktivt opt-in (B6 iii): den specifika knappen, aldrig "OK".
    await user.click(screen.getByRole("button", { name: "Spara filen ändå" }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
    const first = formDataOfCall(fetchMock, 0);
    const second = formDataOfCall(fetchMock, 1);
    expect(first.get("personnummerAcknowledged")).toBeNull();
    expect(second.get("personnummerAcknowledged")).toBe("true");

    // Innehållet befordras aldrig med personnummer (B3) — ruttningen går till
    // granskningen av den NYA parsen (re-POST:en skapade den).
    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`)
    );
  });

  it("samtycke NEJ re-POST:ar INTE och rutar till granskningen av pending-parsen", async () => {
    const user = userEvent.setup();
    const fetchMock = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1));
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await screen.findByRole("heading", {
      name: "Filen innehåller ett personnummer",
    });
    await user.click(screen.getByRole("button", { name: "Spara inte filen" }));

    // Ingen andra POST — avböjt samtycke lagrar ingenting (fail-closed).
    expect(fetchMock).toHaveBeenCalledTimes(1);
    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`)
    );
  });

  it("Escape stänger dialogen som ett NEJ — aldrig ett tyst samtycke", async () => {
    const user = userEvent.setup();
    const fetchMock = vi
      .fn()
      .mockResolvedValue(pendingResponse("PersonnummerPresent", 1));
    global.fetch = fetchMock;

    render(<CvUploadForm />);
    await selectFile(fileInput());
    await submit(user);

    await screen.findByRole("heading", {
      name: "Filen innehåller ett personnummer",
    });
    await user.keyboard("{Escape}");

    expect(fetchMock).toHaveBeenCalledTimes(1);
    await waitFor(() =>
      expect(pushMock).toHaveBeenCalledWith(`/cv/granska/${PARSED_ID}`)
    );
  });
});
