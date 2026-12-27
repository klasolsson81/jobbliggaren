"use client";

// "use client": hooks that hold a control's value, its write and the focus it may lose, shared by the cards of
// /mina-sidor that save one value per control (#1391, #2107, #2402).

import { type FocusEvent, type ReactNode, type RefObject, type TransitionStartFunction, useEffect, useRef, useState } from "react";
import type { ActionResult } from "@/lib/actions/_action-result";
import { Button } from "@/components/ui/button";
import { ToggleRow } from "@/components/ui/toggle-row";
import { Outcome, type WriteOutcome } from "./write-outcome";

/** A switch, or the checked option of a segment: the control a unit's write started from. */
const UNIT_CONTROL = '[role="switch"], [role="radiogroup"] button[aria-checked="true"]';

/** One control with its receipt or refusal (#1391). */
export type UnitRef = RefObject<HTMLDivElement | null>;

export interface ControlWrite<T> {
  readonly value: T;
  readonly saving: boolean;
  readonly outcome: WriteOutcome | null;
  readonly change: (next: T) => void;
}

export function SwitchUnit({
  write,
  unitRef,
  errorId,
  label,
  description,
  className = "jp-settings-control",
}: {
  write: ControlWrite<boolean>;
  unitRef: UnitRef;
  errorId: string;
  label: string;
  description?: string;
  className?: string;
}) {
  return (
    <div ref={unitRef} className={className}>
      <ToggleRow
        label={label}
        description={description}
        checked={write.value}
        onChange={write.change}
        pending={write.saving}
        describedBy={joinIds(write.outcome?.ok === false && errorId)}
      />
      <Outcome id={errorId} outcome={write.outcome} />
    </div>
  );
}

/** The text unchanged, with each hyphenated word held on one line: a browser breaks "e-postnotiser" after "e-". */
function keepHyphenatedWords(text: string): ReactNode[] {
  return text.split(/(\S+-\S+)/).map((part, i) =>
    i % 2 === 0 ? part : (
      <span key={i} className="whitespace-nowrap">
        {part}
      </span>
    ),
  );
}

/**
 * A consent that is on while its switch is not shown: one line and the button that withdraws it. It stands until the
 * withdrawal is saved, so a refused one is told here.
 */
export function WithdrawUnit({
  write,
  unitRef,
  textId,
  errorId,
  text,
  action,
  actionLabel,
  onWithdraw,
  className,
}: {
  write: ControlWrite<boolean>;
  unitRef: UnitRef;
  textId: string;
  errorId: string;
  text: string;
  action: string;
  /** The button's name, which opens with `action` (2.5.3). */
  actionLabel: string;
  onWithdraw: () => void;
  className: string;
}) {
  const refused = write.outcome?.ok === false;
  return (
    <div ref={unitRef} className={className}>
      <div className="jp-settings-withdraw">
        <p id={textId} className="jp-settings-withdraw__text">
          {keepHyphenatedWords(text)}
        </p>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-label={actionLabel}
          aria-describedby={joinIds(textId, refused && errorId)}
          aria-disabled={write.saving || undefined}
          onClick={() => {
            if (!write.saving) onWithdraw();
          }}
        >
          {action}
        </Button>
      </div>
      {refused && <Outcome id={errorId} outcome={write.outcome} />}
    </div>
  );
}

/**
 * One control's value and its write: set optimistically, sent alone, reverted when refused. The
 * control is locked only while its own write is pending.
 *
 * Each saved write renders the page again. `initial` changes only when the stored value has, so a value another
 * control's write changed (#1665: a first yes to e-mail turns the good matches on) is shown without a reload. A write
 * refused after such a change goes back to what is stored now, not to what stood at the click.
 */
export function useControlWrite<T>(
  initial: T,
  send: (value: T) => Promise<ActionResult>,
  shown: boolean,
  [saving, startSave]: readonly [boolean, TransitionStartFunction],
  unit: UnitRef,
  focus: FocusKeeper,
): ControlWrite<T> {
  const [{ value, stored }, setState] = useState({ value: initial, stored: initial });
  if (stored !== initial) {
    setState({ value: initial, stored: initial });
  }
  const { outcome, clear, land } = useShownOutcome(shown);

  function change(next: T) {
    const previous = value;
    focus.started(unit);
    clear();
    setState((current) => ({ ...current, value: next }));
    startSave(async () => {
      const result = await send(next);
      if (result.success) {
        land({ ok: true, at: new Date() });
        return;
      }
      focus.reverted(unit);
      setState((current) => ({ ...current, value: current.stored === stored ? previous : current.stored }));
      land({ ok: false, error: result.error });
    });
  }

  return { value, saving, outcome, change };
}

/** A control's receipt or refusal (design M8). */
function useShownOutcome(shown: boolean) {
  const [view, setView] = useState<{ shown: boolean; outcome: WriteOutcome | null }>({
    shown,
    outcome: null,
  });
  if (view.shown !== shown) {
    setView({ shown, outcome: null });
  }
  return {
    outcome: view.outcome,
    clear: () => setView((current) => ({ ...current, outcome: null })),
    land: (outcome: WriteOutcome) => setView((current) => ({ ...current, outcome })),
  };
}

export interface FocusKeeper {
  readonly onFocus: (event: FocusEvent<HTMLElement>) => void;
  /** A unit's write started: its control gets focus back once every write has settled. */
  readonly started: (unit: UnitRef) => void;
  /** A refused write put a unit's value back. */
  readonly reverted: (unit: UnitRef) => void;
}

/**
 * A change can unmount the focused control (design B2): focus goes to the switch whose change removed
 * it, or, when that switch cannot take focus yet, to it once the writes settle. Once every write has
 * settled, focus goes back to the control whose write started last (#1391). Either way only when
 * focus sits on <body>, so a user who has moved on keeps their place.
 */
export function useFocusKeeper(pending: boolean): FocusKeeper {
  const returnTo = useRef<UnitRef | null>(null);
  const cause = useRef<UnitRef | null>(null);
  const focused = useRef<Element | null>(null);

  useEffect(() => {
    const lost = focused.current;
    if (lost === null || lost.isConnected) return;
    focused.current = null;
    const unit = cause.current;
    if (unit === null || !focusIsLost()) return;
    const control = controlOf(unit);
    control?.focus();
    if (control !== null && document.activeElement !== control) returnTo.current = unit;
  });

  useEffect(() => {
    if (pending) return;
    const unit = returnTo.current;
    returnTo.current = null;
    if (unit === null || !focusIsLost()) return;
    controlOf(unit)?.focus();
  }, [pending]);

  return {
    onFocus: (event) => {
      focused.current = event.target;
    },
    started: (unit) => {
      returnTo.current = unit;
      cause.current = unit;
    },
    reverted: (unit) => {
      cause.current = unit;
    },
  };
}

function controlOf(unit: UnitRef): HTMLElement | null {
  return unit.current?.querySelector<HTMLElement>(UNIT_CONTROL) ?? null;
}

function focusIsLost(): boolean {
  const active = document.activeElement;
  return active === null || active === document.body;
}

/** The ids of the texts that describe a control, or nothing when none is shown. */
export function joinIds(...ids: ReadonlyArray<string | false>): string | undefined {
  const shown = ids.filter((id): id is string => id !== false);
  return shown.length > 0 ? shown.join(" ") : undefined;
}
