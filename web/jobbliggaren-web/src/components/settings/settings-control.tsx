"use client";

// "use client": hooks that hold a control's value, its write and the focus it may lose, shared by the cards of
// /mina-sidor that save one value per control (#1391, #2107, #2402).

import { type FocusEvent, type RefObject, type TransitionStartFunction, startTransition, useEffect, useRef, useState } from "react";
import type { ActionResult } from "@/lib/actions/_action-result";
import { ToggleRow } from "@/components/ui/toggle-row";
import { Outcome, type WriteOutcome } from "./write-outcome";

/** A switch, or the checked option of a segment: the control a unit's write started from. */
const UNIT_CONTROL = '[role="switch"], [role="radiogroup"] button[aria-checked="true"]';

const NONE_ABOVE: ReadonlyArray<UnitRef> = [];

/** One control with its receipt or refusal (#1391). */
export type UnitRef = RefObject<HTMLDivElement | null>;

export interface ControlWrite<T> {
  readonly value: T;
  readonly saving: boolean;
  readonly outcome: WriteOutcome | null;
  readonly change: (next: T) => void;
  /** Whether the page's last read says otherwise, and the way back to what it says. */
  readonly differsFromStored: boolean;
  readonly showStored: () => void;
  /** Whether `value` is what the user last set here, not what the page was read with because of a change elsewhere. */
  readonly chosenHere: boolean;
  /** Whether the last write was refused because of what is saved now, until `forgetConflict`. */
  readonly conflict: boolean;
  readonly forgetConflict: () => void;
  /** Shows a text where the receipt stands, until this control's next write. */
  readonly tell: (notice: string) => void;
}

export function SwitchUnit({
  write,
  unitRef,
  errorId,
  label,
  description,
  describedBy,
  className = "jp-settings-control",
}: {
  write: ControlWrite<boolean>;
  unitRef: UnitRef;
  errorId: string;
  label: string;
  description?: string;
  /** Ids of texts outside the unit that also describe the switch. */
  describedBy?: string;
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
        describedBy={joinIds(describedBy ?? false, write.outcome?.ok === false && errorId)}
      />
      <Outcome id={errorId} outcome={write.outcome} />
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
  const [{ value, stored, chosen }, setState] = useState<{ value: T; stored: T; chosen: T | null }>({
    value: initial,
    stored: initial,
    chosen: null,
  });
  if (stored !== initial) {
    setState({ value: initial, stored: initial, chosen: chosen === initial ? chosen : null });
  }
  const { outcome, clear, land } = useShownOutcome(shown);
  const [conflict, setConflict] = useState(false);

  function change(next: T) {
    const previous = value;
    focus.started(unit);
    clear();
    setConflict(false);
    setState((current) => ({ ...current, value: next, chosen: next }));
    startSave(async () => {
      const result = await send(next);
      if (result.success) {
        land({ ok: true, at: new Date() });
        return;
      }
      focus.reverted(unit);
      const refuse = () => {
        setState((current) => ({
          ...current,
          value: current.stored === stored ? previous : current.stored,
          chosen: null,
        }));
        land({ ok: false, error: result.error });
        setConflict(result.conflict === true);
      };
      // The page is being read again and may no longer show this control. As a transition the refusal is rendered with
      // that read, so "try again" is never announced for a control that is about to go.
      if (result.conflict) startTransition(refuse);
      else refuse();
    });
  }

  return {
    value,
    saving,
    outcome,
    change,
    differsFromStored: value !== stored,
    showStored: () => setState((current) => ({ ...current, value: current.stored })),
    chosenHere: chosen !== null && value === chosen,
    conflict,
    forgetConflict: () => setConflict(false),
    tell: (notice) => land({ ok: null, notice }),
  };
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
 *
 * `above` are the units that govern the others, nearest first. When the unit focus should go to is gone too, as after a
 * page read again because of a change made elsewhere, focus goes to the first of them that still stands.
 */
export function useFocusKeeper(pending: boolean, above: ReadonlyArray<UnitRef> = NONE_ABOVE): FocusKeeper {
  const returnTo = useRef<UnitRef | null>(null);
  const cause = useRef<UnitRef | null>(null);
  const focused = useRef<Element | null>(null);

  useEffect(() => {
    const lost = focused.current;
    if (lost === null || lost.isConnected) return;
    focused.current = null;
    const unit = cause.current;
    if (unit === null || !focusIsLost()) return;
    const control = standingControl(unit, above);
    control?.focus();
    if (control !== null && document.activeElement !== control) returnTo.current = unit;
  });

  useEffect(() => {
    if (pending) return;
    const unit = returnTo.current;
    returnTo.current = null;
    if (unit === null || !focusIsLost()) return;
    standingControl(unit, above)?.focus();
  }, [pending, above]);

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

function standingControl(unit: UnitRef, above: ReadonlyArray<UnitRef>): HTMLElement | null {
  for (const candidate of [unit, ...above]) {
    const control = controlOf(candidate);
    if (control !== null) return control;
  }
  return null;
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
