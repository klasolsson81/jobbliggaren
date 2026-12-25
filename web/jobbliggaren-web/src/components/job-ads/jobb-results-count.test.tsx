import { render } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { publishTotalCount, resetTotalCountForTest } from "@/lib/job-ads/total-count-store";
import { SearchingStatus } from "./jobb-results-count";

/** #2271 — the row's width while searching is the last count's, so the list keeps its place on a narrow screen. */
describe("SearchingStatus", () => {
  beforeEach(resetTotalCountForTest);
  const parts = () => {
    const { container } = render(<SearchingStatus />);
    return { size: container.querySelector('[aria-hidden="true"]'), said: container.querySelector("p") };
  };

  it("shows the sentence, sized by the last count, which nobody is told", () => {
    publishTotalCount(12);
    const { size, said } = parts();
    expect(said).toHaveTextContent("Söker bland annonser…");
    expect(size).toHaveTextContent("12 träffar");
    expect(size).toHaveClass("invisible");
  });

  it("holds the place of a full list's count before any list has answered", () => {
    expect(parts().size).toHaveTextContent(/^\d{2}\s\d{3} träffar$/);
  });
});
