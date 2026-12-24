"use client";

// "use client": chippen bär en interaktiv borttagnings-knapp med onClick +
// onKeyDown (Delete/Backspace) och tar emot en ref för fokus-flytt efter
// borttagning. Inget av detta går att göra i en Server Component.

import { forwardRef } from "react";
import { X } from "lucide-react";
import { useTranslations } from "next-intl";

interface PreferenceChipProps {
  /** Visningsnamnet (svenskt taxonomi-label). */
  readonly label: string;
  /** Uppgiften användaren angett om valet, t.ex. "5 år". Ingår inte i ⨯-knappens namn. */
  readonly detail?: string;
  /**
   * Ta bort detta val: klick, Enter och Space (knappens egen aktivering) samt Delete/Backspace.
   * Ägaren flyttar fokus efteråt, oavsett väg (WCAG 2.4.3).
   */
  readonly onRemove: () => void;
}

/**
 * En borttagbar preferens-chip (.jp-chip--removable) — modern-civic RE-BIND
 * 2026-06-20 §1.4. Innehållsnamn (mixed-case 13px), outline. Den
 * enda interaktiva delen är ⨯-knappen (ett riktigt `<button>` med aria-label);
 * själva chip-texten är inte fokuserbar (ingen tvetydig "vad gör klick på
 * chippen"). Ref vidarebefordras till ⨯-knappen så ägaren kan flytta fokus
 * till grannen efter borttagning (WCAG 2.4.3).
 */
export const PreferenceChip = forwardRef<HTMLButtonElement, PreferenceChipProps>(
  function PreferenceChip({ label, detail, onRemove }, ref) {
    const t = useTranslations("settings");
    return (
      <span className="jp-chip jp-chip--removable">
        <span className="jp-chip__label">
          {label}
          {detail !== undefined && (
            <>
              {" "}
              <span className="jp-chip__detail">
                <span aria-hidden="true">· </span>
                {detail}
              </span>
            </>
          )}
        </span>
        <button
          ref={ref}
          type="button"
          className="jp-chip__remove"
          aria-label={t("matchPrefs.removeChip", { label })}
          onClick={onRemove}
          onKeyDown={(e) => {
            if (e.key === "Delete" || e.key === "Backspace") {
              e.preventDefault();
              onRemove();
            }
          }}
        >
          <X size={14} aria-hidden="true" />
        </button>
      </span>
    );
  }
);
