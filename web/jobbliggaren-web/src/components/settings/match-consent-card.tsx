"use client";

// "use client": the switch saves optimistically in its own transition, reverts a refused change, shows
// its outcome under itself and keeps focus while its write is pending. None of that runs in a Server Component.

import { useId, useRef, useTransition } from "react";
import { useTranslations } from "next-intl";
import { updateNotificationConsentAction } from "@/lib/actions/me";
import { SwitchUnit, useControlWrite, useFocusKeeper } from "./settings-control";

/**
 * Row 7 on Matchning (#2402): the background-match consent, "Matcha nya annonser åt mig", as the first group of the
 * page with its own heading and its own write (security V46, keeping ADR 0164's V2). It renders on the profile read
 * alone, never behind the taxonomy, the degraded card or the profile's content, and is never part of the match
 * profile's save; no profile control depends on it. Its bound text (ADR 0144 Decision 4) describes the switch, and the
 * switch is locked only by its own pending write.
 */
export function MatchConsentCard({ initialEnabled }: { initialEnabled: boolean }) {
  const t = useTranslations("settings");
  const id = useId();
  const titleId = `${id}-title`;
  const errorId = `${id}-error`;
  const save = useTransition();
  const focus = useFocusKeeper(save[0]);
  const unit = useRef<HTMLDivElement>(null);
  const consent = useControlWrite(
    initialEnabled,
    (enabled) => updateNotificationConsentAction({ enabled }),
    true,
    save,
    unit,
    focus,
  );

  return (
    <section className="jp-card" aria-labelledby={titleId} onFocus={focus.onFocus}>
      <h2 id={titleId} className="jp-card__title">
        {t("matchConsent.title")}
      </h2>
      <SwitchUnit
        write={consent}
        unitRef={unit}
        errorId={errorId}
        label={t("backgroundMatch.toggleLabel")}
        description={t("backgroundMatch.toggleDescription")}
      />
    </section>
  );
}
