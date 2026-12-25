import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { NextIntlClientProvider } from "next-intl";
import enMessages from "../../../messages/en";
import svMessages from "../../../messages/sv";
import type { PublicJobAdDto } from "@/lib/dto/public-job-ad";
import { PublicJobAd } from "./public-job-ad";
import { PublicJobAdRequirements } from "./public-job-ad-requirements";

const COPY = svMessages.publicjob.requirements;
const REQUIRED = ["Du har svensk legitimation som sjuksköterska.", "Vi kräver B-körkort."];
const MERITS = ["Det är meriterande om du har arbetat i primärvård."];
const LISTS = { required: REQUIRED, merits: MERITS };

const AD: PublicJobAdDto = {
  id: "0b0b0b0b-1111-4222-8333-444444444444",
  title: "Sjuksköterska till vårdcentral",
  companyName: "Region Exempel",
  description: "Om tjänsten\n\nVi söker dig som vill arbeta med primärvård.",
  url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
  publishedAt: "2026-10-01T08:00:00Z",
  expiresAt: "2026-11-01T08:00:00Z",
  municipalityName: "Stockholm",
  regionName: "Stockholms län",
  occupationGroupName: "Grundutbildade sjuksköterskor",
  employmentTypeConceptId: "gro4_cWF_6D7",
  worktimeExtentConceptId: "6YE1_gAC_R2G",
};

const itemsOf = (heading: string) =>
  within(screen.getByRole("list", { name: heading })).getAllByRole("listitem").map((item) => item.textContent);

describe("PublicJobAdRequirements", () => {
  it("shows both lists under their own headings, each quote as sent and in the order sent", () => {
    render(<PublicJobAdRequirements quotes={LISTS} />);

    const section = screen.getByRole("region", { name: COPY.heading });
    expect(within(section).getByRole("heading", { level: 2, name: COPY.heading })).toBeInTheDocument();
    expect(within(section).getByText(COPY.intro)).toBeInTheDocument();
    expect(within(section).getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual(["Krav", "Meriterande"]);
    expect(itemsOf("Krav")).toEqual(REQUIRED);
    expect(itemsOf("Meriterande")).toEqual(MERITS);
  });

  it.each([
    ["requirements", { required: REQUIRED, merits: [] }, "Krav"],
    ["merits", { required: [], merits: MERITS }, "Meriterande"],
  ])("with only %s shows that list alone, with no heading for the other", (_label, quotes, heading) => {
    render(<PublicJobAdRequirements quotes={quotes} />);

    expect(screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual([heading]);
    expect(screen.getAllByRole("list")).toHaveLength(1);
  });

  it.each([
    ["null", null],
    ["left out", undefined],
    ["two empty lists, which the API never sends", { required: [], merits: [] }],
  ])("renders nothing when the quotes are %s", (_label, quotes) => {
    const { container } = render(<PublicJobAdRequirements quotes={quotes} />);

    expect(container).toBeEmptyDOMElement();
  });

  it("renders a quote as text, never as HTML, and links nothing in it", () => {
    const quote = 'Du kan C++ & <b>SQL</b><script>alert(1)</script>, se https://exempel.test';
    const { container } = render(<PublicJobAdRequirements quotes={{ required: [quote], merits: [] }} />);

    expect(itemsOf("Krav")).toEqual([quote]);
    expect(container.querySelector("b, script, a, button, details")).toBeNull();
  });

  it("marks up each list as one quotation in Swedish, with no quotation mark on the rows", () => {
    const { container } = render(<PublicJobAdRequirements quotes={LISTS} />);

    const blocks = [...container.querySelectorAll("blockquote")];
    expect(blocks).toHaveLength(2);
    expect([...container.querySelectorAll("[lang]")]).toEqual(blocks);
    for (const block of blocks) {
      expect(block).toHaveAttribute("lang", "sv");
      expect(block.querySelectorAll("ul")).toHaveLength(1);
    }
    expect(container.querySelector("q")).toBeNull();
  });

  it("reads in English on the English page, where the quotes stay marked Swedish", () => {
    const { container } = render(
      <NextIntlClientProvider locale="en" messages={enMessages}>
        <PublicJobAdRequirements quotes={LISTS} />
      </NextIntlClientProvider>
    );

    const copy = enMessages.publicjob.requirements;
    expect(screen.getByRole("heading", { level: 2, name: copy.heading })).toBeInTheDocument();
    expect(screen.getByText(copy.intro)).toBeInTheDocument();
    expect(itemsOf(copy.required)).toEqual(REQUIRED);
    expect(container.querySelectorAll('blockquote[lang="sv"]')).toHaveLength(2);
  });
});

describe("PublicJobAd: the requirement quotes (ADR 0214)", () => {
  it("stand in the card's body, after the head and before the ad text, and skip no heading level", () => {
    const { container } = render(<PublicJobAd jobAd={{ ...AD, requirementQuotes: LISTS }} />);

    const section = screen.getByRole("region", { name: COPY.heading });
    expect(section).toBe(container.querySelector(".jp-modal__body")?.firstElementChild);
    expect(section.nextElementSibling).toHaveAttribute("aria-labelledby", "jp-ad-description-title");
    // Read by headings, the ad text is its own part and not the rest of the last list of quotes.
    const outline = [...container.querySelectorAll(".jp-modal__body :is(h2, h3)")].map((h) => `${h.tagName} ${h.textContent}`);
    expect(outline.slice(0, 5)).toEqual(["H2 " + COPY.heading, "H3 Krav", "H3 Meriterande", "H2 Annonsbeskrivning", "H3 Om tjänsten"]);
    const levels = [...container.querySelectorAll("h1, h2, h3, h4, h5, h6")].map((h) => Number(h.tagName[1]));
    expect(levels[0]).toBe(1);
    levels.slice(1).forEach((level, i) => expect(level - levels[i]!).toBeLessThanOrEqual(1));
  });

  it("leave no trace when there are none: the page is the page of an API that never sent the member", () => {
    const { container: withNull } = render(<PublicJobAd jobAd={{ ...AD, requirementQuotes: null }} />);
    const { container: without } = render(<PublicJobAd jobAd={AD} />);

    expect(withNull.innerHTML).toBe(without.innerHTML);
    expect(withNull.querySelector("blockquote")).toBeNull();
    expect(screen.queryByRole("heading", { name: COPY.heading })).toBeNull();
  });

  // The JobPosting carries the ad's description, so a real quote is in it as a part of that text. These quotes are not in
  // the fixture's description, so any trace of them would come from the member itself.
  it("change nothing in the JobPosting data block, which carries no quote and none of the section's copy", () => {
    const block = (container: HTMLElement) => container.querySelector('script[type="application/ld+json"]')?.innerHTML ?? "";
    const { container: withQuotes } = render(<PublicJobAd jobAd={{ ...AD, requirementQuotes: LISTS }} />);
    const { container: without } = render(<PublicJobAd jobAd={AD} />);

    expect(block(without)).not.toBe("");
    expect(block(withQuotes)).toBe(block(without));
    for (const value of [...REQUIRED, ...MERITS, ...Object.values(COPY)]) expect(block(withQuotes)).not.toContain(value);
  });
});
