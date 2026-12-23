"use client";

// "use client": it navigates when a control changes, shows the visitor's choice until the view catches up, and holds
// the disclosure's open state across those navigations.

import {
  createContext,
  useContext,
  useEffect,
  useOptimistic,
  useRef,
  useState,
  useTransition,
  type ReactNode,
} from "react";
import { useRouter } from "next/navigation";
import { PUBLIC_FILTER_LISTS, type PublicFilterListName, type PublicFilterQuery } from "@/lib/job-ads/public-filter-lists";

/** How long a run of keyboard changes on a closed select rests before it navigates, once. */
export const SETTLE_MS = 400;

/** The gap between emptying the status region and writing the next view's line, so the same line is spoken again. */
export const ANNOUNCE_GAP_MS = 100;

type FilterControl = HTMLSelectElement | HTMLInputElement;

interface FilterChoice {
  /** The view, with the visitor's choices over it until the navigation they started lands. */
  chosen: PublicFilterQuery;
  choose: (control: FilterControl) => void;
}

const FilterChoiceContext = createContext<FilterChoice | null>(null);

/**
 * The client half of the public lists' filters (#2297, #2394). A choice applies without a button, as on `/jobb` (Klas, K7,
 * 2026-12-07). The form is read as the browser would submit it, parsed by the page's own parser and written as the
 * view's one address, first page. The page then moves there without a reload, so the control in use keeps the focus.
 * Without JavaScript the form is a plain GET form, and the server renders its button inside `<noscript>`.
 *
 * The controls show `query`, the view of the address, with an optimistic overlay while a navigation is pending, as
 * `/jobb`'s toolbar does; so after Back and Forward they show the view the list shows. A change made from the keyboard on
 * a closed select waits until the value has rested, since the arrow keys pass through the options one change at a
 * time; a pick with the pointer, and the box, navigate at once.
 *
 * The disclosure's open state belongs to the visitor once this is mounted. Clearing the last filter must not fold the
 * form shut under the control in use. The status region exists before its first message (ARIA22). After each change
 * of view it is emptied and given the result's count line, since no page load announces it.
 */
export function PublicJobAdFilterForm({
  list,
  summary,
  open,
  query,
  status,
  unsent = null,
  children,
}: {
  list: PublicFilterListName;
  summary: string;
  /** The server's state for a fresh load: open when a filter or a non-default order is chosen. */
  open: boolean;
  /** The validated view of the address. */
  query: PublicFilterQuery;
  /** The result's count line, or the empty state's heading. */
  status: string;
  /**
   * Set when the view came without the form (#2394): the address of the same view with it, which opening the disclosure
   * fetches in place, and the words shown meanwhile.
   */
  unsent?: { readonly href: string; readonly loading: string } | null;
  /** The form's fields; or, with `unsent`, the link to that address for a browser without JavaScript. */
  children: ReactNode;
}) {
  const { path, parse, href } = PUBLIC_FILTER_LISTS[list];
  const router = useRouter();
  const [, startTransition] = useTransition();
  const [chosen, setChosen] = useOptimistic(query, (_current, next: PublicFilterQuery) => next);
  const [isOpen, setOpen] = useState(open);
  const formToFetch = isOpen && unsent !== null ? unsent.href : null;
  // What the list shows. Fetching the form changes the address and not the list, so it is not a change of view.
  const view = href({ ...query, page: 1, filterForm: false });
  const [shownView, setShownView] = useState(view);
  const [message, setMessage] = useState("");
  const [toSpeak, setToSpeak] = useState<string | null>(null);
  const latest = useRef(0);
  const keyed = useRef<EventTarget | null>(null);
  const pushed = useRef<{ control: EventTarget; view: string; landed: boolean } | null>(null);

  if (view !== shownView) {
    setShownView(view);
    setMessage("");
    setToSpeak(status);
  }

  useEffect(() => {
    if (pushed.current !== null && pushed.current.view === view) pushed.current.landed = true;
  }, [view]);

  useEffect(() => {
    if (formToFetch !== null) router.replace(formToFetch, { scroll: false });
  }, [formToFetch, router]);

  useEffect(() => {
    if (toSpeak === null) return;
    const timer = setTimeout(() => {
      setMessage(toSpeak);
      setToSpeak(null);
    }, ANNOUNCE_GAP_MS);
    return () => clearTimeout(timer);
  }, [toSpeak]);

  // Back, Forward and leaving the page end a resting change without its navigation.
  useEffect(() => {
    const drop = () => {
      latest.current += 1;
      pushed.current = null;
    };
    window.addEventListener("popstate", drop);
    return () => {
      window.removeEventListener("popstate", drop);
      drop();
    };
  }, []);

  function navigate(next: PublicFilterQuery, control: EventTarget) {
    const target = href({ ...next, page: 1 });
    const again = pushed.current !== null && pushed.current.control === control && pushed.current.landed;
    if (!again) pushed.current = { control, view: href({ ...next, page: 1, filterForm: false }), landed: false };
    startTransition(() => {
      if (again) router.replace(target, { scroll: false });
      else router.push(target, { scroll: false });
    });
  }

  function apply(form: HTMLFormElement, control: EventTarget, rests: boolean) {
    const fields: Record<string, string> = {};
    for (const [name, value] of new FormData(form)) {
      if (typeof value === "string") fields[name] = value;
    }
    const parsed = parse(fields);
    // Every option's id passed the API boundary's grammar and the rest are the contract's literals; were that to
    // change, the browser submits the form and the page answers for the value.
    if (parsed.kind === "noSuchPage") {
      form.submit();
      return;
    }
    const change = ++latest.current;
    startTransition(async () => {
      setChosen(parsed.query);
      if (rests) {
        await new Promise((resolve) => setTimeout(resolve, SETTLE_MS));
        if (change !== latest.current) return;
      }
      navigate(parsed.query, control);
    });
  }

  function choose(control: FilterControl) {
    if (control.form !== null) {
      apply(control.form, control, control === keyed.current && control instanceof HTMLSelectElement);
    }
  }

  return (
    <FilterChoiceContext.Provider value={{ chosen, choose }}>
      <details className="jp-public-filters" open={isOpen} onToggle={(event) => setOpen(event.currentTarget.open)}>
        <summary className="jp-public-filters__summary">{summary}</summary>
        {unsent !== null ? (
          <p className="jp-public-filters__unsent">{isOpen ? unsent.loading : children}</p>
        ) : (
          <form
            method="get"
            action={path}
            className="jp-public-filters__form"
            onKeyDown={(event) => {
              keyed.current = event.target;
            }}
            onPointerDown={() => {
              keyed.current = null;
            }}
            onFocus={() => {
              pushed.current = null;
            }}
            onSubmit={(event) => {
              event.preventDefault();
              apply(event.currentTarget, event.currentTarget, false);
            }}
          >
            {children}
          </form>
        )}
      </details>
      <p role="status" className="sr-only">
        {formToFetch !== null ? unsent?.loading : message}
      </p>
    </FilterChoiceContext.Provider>
  );
}

/** The value a control shows and the call it makes on a change; only inside `PublicJobAdFilterForm`. */
export function usePublicFilterChoice(): FilterChoice {
  const choice = useContext(FilterChoiceContext);
  if (choice === null) throw new Error("A public filter control is rendered outside PublicJobAdFilterForm.");
  return choice;
}
