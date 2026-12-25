import { act, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { GoToPage } from "./go-to-page";
import { useJobbNavigation } from "./jobb-navigation";

vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router, usePathname: () => pathname };
});
let pathname = "/jobb";

function JuniorButton() {
  const { state, navigate } = useJobbNavigation();
  return <button onClick={() => navigate({ ...state, junior: true }, "push")}>Junior</button>;
}

/** The page's list, which here is always one whose page is gone; the results replace it when a search lands. */
function Page({ gone }: { gone: boolean }) {
  return (
    <JobbPage>
      <JuniorButton />
      {gone && <GoToPage href="/jobb?page=3&q=data" />}
    </JobbPage>
  );
}

describe("GoToPage", () => {
  beforeEach(() => {
    resetJobbRouter();
    pathname = "/jobb";
  });

  it("takes the place of the page that is gone, so Back does not lead there", () => {
    render(<Page gone />);
    expect(jobbRouter.replace.mock.calls).toEqual([["/jobb?page=3&q=data", { scroll: false }]]);
    expect(jobbRouter.push).not.toHaveBeenCalled();
  });

  it("leaves an ad open above the list alone, and turns the page once it is closed", () => {
    pathname = "/jobb/a1";
    const { rerender } = render(<Page gone />);
    expect(jobbRouter.replace).not.toHaveBeenCalled();

    pathname = "/jobb";
    rerender(<Page gone />);
    expect(jobbRouter.replace).toHaveBeenCalledTimes(1);
  });

  it("does not take over from a choice the user made while the list loaded", async () => {
    const { rerender } = render(<Page gone={false} />);
    holdJobbNavigation();
    await act(async () => screen.getByRole("button", { name: "Junior" }).click());
    expect(jobbRouter.push).toHaveBeenCalledTimes(1);

    rerender(<Page gone />);
    expect(jobbRouter.replace).not.toHaveBeenCalled();
  });
});
