import { useEffect, useRef, useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AdminAccountDetail, AdminAddressedAccount, AdminSelf } from "@/lib/admin/view-models";
import type {
  AdminEmailChangeCancelOutcome,
  AdminEmailChangeReread,
  AdminEmailChangeRequestOutcome,
  AdminEmailChangeState,
  AdminPendingEmailChange,
} from "@/lib/admin/account-email-change";
import type { CodeProof, ReauthRequestResult } from "@/lib/auth/reauth-action-state";
import { accountDetailsSchema, toAccountDetail } from "@/lib/dto/admin-accounts";
import { accountDetails, DELETION_AFTER_04, DELETION_BEFORE_04, DELETION_TIMING, type AccountDeletionState } from "../../../tests/admin/fixtures";
import {
  dismissAdminToast,
  getAdminToastHeld,
  getAdminToastSnapshot,
  showAdminToast,
} from "@/lib/admin/toast-store";
import { AdminToastHost } from "./admin-toast-host";
import {
  AdminAccountPanel,
  type AdminAccountCommand,
  type AdminAccountCommands,
  type AdminAccountDetails,
  type AdminCommandRefusal,
  type AdminLiveAction,
} from "./admin-account-panel";

/** An active account nothing has recorded since the start of recording: neither activity minute is known. */
const ACTIVE: AdminAddressedAccount = {
  id: "a",
  email: "konto.a@example.test",
  role: "user",
  status: "active",
  emailConfirmed: true,
  isSuspended: false,
  registeredAt: "2026-09-28T12:02:00Z",
  applicationCount: 4,
  deletionEarliest: null,
  savedSearchCount: 3,
  resumeCount: 1,
  lastLoginAt: null,
  lastActiveAt: null,
};

/** A pending deletion as the directory reports it: a date, and no counts. */
const PENDING: AdminAccountDetail = {
  ...ACTIVE,
  status: "pendingDeletion",
  deletionEarliest: "2026-10-28",
  applicationCount: null,
  savedSearchCount: null,
  resumeCount: null,
};

/** The signed-in administrator: another account than the one opened, at another address. */
const SELF: AdminSelf = { userId: "admin-id", email: "admin@example.test" };

const NEW = "ny.adress@example.test";
const SPENT = "Koden du skrev in är förbrukad, så du behöver en ny kod när du försöker igen.";
const DELETION_TARGET = "00000000-0000-4000-8000-000000000005";
const DELETION_UNKNOWN = "Det går inte att bekräfta om raderingen schemalades. Läs in kontots status innan du försöker igen.";

/** The directory's actual parser/mapper over the harness endpoint's active or committed-deletion response. */
function readDeletionDetail(committed = false, timing: AccountDeletionState = DELETION_TIMING): AdminAddressedAccount {
  const deletions = new Map<string, typeof DELETION_TIMING>();
  if (committed) deletions.set(DELETION_TARGET, timing);
  const detail = toAccountDetail(accountDetailsSchema.parse(accountDetails(DELETION_TARGET, new Set(), new Map(), deletions, timing)));
  if (detail.email === null) throw new Error("The deletion harness target must have its address.");
  return { ...detail, email: detail.email };
}

/** A change as the backend's 202 or its read answers it; the instants are Swedish time 2026-10-08 14:00 and 10-09 14:00. */
const CHANGE: AdminPendingEmailChange = {
  state: "pending",
  completableFrom: "2026-10-08T12:00:00Z",
  expiresAt: "2026-10-09T12:00:00Z",
};

const ALL_LIVE: ReadonlySet<AdminLiveAction> = new Set([
  "changeEmail",
  "cancelEmailChange",
  "suspend",
  "reinstate",
  "scheduleDeletion",
]);

type RequestCommand = (
  account: AdminAddressedAccount,
  newEmail: string,
  proof: CodeProof,
) => Promise<AdminEmailChangeRequestOutcome>;

const requestCodeMock = vi.fn<() => Promise<ReauthRequestResult>>();
const requestMock = vi.fn<RequestCommand>();
const cancelMock = vi.fn<(account: AdminAddressedAccount) => Promise<AdminEmailChangeCancelOutcome>>();

function commands(
  run: AdminAccountCommands["run"] = async () => null,
  live: ReadonlySet<AdminLiveAction> = ALL_LIVE,
): AdminAccountCommands {
  return {
    live,
    run,
    deletionEarliestIfScheduledNow: "2026-11-03",
    emailChange: { requestCode: requestCodeMock, request: requestMock, cancel: cancelMock, returnPath: "/admin/anvandare" },
  };
}

function loaded(account: AdminAccountDetail | null): AdminAccountDetails {
  return account === null ? { kind: "loading" } : { kind: "loaded", data: account };
}

function renderPanel(
  account: AdminAccountDetail | null,
  onCommand: (account: AdminAddressedAccount, command: AdminAccountCommand) => Promise<AdminCommandRefusal> = async () => null,
  live: ReadonlySet<AdminLiveAction> = ALL_LIVE,
  emailChange: AdminEmailChangeState = { kind: "none" },
) {
  const onClose = vi.fn();
  render(
    <AdminAccountPanel
      account={account}
      details={loaded(account)}
      onClose={onClose}
      commands={commands(onCommand, live)}
      self={SELF}
      emailChange={emailChange}
    />,
  );
  return { onClose };
}

/**
 * The panel as its caller holds it: the caller keeps the pending change a command answered, and marks the account
 * gone when a command says so, as the account page does.
 */
function Harness({
  account = ACTIVE,
  initialChange = { kind: "none" },
  onClose = () => {},
}: {
  readonly account?: AdminAddressedAccount;
  readonly initialChange?: AdminEmailChangeState;
  readonly onClose?: () => void;
}) {
  const [emailChange, setEmailChange] = useState<AdminEmailChangeState>(initialChange);
  const [details, setDetails] = useState<AdminAccountDetails>({ kind: "loaded", data: account });
  const live: AdminAccountCommands = {
    live: ALL_LIVE,
    run: async () => null,
    deletionEarliestIfScheduledNow: "2026-11-03",
    emailChange: {
      requestCode: requestCodeMock,
      request: async (target, newEmail, proof) => {
        const outcome = await requestMock(target, newEmail, proof);
        if (outcome.ok) setEmailChange({ kind: "pending", change: outcome.value });
        else if (outcome.kind === "outcomeUnknown") setEmailChange({ kind: "unknown" });
        if (outcome.after === "gone") setDetails({ kind: "gone" });
        return outcome;
      },
      cancel: async (target) => {
        const outcome = await cancelMock(target);
        if (outcome.kind === "cancelled") setEmailChange({ kind: "none" });
        return outcome;
      },
      returnPath: "/admin/anvandare",
    },
  };
  return (
    <AdminAccountPanel
      account={account}
      details={details}
      onClose={onClose}
      commands={live}
      self={SELF}
      emailChange={emailChange}
    />
  );
}

/** The text a reader sees: a busy label's hidden form is not part of it. */
function shownText(node: Node): string {
  if (node instanceof Element && node.getAttribute("aria-hidden") === "true") return "";
  if (node.nodeType === Node.TEXT_NODE) return node.textContent ?? "";
  return [...node.childNodes].map(shownText).join("");
}

function actionNames() {
  return within(screen.getByRole("region", { name: "Åtgärder" }))
    .getAllByRole("button")
    .map(shownText);
}

type User = ReturnType<typeof userEvent.setup>;

/** Opens the edit form, types the new address and presses Fortsätt; returns the step-up dialog. */
async function continueWith(user: User, typed = NEW) {
  await user.click(screen.getByRole("button", { name: "Ändra e-postadress" }));
  await user.type(screen.getByLabelText("Ny e-postadress"), typed);
  await user.click(screen.getByRole("button", { name: "Fortsätt" }));
  return screen.findByRole("dialog", { name: "Ändra e-postadress" });
}

/** Goes through the step-up and presses its primary, which requests the change. */
async function requestChange(user: User) {
  const dialog = await continueWith(user);
  await user.click(within(dialog).getByRole("button", { name: "Skicka kod" }));
  await user.type(await within(dialog).findByLabelText("Sexsiffrig kod"), "123456");
  await user.click(within(dialog).getByRole("button", { name: "Bekräfta koden" }));
}

async function requestDeletion(user: User, target: AdminAddressedAccount) {
  await user.click(screen.getByRole("button", { name: "Radera konto" }));
  const dialog = await screen.findByRole("dialog", { name: `Radera ${target.email}?` });
  await user.click(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` }));
  await user.type(await within(dialog).findByLabelText(`Kod till ${SELF.email}`), "123456");
  await user.click(within(dialog).getByRole("button", { name: "Radera konto" }));
  const status = await within(screen.getByRole("region", { name: "Åtgärder" })).findByRole("status");
  await waitFor(() => expect(status).toHaveFocus());
  return status;
}

beforeEach(() => {
  requestCodeMock.mockReset();
  requestCodeMock.mockResolvedValue({ ok: true, challengeId: "step-up-challenge" });
  requestMock.mockReset();
  requestMock.mockResolvedValue({ ok: true, value: CHANGE });
  cancelMock.mockReset();
  cancelMock.mockResolvedValue({ kind: "cancelled" });
});

afterEach(() => {
  const toast = getAdminToastSnapshot();
  if (toast !== null) dismissAdminToast(toast.token);
});

describe("AdminAccountPanel (ADR 0150, handoff 10–12)", () => {
  it("renders nothing while no account is open", () => {
    renderPanel(null);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("names the account by its address, shows its facts, and starts on the close button", async () => {
    renderPanel(ACTIVE);

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Användare")).toBeInTheDocument();
    expect(within(dialog).getByText("2026-09-28 14:02")).toBeInTheDocument();
    expect(within(dialog).getByText("Sparade sökningar").nextElementSibling).toHaveTextContent("3");
    expect(within(dialog).getByText("Senast inloggad").nextElementSibling).toHaveTextContent("–");
    expect(within(dialog).queryByText("Adressbyte")).toBeNull();
    await waitFor(() => expect(screen.getByRole("button", { name: "Stäng" })).toHaveFocus());
  });

  it("offers an active account's actions in the handoff's order, the unbuilt ones saying Kommer snart", () => {
    renderPanel(ACTIVE);

    expect(actionNames()).toEqual([
      "Agera som användaren Kommer snart",
      "Ändra e-postadress",
      "Skicka inloggningslänk Kommer snart",
      "Stäng av åtkomst",
      "Radera konto",
      "Radera permanent Kommer snart",
    ]);
    const unbuilt = screen.getByRole("button", { name: "Agera som användaren Kommer snart" });
    expect(unbuilt).toHaveAttribute("aria-disabled", "true");
    expect(unbuilt).not.toBeDisabled();
  });

  it("offers a suspended account its reinstatement instead of its suspension", () => {
    renderPanel({ ...ACTIVE, status: "suspended", isSuspended: true });
    expect(actionNames()).toContain("Återaktivera åtkomst");
    expect(actionNames()).not.toContain("Stäng av åtkomst");
  });

  it("offers a suspended account no address change, and nothing in its place (ADR 0153 D11)", () => {
    renderPanel({ ...ACTIVE, status: "suspended", isSuspended: true });

    expect(actionNames()).toEqual([
      "Agera som användaren Kommer snart",
      "Återaktivera åtkomst",
      "Radera konto",
      "Radera permanent Kommer snart",
    ]);
    expect(within(screen.getByRole("region", { name: "Åtgärder" })).queryByRole("paragraph")).toBeNull();
  });

  it("offers no edit, undo or second deletion to an account already pending deletion", () => {
    renderPanel(PENDING);
    expect(actionNames()).toEqual([
      "Agera som användaren Kommer snart",
      "Stäng av åtkomst",
      "Radera permanent Kommer snart",
    ]);
    expect(screen.queryByRole("button", { name: /Ångra radering/ })).toBeNull();
  });

  it("states a pending deletion's date first, and leaves out the counts it does not know", () => {
    renderPanel(PENDING);

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Under radering")).toBeInTheDocument();
    expect(within(dialog).getByText("Raderas slutgiltigt").nextElementSibling).toHaveTextContent("Tidigast 2026-10-28");
    for (const label of ["Ansökningar", "Sparade sökningar", "CV:n"]) {
      expect(within(dialog).queryByText(label)).toBeNull();
    }
  });

  it("says whether the address is confirmed, and offers an unconfirmed one's marking as Kommer snart", () => {
    // The retired password registration (ADR 0142) left addresses unconfirmed; the current writer never does
    // (AdminAccountsDirectoryTests.The_current_writer_creates_every_account_confirmed), and
    // AdminAccountsDirectoryTests.Email_confirmed_reads_the_column pins that the directory reports the flag.
    renderPanel({ ...ACTIVE, emailConfirmed: false });

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("E-post").nextElementSibling).toHaveTextContent("Ej bekräftad");
    expect(actionNames()).toContain("Markera e-post som bekräftad Kommer snart");
  });

  it("has no actions for an account without a profile, and says what becomes of it", () => {
    renderPanel({
      ...ACTIVE,
      status: "profileMissing",
      registeredAt: null,
      applicationCount: null,
      savedSearchCount: null,
      resumeCount: null,
    });

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Ofullständig")).toBeInTheDocument();
    expect(within(dialog).queryByRole("region", { name: "Åtgärder" })).toBeNull();
    expect(within(dialog).getByText(/tas bort automatiskt/)).toBeInTheDocument();
    expect(within(dialog).getByText("Registrerad").nextElementSibling).toHaveTextContent("Uppgift saknas");
    expect(within(dialog).queryByText("Ansökningar")).toBeNull();
  });

  it("names an unknown value for a screen reader, which skips a lone dash", () => {
    renderPanel(ACTIVE);

    for (const label of ["Senast inloggad", "Senast aktiv"]) {
      const value = screen.getByText(label).nextElementSibling;
      expect(value?.querySelector('[aria-hidden="true"]')).toHaveTextContent("–");
      expect(value?.querySelector(".sr-only")).toHaveTextContent("Uppgift saknas");
    }
  });

  // ADR 0172 D7: a suspension or a pending deletion keeps the minutes recorded before it.
  it.each([
    ["an active account", { ...ACTIVE }],
    ["a suspended account", { ...ACTIVE, status: "suspended" as const, isSuspended: true }],
    ["a pending deletion", { ...PENDING }],
  ])("shows the last login and the last active minute of %s", (_, account) => {
    renderPanel({ ...account, lastLoginAt: "2026-10-17T19:05:00Z", lastActiveAt: "2026-10-17T19:40:00Z" });

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Senast inloggad").nextElementSibling).toHaveTextContent(/^2026-10-17 21:05$/);
    expect(within(dialog).getByText("Senast aktiv").nextElementSibling).toHaveTextContent(/^2026-10-17 21:40$/);
  });

  it("shows the last active minute alone under a session older than the start of recording", () => {
    renderPanel({ ...ACTIVE, lastActiveAt: "2026-10-17T20:15:00Z" });

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Senast inloggad").nextElementSibling).toHaveTextContent("Uppgift saknas");
    expect(within(dialog).getByText("Senast aktiv").nextElementSibling).toHaveTextContent(/^2026-10-17 22:15$/);
  });

  it("shows the row at once and a loading line until the details arrive, then the details", () => {
    const { rerender } = render(
      <AdminAccountPanel account={ACTIVE} details={{ kind: "loading" }} onClose={() => {}} commands={commands()} self={SELF} />,
    );

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByRole("status")).toHaveTextContent("Hämtar kontots uppgifter…");
    expect(within(dialog).queryByRole("region", { name: "Åtgärder" })).toBeNull();

    rerender(
      <AdminAccountPanel account={ACTIVE} details={loaded(ACTIVE)} onClose={() => {}} commands={commands()} self={SELF} />,
    );
    expect(within(dialog).queryByRole("status")).toBeNull();
    expect(within(dialog).getByRole("region", { name: "Åtgärder" })).toBeInTheDocument();
  });

  it("shows the failure its caller words in place of the details, with the retry it offers", async () => {
    const onRetry = vi.fn();
    render(
      <AdminAccountPanel
        account={ACTIVE}
        details={{ kind: "failed", message: "Kontots uppgifter kunde inte hämtas. Försök igen om en stund.", recovery: "retry" }}
        onClose={() => {}}
        commands={commands()}
        onRetry={onRetry}
      />,
    );

    expect(screen.getByRole("alert")).toHaveTextContent("Kontots uppgifter kunde inte hämtas.");
    expect(screen.queryByRole("region", { name: "Åtgärder" })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Försök igen" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it("offers a sign-in link instead of a retry when the session has ended", () => {
    render(
      <AdminAccountPanel
        account={ACTIVE}
        details={{ kind: "failed", message: "Du är inte inloggad längre. Logga in och försök igen.", recovery: "signIn" }}
        onClose={() => {}}
        onRetry={() => {}}
      />,
    );

    expect(screen.getByRole("link", { name: "Logga in" })).toHaveAttribute("href", "/logga-in");
    expect(screen.queryByRole("button", { name: "Försök igen" })).toBeNull();
  });

  it("names an account that no longer exists by its address alone", () => {
    render(<AdminAccountPanel account={ACTIVE} details={{ kind: "gone" }} onClose={() => {}} />);

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Kontot finns inte längre.");
    expect(within(dialog).queryByText("Aktiv")).toBeNull();
    expect(within(dialog).queryByText("Användare")).toBeNull();
  });

  it("returns focus to the caller's fallback when the row that opened it has gone", async () => {
    let removeOpener: () => void = () => {};
    function Opener({ expose }: { readonly expose: (remove: () => void) => void }) {
      const [account, setAccount] = useState<AdminAccountDetail | null>(null);
      const [opener, setOpener] = useState(true);
      const fallback = useRef<HTMLDivElement>(null);
      useEffect(() => expose(() => setOpener(false)), [expose]);
      return (
        <>
          <div ref={fallback} tabIndex={-1} data-testid="fallback" />
          {opener ? (
            <button type="button" onClick={() => setAccount(ACTIVE)}>
              Öppna
            </button>
          ) : null}
          <AdminAccountPanel
            account={account}
            details={loaded(account)}
            onClose={() => setAccount(null)}
            fallbackFocus={() => fallback.current}
          />
        </>
      );
    }
    render(<Opener expose={(remove) => (removeOpener = remove)} />);

    await userEvent.click(screen.getByRole("button", { name: "Öppna" }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Stäng" })).toHaveFocus());
    act(() => removeOpener());
    await userEvent.keyboard("{Escape}");

    await waitFor(() => expect(screen.getByTestId("fallback")).toHaveFocus());
  });

  it("offers every action as Kommer snart where no command is built", () => {
    render(<AdminAccountPanel account={ACTIVE} details={loaded(ACTIVE)} onClose={() => {}} self={SELF} />);

    expect(actionNames().every((name) => name.endsWith("Kommer snart"))).toBe(true);
  });

  it("offers an action as Kommer snart when it is named live without the command that runs it (ADR 0150 D4)", () => {
    // A caller that marks the action live but supplies neither access nor direct command cannot run it.
    render(
      <AdminAccountPanel
        account={ACTIVE}
        details={loaded(ACTIVE)}
        onClose={() => {}}
        self={SELF}
        commands={{ ...commands(), run: undefined, deletionEarliestIfScheduledNow: undefined }}
      />,
    );

    expect(actionNames()).toEqual([
      "Agera som användaren Kommer snart",
      "Ändra e-postadress",
      "Skicka inloggningslänk Kommer snart",
      "Stäng av åtkomst Kommer snart",
      "Radera konto Kommer snart",
      "Radera permanent Kommer snart",
    ]);
  });

  it("names an account without an address as unknown and offers it no action, should one ever exist", () => {
    // Declared unreachable: every writer of an account in src stores an address (account creation and the
    // address swap). Identity's column is nullable all the same, so this pins only that the read side
    // degrades safely.
    const unnamed: AdminAccountDetail = { ...ACTIVE, email: null };
    render(<AdminAccountPanel account={unnamed} details={loaded(unnamed)} onClose={() => {}} commands={commands()} />);

    expect(screen.getByRole("dialog", { name: "Uppgift saknas" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Åtgärder" })).toBeNull();
    expect(screen.getByText("Kontot har ingen e-postadress.")).toBeInTheDocument();
  });

  it("renders an action as Kommer snart when it is not live, and pressing it does nothing", async () => {
    const onCommand = vi.fn(async () => null);
    renderPanel(ACTIVE, onCommand, new Set());

    const suspend = screen.getByRole("button", { name: "Stäng av åtkomst Kommer snart" });
    await userEvent.click(suspend);
    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(onCommand).not.toHaveBeenCalled();
  });

  it("suspends only after a confirmation that starts on Avbryt, then confirms with a receipt", async () => {
    const onCommand = vi.fn(async () => null);
    renderPanel(ACTIVE, onCommand);

    await userEvent.click(screen.getByRole("button", { name: "Stäng av åtkomst" }));
    const confirm = screen.getByRole("alertdialog", { name: "Stäng av åtkomsten för konto.a@example.test?" });
    await waitFor(() => expect(within(confirm).getByRole("button", { name: "Avbryt" })).toHaveFocus());
    expect(onCommand).not.toHaveBeenCalled();

    await userEvent.click(within(confirm).getByRole("button", { name: "Stäng av åtkomst" }));
    expect(onCommand).toHaveBeenCalledWith(ACTIVE, { kind: "suspend" });
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    expect(getAdminToastSnapshot()?.message).toBe("Åtkomsten för konto.a@example.test är avstängd.");
  });

  it("keeps the confirmation open with the refusal when the command is refused, and shows no receipt", async () => {
    renderPanel(ACTIVE, async () => "Du kan inte göra det med ditt eget konto.");

    await userEvent.click(screen.getByRole("button", { name: "Radera konto" }));
    const confirm = screen.getByRole("alertdialog", { name: "Radera konto.a@example.test?" });
    expect(confirm).toHaveTextContent("raderas slutgiltigt tidigast 3 nov. 2026");
    await userEvent.click(within(confirm).getByRole("button", { name: "Radera konto" }));

    expect(await within(confirm).findByRole("alert")).toHaveTextContent("Du kan inte göra det med ditt eget konto.");
    expect(screen.getByRole("alertdialog")).toBeInTheDocument();
    expect(getAdminToastSnapshot()).toBeNull();
  });

  it("leaves edit mode on Escape without closing the panel, and returns to the button that opened it", async () => {
    const { onClose } = renderPanel(ACTIVE);

    await userEvent.click(screen.getByRole("button", { name: "Ändra e-postadress" }));
    await waitFor(() => expect(screen.getByLabelText("Ny e-postadress")).toHaveFocus());
    await userEvent.keyboard("{Escape}");

    expect(screen.queryByLabelText("Ny e-postadress")).toBeNull();
    expect(onClose).not.toHaveBeenCalled();
    await waitFor(() => expect(screen.getByRole("button", { name: "Ändra e-postadress" })).toHaveFocus());

    await userEvent.keyboard("{Escape}");
    expect(onClose).toHaveBeenCalled();
  });

  it("stays open when the pointer goes down on the receipt toast, and closes on any other outside press", async () => {
    const onClose = vi.fn();
    render(
      <>
        <AdminAccountPanel account={ACTIVE} details={loaded(ACTIVE)} onClose={onClose} commands={commands()} self={SELF} />
        <AdminToastHost />
      </>,
    );
    act(() => {
      showAdminToast("konto.a@example.test är suspenderat.");
    });
    // Radix arms its outside-press listener one task after the dialog opens.
    await act(() => new Promise((resolve) => setTimeout(resolve, 0)));

    // The open dialog sets pointer-events: none on the body, and jsdom does not load the stylesheet
    // that gives the toast its own back.
    const user = userEvent.setup({ pointerEventsCheck: 0 });
    await user.click(screen.getByRole("button", { name: "Stäng meddelandet" }));
    expect(getAdminToastSnapshot()).toBeNull();
    expect(onClose).not.toHaveBeenCalled();
    fireEvent.pointerDown(document.body);
    fireEvent.click(document.body);
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
  });

  it("returns focus to the action that opened a confirmation the reader cancelled", async () => {
    renderPanel(ACTIVE);

    const suspend = screen.getByRole("button", { name: "Stäng av åtkomst" });
    await userEvent.click(suspend);
    await userEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Avbryt" }));

    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    await waitFor(() => expect(screen.getByRole("button", { name: "Stäng av åtkomst" })).toHaveFocus());
  });

  it("closes only the deletion code dialog on the first Escape and the panel on the next, without requesting or scheduling", async () => {
    const timing = {
      deletedAt: "2026-10-08T12:00:00Z",
      eligibleAt: "2026-11-07T12:00:00Z",
      scheduledRunAt: "2026-11-08T04:00:00Z",
    };
    const target: AdminAddressedAccount = { ...ACTIVE, deletionPreview: timing };
    const run = vi.fn<NonNullable<AdminAccountCommands["deletion"]>["run"]>();
    run.mockResolvedValue({ ok: true, value: { userId: target.id, ...timing } });
    const onClose = vi.fn();
    const user = userEvent.setup();
    render(<AdminAccountPanel account={target} details={loaded(target)} onClose={onClose} self={SELF}
      commands={{ ...commands(), deletion: { readPreview: async () => loaded(target), requestCode: requestCodeMock, run, returnPath: "/admin/anvandare" } }} />);
    const trigger = screen.getByRole("button", { name: "Radera konto" });
    await user.click(trigger);
    const child = await screen.findByRole("dialog", { name: `Radera ${ACTIVE.email}?` });
    expect(child).toBeVisible();

    await user.keyboard("{Escape}");

    await waitFor(() => expect(screen.queryByRole("dialog", { name: `Radera ${ACTIVE.email}?` })).toBeNull());
    expect(screen.getByRole("dialog", { name: ACTIVE.email! })).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();
    await waitFor(() => expect(trigger).toHaveFocus());

    await user.keyboard("{Escape}");

    expect(onClose).toHaveBeenCalledTimes(1);
    expect(requestCodeMock).not.toHaveBeenCalled();
    expect(run).not.toHaveBeenCalled();
  });

  it("fences unknown deletion across a stale wrapper, failed reread and close/reopen until a fresh committed detail is read", async () => {
    const target = readDeletionDetail();
    const run = vi.fn<NonNullable<AdminAccountCommands["deletion"]>["run"]>();
    run.mockResolvedValue({ ok: false, kind: "outcomeUnknown", error: DELETION_UNKNOWN });
    let answerRetry: (answer: AdminAccountDetails) => void = () => {};
    const onRetry = vi.fn(() => new Promise<AdminAccountDetails>((resolve) => { answerRetry = resolve; }));
    const live = { ...commands(), deletion: { readPreview: async () => loaded(target), requestCode: requestCodeMock, run, returnPath: "/admin/anvandare" } };
    const props = { onClose: vi.fn(), self: SELF, commands: live, onRetry };
    const { rerender } = render(<AdminAccountPanel {...props} account={target} details={loaded(target)} />);
    const user = userEvent.setup();

    expect(await requestDeletion(user, target)).toHaveTextContent(DELETION_UNKNOWN);
    const trigger = screen.getByRole("button", { name: "Radera konto" });
    expect(trigger).toBeDisabled();
    await user.click(trigger);
    expect(screen.queryByRole("dialog", { name: `Radera ${target.email}?` })).toBeNull();
    expect(requestCodeMock).toHaveBeenCalledTimes(1);
    expect(run).toHaveBeenCalledExactlyOnceWith(target, { challengeId: "step-up-challenge", code: "123456" });

    // A new state wrapper carrying the old successful read is not a fresh account read.
    rerender(<AdminAccountPanel {...props} account={target} details={loaded(target)} />);
    expect(trigger).toBeDisabled();
    await user.click(screen.getByRole("button", { name: "Läs in kontots status" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(trigger).toBeDisabled();
    rerender(<AdminAccountPanel {...props} account={target} details={{ kind: "loading" }} />);
    const failed: AdminAccountDetails = { kind: "failed", message: "Kontot kunde inte hämtas.", recovery: "retry" };
    rerender(<AdminAccountPanel {...props} account={target}
      details={failed} />);
    await act(async () => answerRetry(failed));
    expect(screen.queryByRole("button", { name: "Radera konto" })).toBeNull();
    expect(run).toHaveBeenCalledTimes(1);

    rerender(<AdminAccountPanel {...props} account={null} details={loaded(target)} />);
    rerender(<AdminAccountPanel {...props} account={target} details={loaded(target)} />);
    expect(screen.getByRole("button", { name: "Radera konto" })).toBeDisabled();
    expect(within(screen.getByRole("region", { name: "Åtgärder" })).getByRole("status")).toHaveTextContent(DELETION_UNKNOWN);
    expect(screen.getByRole("button", { name: "Läs in kontots status" })).toBeInTheDocument();

    const committed = readDeletionDetail(true);
    expect(committed.status).toBe("pendingDeletion");
    expect(committed.deletionPreview).toBeNull();
    rerender(<AdminAccountPanel {...props} account={target} details={loaded(committed)} />);
    expect(screen.getByRole("button", { name: "Läs in kontots status" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Läs in kontots status" }));
    expect(onRetry).toHaveBeenCalledTimes(2);
    await act(async () => answerRetry(loaded(committed)));
    expect(screen.getByText("Under radering", { exact: true })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Radera konto" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Läs in kontots status" })).toBeNull();
    expect(requestCodeMock).toHaveBeenCalledTimes(1);
    expect(run).toHaveBeenCalledTimes(1);
  });

  it("unlocks after a fresh active read of an unknown-before-commit result without replaying deletion", async () => {
    const target = readDeletionDetail();
    const run = vi.fn<NonNullable<AdminAccountCommands["deletion"]>["run"]>();
    run.mockResolvedValue({ ok: false, kind: "outcomeUnknown", error: DELETION_UNKNOWN });
    let answerRetry: (answer: AdminAccountDetails) => void = () => {};
    const onRetry = vi.fn(() => new Promise<AdminAccountDetails>((resolve) => { answerRetry = resolve; }));
    const props = { account: target, onClose: vi.fn(), self: SELF, onRetry,
      commands: { ...commands(), deletion: { readPreview: async () => loaded(target), requestCode: requestCodeMock, run, returnPath: "/admin/anvandare" } } };
    const { rerender } = render(<AdminAccountPanel {...props} details={loaded(target)} />);
    const user = userEvent.setup();
    await requestDeletion(user, target);
    expect(screen.getByRole("button", { name: "Radera konto" })).toBeDisabled();
    await user.click(screen.getByRole("button", { name: "Läs in kontots status" }));
    expect(onRetry).toHaveBeenCalledTimes(1);

    const fresh = readDeletionDetail();
    expect(fresh.status).toBe("active");
    expect(fresh.deletionPreview).toEqual(DELETION_TIMING);
    rerender(<AdminAccountPanel {...props} details={loaded(fresh)} />);
    expect(screen.getByRole("button", { name: "Radera konto" })).toBeDisabled();
    expect(run).toHaveBeenCalledTimes(1);
    await act(async () => answerRetry(loaded(fresh)));
    expect(screen.getByRole("button", { name: "Radera konto" })).toBeEnabled();
    expect(screen.queryByRole("button", { name: "Läs in kontots status" })).toBeNull();
    expect(run).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole("button", { name: "Radera konto" }));
    const dialog = await screen.findByRole("dialog", { name: `Radera ${target.email}?` });
    expect(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` })).toBeEnabled();
    expect(requestCodeMock).toHaveBeenCalledTimes(1);
    expect(run).toHaveBeenCalledTimes(1);
    await user.keyboard("{Escape}");
  });

  it("keeps unknown deletion fenced when an ordinary parent read publishes a new active object before an explicit reread succeeds", async () => {
    const target = readDeletionDetail();
    const run = vi.fn<NonNullable<AdminAccountCommands["deletion"]>["run"]>()
      .mockResolvedValue({ ok: false, kind: "outcomeUnknown", error: DELETION_UNKNOWN });
    let answerRetry: (answer: AdminAccountDetails) => void = () => {};
    const onRetry = vi.fn(() => new Promise<AdminAccountDetails>((resolve) => { answerRetry = resolve; }));
    const props = { account: target, onClose: vi.fn(), self: SELF, onRetry,
      commands: { ...commands(), deletion: { readPreview: async () => loaded(target), requestCode: requestCodeMock, run, returnPath: "/admin/anvandare" } } };
    const { rerender } = render(<AdminAccountPanel {...props} details={loaded(target)} />);
    const user = userEvent.setup();
    await requestDeletion(user, target);

    // The BFF parser creates a new object even when an older read returns the same server facts.
    const older = readDeletionDetail();
    expect(older).not.toBe(target);
    expect(older.status).toBe("active");
    rerender(<AdminAccountPanel {...props} details={loaded(older)} />);
    const trigger = screen.getByRole("button", { name: "Radera konto" });
    expect(trigger).toBeDisabled();
    await user.click(trigger);
    expect(onRetry).not.toHaveBeenCalled();
    expect(screen.queryByRole("dialog", { name: `Radera ${target.email}?` })).toBeNull();
    expect(requestCodeMock).toHaveBeenCalledTimes(1);
    expect(run).toHaveBeenCalledExactlyOnceWith(target, { challengeId: "step-up-challenge", code: "123456" });

    await user.click(screen.getByRole("button", { name: "Läs in kontots status" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    const fresh = readDeletionDetail();
    try {
      rerender(<AdminAccountPanel {...props} details={loaded(fresh)} />);
      expect(trigger).toBeDisabled();
      expect(requestCodeMock).toHaveBeenCalledTimes(1);
      expect(run).toHaveBeenCalledTimes(1);
    } finally {
      await act(async () => answerRetry(loaded(fresh)));
    }
    expect(trigger).toBeEnabled();
    expect(screen.queryByRole("button", { name: "Läs in kontots status" })).toBeNull();
    expect(run).toHaveBeenCalledTimes(1);
  });

  it("names a direct command while it runs, then publishes its receipt and moves focus to the title", async () => {
    let settle: (refusal: AdminCommandRefusal) => void = () => {};
    renderPanel({ ...ACTIVE, status: "suspended", isSuspended: true }, () => new Promise((resolve) => (settle = resolve)));

    await userEvent.click(screen.getByRole("button", { name: "Återaktivera åtkomst" }));
    expect(screen.getByRole("button", { name: "Återaktiverar…" })).toBeDisabled();

    settle(null);
    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
    expect(getAdminToastSnapshot()?.message).toBe("Åtkomsten för konto.a@example.test är återaktiverad. Kontoägaren behöver logga in igen.");
  });

  it("holds the receipt's clock while it is open, and lets it go when it closes", () => {
    const { rerender } = render(
      <AdminAccountPanel account={ACTIVE} details={loaded(ACTIVE)} onClose={() => {}} commands={commands()} />,
    );
    expect(getAdminToastHeld()).toBe(true);

    rerender(<AdminAccountPanel account={null} details={loaded(null)} onClose={() => {}} commands={commands()} />);
    expect(getAdminToastHeld()).toBe(false);
  });

  it("focuses a direct command's real refusal in Åtgärder without publishing a success receipt (#1994)", async () => {
    const account = { ...ACTIVE, status: "suspended" as const, isSuspended: true };
    const refusal = "Kontots åtkomst är redan återaktiverad.";
    let settle: (result: AdminCommandRefusal) => void = () => {};
    const command = vi.fn(() => new Promise<AdminCommandRefusal>((resolve) => (settle = resolve)));
    renderPanel(account, command);

    await userEvent.click(screen.getByRole("button", { name: "Återaktivera åtkomst" }));
    expect(command).toHaveBeenCalledExactlyOnceWith(account, { kind: "reinstate" });
    expect(screen.getByRole("button", { name: "Återaktiverar…" })).toBeDisabled();
    await act(async () => settle(refusal));

    const alert = await within(screen.getByRole("region", { name: "Åtgärder" })).findByRole("alert");
    expect(alert).toHaveTextContent(refusal);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(getAdminToastSnapshot()).toBeNull();
  });
});

describe("AdminAccountPanel — fresh deletion preview (#1977)", () => {
  type PreviewRead = NonNullable<AdminAccountCommands["deletion"]>["readPreview"];
  type Delete = NonNullable<AdminAccountCommands["deletion"]>["run"];

  function props(target: AdminAddressedAccount, readPreview: PreviewRead, run: Delete = vi.fn<Delete>()) {
    return { account: target, details: loaded(target), onClose: vi.fn(), self: SELF,
      commands: { ...commands(), deletion: { readPreview, requestCode: requestCodeMock, run, returnPath: "/admin/anvandare" } } };
  }

  async function openDeletion(user: User, email = "konto.e@example.test") {
    await user.click(screen.getByRole("button", { name: "Radera konto" }));
    return screen.findByRole("dialog", { name: `Radera ${email}?` });
  }

  it("waits for the same target's fresh server calculation instead of using the panel's pre-04 snapshot", async () => {
    const target = readDeletionDetail(false, DELETION_BEFORE_04);
    const fresh = readDeletionDetail(false, DELETION_AFTER_04);
    const read = vi.fn<PreviewRead>();
    let resolve: (value: AdminAccountDetails) => void = () => {};
    read.mockImplementation(() => new Promise((answer) => { resolve = answer; }));
    const run = vi.fn<Delete>();
    render(<AdminAccountPanel {...props(target, read, run)} />);
    const user = userEvent.setup();
    const dialog = await openDeletion(user);
    const send = within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` });
    expect(send).toBeDisabled();
    expect(dialog).toHaveAccessibleDescription(/Läser in kontots aktuella status/);
    fireEvent.submit(send.closest("form")!);
    expect(requestCodeMock).not.toHaveBeenCalled();
    expect(read).toHaveBeenCalledExactlyOnceWith(target, expect.any(AbortSignal));

    await act(async () => resolve(loaded(fresh)));

    expect(send).toBeEnabled();
    expect(dialog).toHaveAccessibleDescription(/beräknades av servern 2026-10-08 06:01/);
    expect(dialog).toHaveAccessibleDescription(/2026-11-08 05:00/);
    expect(dialog).not.toHaveAccessibleDescription(/2026-11-07 05:00/);
    expect(dialog).toHaveAccessibleDescription(/efter din bekräftelsekod/);
    expect(dialog).toHaveAccessibleDescription(/de faktiska tiderna visas i kontots uppgifter/);
    expect(run).not.toHaveBeenCalled();
  });

  it("freezes the labelled calculation through the inbox wait and uses the fresh target plus actual committed receipt", async () => {
    const target = readDeletionDetail(false, DELETION_BEFORE_04);
    const fresh = readDeletionDetail(false, DELETION_BEFORE_04);
    const read = vi.fn<PreviewRead>().mockResolvedValue(loaded(fresh));
    const run = vi.fn<Delete>().mockResolvedValue({ ok: true, value: { userId: target.id, ...DELETION_AFTER_04 } });
    const initial = props(target, read, run);
    const { rerender } = render(<AdminAccountPanel {...initial} />);
    const user = userEvent.setup();
    const dialog = await openDeletion(user);
    await waitFor(() => expect(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` })).toBeEnabled());
    await user.click(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` }));
    const code = await within(dialog).findByLabelText(`Kod till ${SELF.email}`);
    // The injected server clock advances during the inbox wait; a recreated command object is no new opening.
    read.mockResolvedValue(loaded(readDeletionDetail(false, DELETION_AFTER_04)));
    rerender(<AdminAccountPanel {...initial} commands={{ ...initial.commands, deletion: { ...initial.commands.deletion } }} />);
    expect(read).toHaveBeenCalledTimes(1);
    expect(dialog).toHaveAccessibleDescription(/beräknades av servern 2026-10-08 05:59/);
    expect(dialog).toHaveAccessibleDescription(/2026-11-07 05:00/);
    await user.type(code, "123456");
    await user.click(within(dialog).getByRole("button", { name: "Radera konto" }));

    await waitFor(() => expect(run).toHaveBeenCalledExactlyOnceWith(fresh, { challengeId: "step-up-challenge", code: "123456" }));
    expect(run.mock.calls[0]?.[0]).toBe(fresh);
    const status = await within(screen.getByRole("region", { name: "Åtgärder" })).findByRole("status");
    expect(status).toHaveTextContent(`Radering av ${fresh.email}`);
    expect(status).toHaveTextContent("schemalagd 2026-10-08 06:01");
    expect(status).toHaveTextContent("Åtkomsten är spärrad.");
    expect(status).not.toHaveTextContent(/Respiten slutar|Första planerade körning|Raderingen är ännu inte genomförd|2026-11-07|2026-11-08/);
    await waitFor(() => expect(status).toHaveFocus());
  });

  it.each(["failed", "pending", "gone"] as const)("rereads on reopen and keeps a retained inbox proof disabled after a %s answer", async (answer) => {
    const target = readDeletionDetail(false, DELETION_BEFORE_04);
    const read = vi.fn<PreviewRead>().mockResolvedValueOnce(loaded(target));
    const failure: AdminAccountDetails = answer === "failed"
      ? { kind: "failed", message: "Kontots uppgifter kunde inte hämtas.", recovery: "retry" }
      : answer === "pending" ? loaded(readDeletionDetail(true)) : { kind: "gone" };
    read.mockResolvedValueOnce(failure);
    const run = vi.fn<Delete>();
    render(<AdminAccountPanel {...props(target, read, run)} />);
    const user = userEvent.setup();
    const dialog = await openDeletion(user);
    await waitFor(() => expect(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` })).toBeEnabled());
    await user.click(within(dialog).getByRole("button", { name: `Skicka kod till ${SELF.email}` }));
    await within(dialog).findByLabelText(`Kod till ${SELF.email}`);
    await user.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog", { name: `Radera ${target.email}?` })).toBeNull());
    const reopened = await openDeletion(user);
    const alert = await within(reopened).findByRole("alert");
    await waitFor(() => expect(alert).toHaveFocus());
    expect(read).toHaveBeenCalledTimes(2);
    expect(within(reopened).getByLabelText(`Kod till ${SELF.email}`)).toBeDisabled();
    const confirm = within(reopened).getByRole("button", { name: "Radera konto" });
    expect(confirm).toBeDisabled();
    fireEvent.submit(confirm.closest("form")!);
    expect(requestCodeMock).toHaveBeenCalledTimes(1);
    expect(run).not.toHaveBeenCalled();
    await user.keyboard("{Escape}");
  });

  it("aborts closed and switched-target reads and discards their late successful answers", async () => {
    const target = readDeletionDetail(false, DELETION_BEFORE_04);
    const read = vi.fn<PreviewRead>();
    const answers: ((value: AdminAccountDetails) => void)[] = [];
    read.mockImplementation(() => new Promise((resolve) => { answers.push(resolve); }));
    const run = vi.fn<Delete>();
    const initial = props(target, read, run);
    const { rerender } = render(<AdminAccountPanel {...initial} />);
    const user = userEvent.setup();
    await openDeletion(user);
    const firstSignal = read.mock.calls[0]?.[1];
    await user.keyboard("{Escape}");
    await waitFor(() => expect(firstSignal?.aborted).toBe(true));
    const reopened = await openDeletion(user);
    await act(async () => answers[0]?.(loaded(readDeletionDetail(false, DELETION_AFTER_04))));
    expect(within(reopened).getByRole("button", { name: `Skicka kod till ${SELF.email}` })).toBeDisabled();
    const secondSignal = read.mock.calls[1]?.[1];
    const other = toAccountDetail(accountDetailsSchema.parse(accountDetails("00000000-0000-4000-8000-000000000002")));
    rerender(<AdminAccountPanel {...initial} account={other} details={loaded(other)} />);
    await waitFor(() => expect(secondSignal?.aborted).toBe(true));
    await act(async () => answers[1]?.(loaded(readDeletionDetail(false, DELETION_AFTER_04))));
    expect(screen.queryByRole("dialog", { name: `Radera ${target.email}?` })).toBeNull();
    expect(screen.getByRole("dialog", { name: other.email! })).toBeInTheDocument();
    expect(requestCodeMock).not.toHaveBeenCalled();
    expect(run).not.toHaveBeenCalled();
  });
});

describe("AdminAccountPanel — an administrator account's address (#1975, design-reviewer item 1)", () => {
  it("offers no address change for an administrator account, and says so where it would stand", () => {
    // A second Admin holder: produced by IdempotentAdminRoleSeeder before #2006; AdminBootstrapHolderTests.The_bootstrap_never_grants_the_configured_address_s_next_holder_while_the_role_has_one pins that today's seeder does not.
    renderPanel({ ...ACTIVE, role: "admin" });

    expect(actionNames()).not.toContain("Ändra e-postadress");
    const region = screen.getByRole("region", { name: "Åtgärder" });
    expect(within(region).getByText("Adressen på ett administratörskonto byts inte här.")).toHaveClass(
      "jp-adminpanel__note",
    );
    expect(within(region).queryByText(/Mina sidor/)).toBeNull();
    // Not the disabled form D2 keeps for what is not built: this is refused by design, so no button stands there.
    expect(within(region).queryByRole("button", { name: /e-postadress/ })).toBeNull();
  });

  it("points the administrator's own account to Mina sidor, telling it by its id", () => {
    renderPanel({ ...ACTIVE, id: SELF.userId, email: SELF.email, role: "admin" });

    expect(
      within(screen.getByRole("region", { name: "Åtgärder" })).getByText(
        "Adressen på ett administratörskonto byts inte här. Byt din på Mina sidor.",
      ),
    ).toBeInTheDocument();
  });

  it("never takes another account at the administrator's address for the administrator's own", () => {
    // An address is no identity (#1975 C-1): only the id says whose account it is.
    renderPanel({ ...ACTIVE, email: SELF.email.toUpperCase() });

    expect(actionNames()).toContain("Ändra e-postadress");
    expect(screen.queryByText(/Mina sidor/)).toBeNull();
  });

  it("takes the administrator's own id for their own account, whatever role and address the row shows", () => {
    // The backend refuses the administrator's own account by its id as well (`AdministratorTarget`).
    renderPanel({ ...ACTIVE, id: SELF.userId.toUpperCase() });

    expect(actionNames()).not.toContain("Ändra e-postadress");
    expect(screen.getByText(/Byt din på Mina sidor\./)).toBeInTheDocument();
  });
});

describe("AdminAccountPanel — a pending address change (#1975, design-reviewer items 2 and 6)", () => {
  it("states a pending change as a fact, with both instants, and offers its cancel in place of a second request", () => {
    renderPanel(ACTIVE, undefined, ALL_LIVE, { kind: "pending", change: CHANGE });

    const dialog = screen.getByRole("dialog", { name: "konto.a@example.test" });
    expect(within(dialog).getByText("Adressbyte").nextElementSibling).toHaveTextContent(
      "Väntar på kontoägaren. Koden kan användas från 2026-10-08 14:00 till 2026-10-09 14:00.",
    );
    expect(actionNames()).toContain("Avbryt adressbytet");
    expect(actionNames()).not.toContain("Ändra e-postadress");
    const cancel = screen.getByRole("button", { name: "Avbryt adressbytet" });
    expect(cancel).toHaveClass("jp-btn--secondary");
    expect(cancel).not.toHaveClass("jp-btn--danger");
  });

  it("says a change whose code was entered wrongly too often cannot be used, and when it lapses", () => {
    renderPanel(ACTIVE, undefined, ALL_LIVE, { kind: "pending", change: { ...CHANGE, state: "codeBurned" } });

    expect(screen.getByText("Adressbyte").nextElementSibling).toHaveTextContent(
      "Koden har skrivits fel för många gånger och kan inte användas. Bytet upphör 2026-10-09 14:00.",
    );
    expect(actionNames()).toContain("Avbryt adressbytet");
  });

  it("says it cannot tell whether a change is pending when the read failed, and offers a retry in place of the request and the cancel", async () => {
    const retry = vi.fn(() => new Promise<AdminEmailChangeReread>(() => {}));
    render(
      <AdminAccountPanel
        account={ACTIVE}
        details={loaded(ACTIVE)}
        onClose={() => {}}
        commands={commands()}
        self={SELF}
        emailChange={{ kind: "unknown" }}
        onRetryEmailChange={retry}
      />,
    );

    const row = screen.getByText("Adressbyte").nextElementSibling;
    expect(row?.querySelector(".sr-only")).toHaveTextContent("Uppgift saknas");
    expect(actionNames()).not.toContain("Ändra e-postadress");
    expect(actionNames()).not.toContain("Avbryt adressbytet");
    const region = screen.getByRole("region", { name: "Åtgärder" });
    expect(within(region).getByText("Det går inte att se om ett adressbyte väntar.")).toHaveClass("jp-adminpanel__note");
    const again = within(region).getByRole("button", { name: "Försök igen" });
    expect(again).toHaveClass("jp-btn", "jp-btn--secondary", "jp-btn--sm");
    expect(again).toHaveAccessibleDescription("Det går inte att se om ett adressbyte väntar.");

    await userEvent.click(again);
    expect(retry).toHaveBeenCalledTimes(1);
  });

  it("names the read while it runs, keeps focus on it, and reads once however often it is pressed", async () => {
    const retry = vi.fn(() => new Promise<AdminEmailChangeReread>(() => {}));
    render(
      <AdminAccountPanel
        account={ACTIVE}
        details={loaded(ACTIVE)}
        onClose={() => {}}
        commands={commands()}
        self={SELF}
        emailChange={{ kind: "unknown" }}
        onRetryEmailChange={retry}
      />,
    );

    const again = screen.getByRole("button", { name: "Försök igen" });
    await userEvent.click(again);

    expect(again).toHaveAccessibleName("Hämtar…");
    expect(again).toHaveAttribute("aria-disabled", "true");
    expect(again).toHaveFocus();
    await userEvent.click(again);
    await userEvent.keyboard("{Enter}");
    expect(retry).toHaveBeenCalledTimes(1);
  });

  async function rereadAnswering(account: AdminAccountDetail, answer: AdminEmailChangeReread) {
    let settle: (answer: AdminEmailChangeReread) => void = () => {};
    const props = {
      account,
      onClose: () => {},
      commands: commands(),
      self: SELF,
      onRetryEmailChange: () => new Promise<AdminEmailChangeReread>((resolve) => (settle = resolve)),
    };
    const { rerender } = render(
      <AdminAccountPanel {...props} details={loaded(account)} emailChange={{ kind: "unknown" }} />,
    );
    const before = screen.getByRole("button", { name: "Försök igen" });
    await userEvent.click(before);
    rerender(
      <AdminAccountPanel
        {...props}
        details={answer.kind === "gone" ? { kind: "gone" } : loaded(account)}
        emailChange={answer.kind === "gone" ? { kind: "unknown" } : answer}
      />,
    );
    await act(async () => settle(answer));
    return before;
  }

  it("moves focus to the pending change's value once the change reads as pending, never to its cancel", async () => {
    await rereadAnswering(ACTIVE, { kind: "pending", change: CHANGE });

    const value = screen.getByText("Adressbyte").nextElementSibling;
    await waitFor(() => expect(value).toHaveFocus());
    expect(value).toHaveAttribute("tabindex", "-1");
    expect(screen.getByRole("button", { name: "Avbryt adressbytet" })).not.toHaveFocus();
  });

  it("moves focus to the request once the change reads as none", async () => {
    await rereadAnswering(ACTIVE, { kind: "none" });

    await waitFor(() => expect(screen.getByRole("button", { name: "Ändra e-postadress" })).toHaveFocus());
  });

  it("moves focus to the title once the change reads again where no action takes its place", async () => {
    await rereadAnswering(PENDING, { kind: "none" });

    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
    expect(screen.queryByRole("button", { name: "Försök igen" })).toBeNull();
  });

  it("moves focus to the title when the read finds the account gone", async () => {
    await rereadAnswering(ACTIVE, { kind: "gone" });

    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
  });

  it("moves focus back to Försök igen anew when the read fails again, so its description is read again", async () => {
    const before = await rereadAnswering(ACTIVE, { kind: "unknown" });

    const again = screen.getByRole("button", { name: "Försök igen" });
    await waitFor(() => expect(again).toHaveFocus());
    expect(again).not.toBe(before);
    expect(again).not.toHaveAttribute("aria-disabled");
    expect(again).toHaveAccessibleDescription("Det går inte att se om ett adressbyte väntar.");
  });

  it("cancels at a press without asking first, names the cancel while it runs, then confirms with a receipt", async () => {
    let settle: (outcome: AdminEmailChangeCancelOutcome) => void = () => {};
    cancelMock.mockImplementation(() => new Promise((resolve) => (settle = resolve)));
    render(<Harness initialChange={{ kind: "pending", change: CHANGE }} />);

    await userEvent.click(screen.getByRole("button", { name: "Avbryt adressbytet" }));
    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(screen.getByRole("button", { name: "Avbryter…" })).toBeDisabled();
    expect(cancelMock).toHaveBeenCalledWith(ACTIVE);

    await act(async () => settle({ kind: "cancelled" }));
    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
    expect(getAdminToastSnapshot()?.message).toBe(
      "Adressbytet är avbrutet. Koden till den nya adressen gäller inte längre.",
    );
    expect(screen.queryByText("Adressbyte")).toBeNull();
    expect(actionNames()).toContain("Ändra e-postadress");
  });

  it.each([
    [{ kind: "nothingPending" }, "Det finns inget adressbyte att avbryta längre."],
    [{ kind: "unknown" }, "Vi kan inte se om adressbytet avbröts. Öppna kontot igen för att se om det väntar."],
    [{ kind: "refused", reason: "rateLimited", retryAfterSeconds: 6 }, "För många förfrågningar. Försök igen om 6 sekunder."],
    [{ kind: "refused", reason: "unauthorized" }, "Du är inte inloggad längre. Logga in och försök igen."],
    [{ kind: "refused", reason: "forbidden" }, "Din session saknar Admin-rollen."],
  ] as const)("claims only what happened when a cancel ends otherwise (%o), as a status that takes focus", async (outcome, copy) => {
    cancelMock.mockResolvedValue(outcome);
    render(<Harness initialChange={{ kind: "pending", change: CHANGE }} />);

    await userEvent.click(screen.getByRole("button", { name: "Avbryt adressbytet" }));

    const status = await screen.findByText(copy);
    expect(status).toHaveAttribute("role", "status");
    expect(status).toHaveClass("jp-adminpanel__status");
    await waitFor(() => expect(status).toHaveFocus());
    expect(getAdminToastSnapshot()).toBeNull();
  });
});

describe("AdminAccountPanel — requesting an address change (#1975, design-reviewer items 3–5 and 7)", () => {
  it("asks for the address under a hint that says when it changes, with Fortsätt as the only primary", async () => {
    renderPanel(ACTIVE);

    await userEvent.click(screen.getByRole("button", { name: "Ändra e-postadress" }));

    const field = screen.getByLabelText("Ny e-postadress");
    await waitFor(() => expect(field).toHaveFocus());
    expect(field).toHaveAccessibleDescription("Adressen byts när kontoägaren har använt koden som skickas dit.");
    expect(screen.getByRole("button", { name: "Fortsätt" })).toHaveClass("jp-btn--primary");
    expect(screen.queryByRole("button", { name: "Skicka bekräftelse" })).toBeNull();
  });

  it("names both recipients before anything is sent, and sends the step-up code to the administrator, never the account", async () => {
    const user = userEvent.setup();
    renderPanel(ACTIVE);

    const dialog = await continueWith(user);

    expect(dialog).toHaveAccessibleDescription(
      `En kod skickas till ${NEW} och ett meddelande till konto.a@example.test. ` +
        `För att bekräfta att det är du skickar vi en sexsiffrig kod till ${SELF.email}.`,
    );
    expect(dialog).not.toHaveTextContent("sexsiffrig kod till konto.a@example.test");
    expect(dialog).toHaveClass("jp-adminstepup");
    // The stylesheet lifts the overlay as the sibling portalled right before the content.
    expect(dialog.previousElementSibling).toHaveAttribute("data-slot", "dialog-overlay");
  });

  it("returns focus to Fortsätt when the step-up is cancelled, and keeps the address typed", async () => {
    const user = userEvent.setup();
    renderPanel(ACTIVE);

    const dialog = await continueWith(user);
    await user.click(within(dialog).getByRole("button", { name: "Avbryt" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Ändra e-postadress" })).toBeNull());
    await waitFor(() => expect(screen.getByRole("button", { name: "Fortsätt" })).toHaveFocus());
    expect(screen.getByLabelText("Ny e-postadress")).toHaveValue(NEW);
    expect(requestMock).not.toHaveBeenCalled();
  });

  it("closes one layer per Escape: the step-up, then the form, then the panel", async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    render(<Harness onClose={onClose} />);

    await continueWith(user);
    await user.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Ändra e-postadress" })).toBeNull());
    expect(screen.getByLabelText("Ny e-postadress")).toBeInTheDocument();

    await user.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByLabelText("Ny e-postadress")).toBeNull());
    expect(onClose).not.toHaveBeenCalled();

    await user.keyboard("{Escape}");
    expect(onClose).toHaveBeenCalled();
  });

  it("requests the change with the administrator's code, then shows the pending change, its cancel and a receipt", async () => {
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
    expect(requestMock).toHaveBeenCalledWith(ACTIVE, NEW, { challengeId: "step-up-challenge", code: "123456" });
    expect(screen.queryByLabelText("Ny e-postadress")).toBeNull();
    const receipt = render(<>{getAdminToastSnapshot()?.message}</>).container;
    expect(receipt.textContent).toBe(
      `En kod har skickats till ${NEW}. Adressen byts när kontoägaren har använt koden, tidigast 2026-10-08 14:00.`,
    );
    expect(receipt.querySelector(".jp-adminusers__date")).toHaveTextContent("2026-10-08 14:00");
    expect(screen.getByText("Adressbyte").nextElementSibling).toHaveTextContent(
      "Väntar på kontoägaren. Koden kan användas från 2026-10-08 14:00 till 2026-10-09 14:00.",
    );
    expect(actionNames()).toContain("Avbryt adressbytet");
    expect(actionNames()).not.toContain("Ändra e-postadress");
  });

  it("puts a taken address on the field, keeps it, and moves focus there", async () => {
    const taken = `E-postadressen används redan av ett annat konto. Skriv in en annan adress. ${SPENT}`;
    requestMock.mockResolvedValue({ ok: false, kind: "operationRefused", error: taken, channel: "field" });
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    const field = screen.getByLabelText("Ny e-postadress");
    expect(await screen.findByRole("alert")).toHaveTextContent(taken);
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveValue(NEW);
    await waitFor(() => expect(field).toHaveFocus());
    expect(getAdminToastSnapshot()).toBeNull();
  });

  it.each([
    ["a budget or a cooldown", { ok: false, kind: "operationRefused", error: `Det går inte att begära ett adressbyte just nu. Försök igen senare. ${SPENT}`, channel: "status" }],
    ["mail that cannot be sent", { ok: false, kind: "refused", error: `E-postutskick är inte aktiverat just nu. ${SPENT}` }],
    ["an address another account's change holds", { ok: false, kind: "operationRefused", error: `Ett annat konto väntar redan på att få den adressen. ${SPENT}`, channel: "status", after: "refetch" }],
  ] as const)("keeps %s in the form as a status, the address kept", async (_label, outcome) => {
    requestMock.mockResolvedValue(outcome);
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    const status = await screen.findByText(outcome.error);
    expect(status).toHaveAttribute("role", "status");
    await waitFor(() => expect(status).toHaveFocus());
    expect(screen.getByLabelText("Ny e-postadress")).toHaveValue(NEW);
    expect(screen.getByLabelText("Ny e-postadress")).not.toHaveAttribute("aria-invalid");
  });

  it("says no mail can be sent when the step-up itself is refused, before any code exists", async () => {
    requestCodeMock.mockResolvedValue({ ok: false, kind: "refused" });
    const user = userEvent.setup();
    render(<Harness />);

    const dialog = await continueWith(user);
    await user.click(within(dialog).getByRole("button", { name: "Skicka kod" }));

    const status = await screen.findByText(
      "E-postutskick är inte aktiverat just nu, så ingen kod kan skickas. Kontots adress är oförändrad. Försök igen senare.",
    );
    expect(status).toHaveAttribute("role", "status");
    await waitFor(() => expect(status).toHaveFocus());
  });

  it("claims nothing when the outcome is unknown: it leaves the form, and the pending change is unknown", async () => {
    const unknown = `Vi kan inte se om koden skickades. Öppna kontot igen för att se om ett adressbyte väntar. ${SPENT}`;
    requestMock.mockResolvedValue({ ok: false, kind: "outcomeUnknown", error: unknown });
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    const status = await screen.findByText(unknown);
    expect(status).toHaveAttribute("role", "status");
    await waitFor(() => expect(status).toHaveFocus());
    expect(screen.queryByLabelText("Ny e-postadress")).toBeNull();
    expect(screen.getByText("Adressbyte").nextElementSibling?.querySelector(".sr-only")).toHaveTextContent(
      "Uppgift saknas",
    );
    expect(getAdminToastSnapshot()).toBeNull();
  });

  it("leaves the form for a refusal about the account itself, beside the account's facts", async () => {
    const changed = `Kontot är ett administratörskonto, så adressen kan inte bytas här. ${SPENT}`;
    requestMock.mockResolvedValue({
      ok: false,
      kind: "operationRefused",
      error: changed,
      channel: "status",
      after: "changed",
    });
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    const status = await screen.findByText(changed);
    await waitFor(() => expect(status).toHaveFocus());
    expect(screen.queryByLabelText("Ny e-postadress")).toBeNull();
    expect(screen.getByRole("region", { name: "Åtgärder" })).toContainElement(status);
  });

  it("says an account that is gone is gone, and moves focus to its title", async () => {
    requestMock.mockResolvedValue({
      ok: false,
      kind: "operationRefused",
      error: `Kontot finns inte längre. ${SPENT}`,
      channel: "status",
      after: "gone",
    });
    const user = userEvent.setup();
    render(<Harness />);

    await requestChange(user);

    expect(await screen.findByRole("alert")).toHaveTextContent("Kontot finns inte längre.");
    await waitFor(() => expect(screen.getByRole("heading", { name: "konto.a@example.test" })).toHaveFocus());
    expect(screen.queryByRole("region", { name: "Åtgärder" })).toBeNull();
  });
});
