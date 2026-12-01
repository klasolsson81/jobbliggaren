import { afterEach, describe, expect, it } from "vitest";
import { act, render, screen } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import {
  publishSoleEmployerName,
  resetSoleEmployerNameForTest,
  useSoleEmployerName,
} from "./sole-employer-name-store";
import { SoleEmployerNamePublisher } from "@/components/job-ads/sole-employer-name-publisher";

function Reader({ orgNr }: { orgNr: string | undefined }) {
  return <p>{useSoleEmployerName(orgNr) ?? "none"}</p>;
}

afterEach(() => resetSoleEmployerNameForTest());

describe("sole-employer-name-store (#2366)", () => {
  it("gives the name only to the org.nr it was published for", () => {
    publishSoleEmployerName({ orgNr: "5560000001", name: "Exempel AB" });
    const { rerender } = render(<Reader orgNr="5560000001" />);
    expect(screen.getByText("Exempel AB")).toBeInTheDocument();
    rerender(<Reader orgNr="5560000002" />);
    expect(screen.getByText("none")).toBeInTheDocument();
    rerender(<Reader orgNr={undefined} />);
    expect(screen.getByText("none")).toBeInTheDocument();
  });

  it("the publisher publishes from an effect, and a reader already mounted takes the name", () => {
    render(<Reader orgNr="5560000001" />);
    expect(screen.getByText("none")).toBeInTheDocument();
    act(() => {
      render(<SoleEmployerNamePublisher orgNr="5560000001" name="Exempel AB" />);
    });
    expect(screen.getByText("Exempel AB")).toBeInTheDocument();
  });

  it("a server render reads no name, whatever this module holds", () => {
    publishSoleEmployerName({ orgNr: "5560000001", name: "Exempel AB" });
    expect(renderToString(<Reader orgNr="5560000001" />)).toContain("none");
  });

  it("rendering the publisher on the server publishes nothing", () => {
    renderToString(<SoleEmployerNamePublisher orgNr="5560000001" name="Exempel AB" />);
    render(<Reader orgNr="5560000001" />);
    expect(screen.getByText("none")).toBeInTheDocument();
  });
});
