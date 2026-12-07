"use client";

// "use client": it navigates when a control changes and holds the disclosure's open state across those navigations.

import { useState, useTransition, type ReactNode } from "react";
import { useRouter } from "next/navigation";
import { JUNIOR_IT_PATH, juniorItHref, parseJuniorItParams } from "@/lib/job-ads/junior-it-params";

/**
 * The client half of `/junior`'s filters (#2297). A choice applies as soon as it is made, as on `/jobb` (Klas, K7,
 * 2026-12-07). The form is read as the browser would submit it, parsed by the page's own parser and written as the
 * view's one address, first page. The page then moves there without a reload, so the control in use keeps the focus.
 * Without JavaScript the form is a plain GET form, and the server renders its button inside `<noscript>`.
 *
 * The disclosure's open state belongs to the visitor once this is mounted. Clearing the last filter must not fold the
 * form shut under the control in use. The status region exists before its first message (ARIA22). It speaks the
 * result's count line after each change of view, since no page load announces it.
 */
export function PublicJuniorItFilterForm({
  summary,
  open,
  view,
  status,
  children,
}: {
  summary: string;
  /** The server's state for a fresh load: open when a filter or a non-default order is chosen. */
  open: boolean;
  /** The view's address without its page; a change of it is a change the visitor made here. */
  view: string;
  /** The result's count line, or the empty state's heading. */
  status: string;
  children: ReactNode;
}) {
  const router = useRouter();
  const [, startTransition] = useTransition();
  const [isOpen, setOpen] = useState(open);
  const [shownView, setShownView] = useState(view);
  const [message, setMessage] = useState("");

  if (view !== shownView) {
    setShownView(view);
    setMessage(status);
  }

  function apply(form: HTMLFormElement) {
    const fields: Record<string, string> = {};
    for (const [name, value] of new FormData(form)) {
      if (typeof value === "string") fields[name] = value;
    }
    const parsed = parseJuniorItParams(fields);
    // Every option's id passed the API boundary's grammar and the rest are the contract's literals; were that to
    // change, the browser submits the form and the page answers for the value.
    if (parsed.kind === "noSuchPage") {
      form.submit();
      return;
    }
    startTransition(() => {
      router.push(juniorItHref({ ...parsed.query, page: 1 }), { scroll: false });
    });
  }

  return (
    <>
      <details className="jp-junior-filters" open={isOpen} onToggle={(event) => setOpen(event.currentTarget.open)}>
        <summary className="jp-junior-filters__summary">{summary}</summary>
        <form
          method="get"
          action={JUNIOR_IT_PATH}
          className="jp-junior-filters__form"
          onChange={(event) => apply(event.currentTarget)}
          onSubmit={(event) => {
            event.preventDefault();
            apply(event.currentTarget);
          }}
        >
          {children}
        </form>
      </details>
      <p role="status" className="sr-only">
        {message}
      </p>
    </>
  );
}
