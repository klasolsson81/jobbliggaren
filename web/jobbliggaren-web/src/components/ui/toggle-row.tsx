"use client";

import { useId } from "react";
import type { ReactNode } from "react";

/**
 * ToggleRow — label vänster, on/off-switch höger. Klick på switchen togglar; dess
 * träffyta (32px, 44px vid ≤768) är ett osynligt ::before i `globals.css` (#1891, #2402).
 *
 * Switch-mönster (utan extern dep, civic-utility-stil per §5.1/§5.2): native
 * `<button role="switch" aria-checked>` med visuell track + thumb. Inga
 * `<input type="checkbox">` (visuell stil + a11y-paritet blir komplicerad).
 *
 * Acessibility: switch-knappen har aria-labelledby som pekar mot label-id så
 * screen readers läser "Veckosammanfattning via e-post, on/off" korrekt.
 */

interface ToggleRowProps {
  label: string;
  /** Optional sekundärtext under label (hint/description). */
  description?: ReactNode;
  checked: boolean;
  onChange: (next: boolean) => void;
  disabled?: boolean;
  /**
   * A save is in flight (#2402, as `Segment`'s #2353): the switch is announced as unavailable and ignores input, but
   * stays focusable. `disabled` would drop focus to the body (#1391).
   */
  pending?: boolean;
  /** Id of further text that describes the switch while it is shown, such as a refused save. */
  describedBy?: string;
  /** Id of a visible group name read before the label, so the switch's own name carries the group's (#2402). */
  groupLabelId?: string;
}

export function ToggleRow({
  label,
  description,
  checked,
  onChange,
  disabled = false,
  pending = false,
  describedBy,
  groupLabelId,
}: ToggleRowProps) {
  const labelId = useId();
  const descriptionId = useId();
  return (
    <div className="jp-togglerow">
      <div className="jp-togglerow__text">
        <span id={labelId} className="jp-togglerow__label">
          {label}
        </span>
        {description && (
          <span id={descriptionId} className="jp-togglerow__desc">
            {description}
          </span>
        )}
      </div>
      <button
        type="button"
        role="switch"
        aria-checked={checked}
        aria-labelledby={groupLabelId ? `${groupLabelId} ${labelId}` : labelId}
        aria-describedby={
          [description ? descriptionId : undefined, describedBy].filter(Boolean).join(" ") ||
          undefined
        }
        aria-disabled={pending || undefined}
        disabled={disabled}
        onClick={() => {
          if (!pending) onChange(!checked);
        }}
        className="jp-togglerow__switch"
        data-checked={checked}
      >
        <span className="jp-togglerow__thumb" aria-hidden="true" />
      </button>
    </div>
  );
}
