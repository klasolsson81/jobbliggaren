import { describe, it, expect } from "vitest";
import { render } from "@testing-library/react";
import { createTranslator } from "next-intl";
import svJobads from "../../../messages/sv/jobads.json";
import { Announcer } from "@/components/common/announcer";
import { JobAdListSkeleton } from "./job-ad-list-skeleton";

const region = (c: HTMLElement) => c.querySelector('p[role="status"]');

// Read through the real catalogue, so a renamed or deleted key fails here rather than silently
// announcing a raw message id. Parity with `foretag-sok-results-skeleton.test.tsx`.
const t = createTranslator({
  locale: "sv",
  messages: { jobads: svJobads },
  namespace: "jobads.ui",
});

describe("JobAdListSkeleton", () => {
  it("carries NO live region of its own", () => {
    const { container } = render(<JobAdListSkeleton />);

    // #1505 — the regression this guards: `role="status"` here would re-create the unreliable shape AND double the
    // announcement once the surface region is in place.
    expect(container.querySelector('[role="status"]')).toBeNull();
    expect(container.querySelector("[aria-live]")).toBeNull();
    // `aria-busy` describes this subtree's own state and is unrelated to the announcement.
    expect(container.querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it("puts its sentence into the surface region when hosted by one", () => {
    const { container } = render(
      <Announcer>
        <JobAdListSkeleton />
      </Announcer>,
    );

    expect(region(container)).toHaveTextContent(t("skeleton.searching"));
  });

  it("renders no global id (safe to render multiple times)", () => {
    const { container } = render(<JobAdListSkeleton />);
    expect(container.querySelector("[id]")).toBeNull();
  });

  it("renders six skeleton rows", () => {
    const { container } = render(<JobAdListSkeleton />);
    expect(container.querySelectorAll(".jp-job-skeleton")).toHaveLength(6);
  });

  it("hides only the decorative skeleton blocks from assistive tech", () => {
    const { container } = render(<JobAdListSkeleton />);
    // Skeleton-listan ska inte läsas upp som tomma element.
    expect(container.querySelector("ul")).toHaveAttribute(
      "aria-hidden",
      "true"
    );
  });
});
