import { vi } from "vitest";

/**
 * The router the tests of /jobb's controls run against. It imports nothing from the app, so a test can
 * mock `next/navigation` with it without a cycle:
 *
 *   vi.mock("next/navigation", async () => {
 *     const { jobbRouter: router } = await import("@/test/jobb-router");
 *     return { useRouter: () => router };
 *   });
 *
 * A `push` or a `replace` lands the search it names on the mounted `<JobbPage>` (`jobb-page.tsx`), as the
 * page's next render would. A mocked router that goes nowhere ends the navigation at once and hands every
 * control its old state back, which production never does.
 */
type Address = { href: string };
/** A new object per navigation, since going to the same address again is a new render of the page. */
export type Arrival = Address | Promise<Address>;
type Navigate = (href: string, options?: { scroll?: boolean }) => void;

let arrive: (arrival: Arrival) => void = () => {};
let holding = false;
let letLatestArrive: () => void = () => {};

const go: Navigate = (href) =>
  arrive(
    holding
      ? new Promise<Address>((resolve) => {
          letLatestArrive = () => resolve({ href });
        })
      : { href },
  );

export const jobbRouter = { push: vi.fn<Navigate>(go), replace: vi.fn<Navigate>(go) };

/** The mounted page takes the arrivals. */
export function onJobbArrival(take: (arrival: Arrival) => void) {
  arrive = take;
}

/** Call in `beforeEach`: forgets the calls and any navigation a previous test left held. */
export function resetJobbRouter() {
  jobbRouter.push.mockClear();
  jobbRouter.replace.mockClear();
  holding = false;
  letLatestArrive = () => {};
}

/**
 * Keeps every navigation from here on loading, the way Next's router holds its own: a promise in state,
 * read with `use` in the transition. The next navigation supersedes it. The returned function lets the
 * latest one arrive. Click in an async `act` then: React does not come back to a navigation held in a
 * synchronous one, which `fireEvent` and user-event use.
 */
export function holdJobbNavigation(): () => void {
  holding = true;
  return () => letLatestArrive();
}
