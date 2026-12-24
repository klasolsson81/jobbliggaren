"use client";

// "use client": the card holds its switches and the cadence, saves each change optimistically in its
// own transition, reverts a refused one, shows each outcome under the control that saved, and moves
// focus when a change removes the focused control. None of that runs in a Server Component.

import { useId, useRef, useState, useTransition } from "react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import type { DigestCadence } from "@/lib/dto/me";
import {
  updateCriterionAdMailConsentAction,
  updateDigestCadenceAction,
  updateFollowedCompanyNotificationConsentAction,
  updateMatchSummaryMailAction,
  updateNotificationMailConsentAction,
  updateTopMatchMailAction,
} from "@/lib/actions/me";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { Segment, type SegmentOption } from "@/components/ui/segment";
import { Outcome } from "./write-outcome";
import { SwitchUnit, joinIds, useControlWrite, useFocusKeeper } from "./settings-control";

interface NotificationsSectionProps {
  /** The saved e-mail consent (#2413; default off, Art. 6(1)(a)/7), the channel every notification mail passes through. */
  readonly initialMailConsentEnabled: boolean;
  /**
   * The saved background-match consent (row 7). Read only: it is given and withdrawn on Matchning, and this page only
   * decides from it whether the match mails render (security V45).
   */
  readonly matchConsent: boolean;
  readonly initialTopMatchEnabled: boolean;
  readonly initialSummaryEnabled: boolean;
  /** The saved followed-company mail consent (row 8; default off, Art. 6(1)(a)/7). */
  readonly initialFollowEnabled: boolean;
  /** The saved Branschbevakning mail consent (row 22, #1665; default off, Art. 6(1)(a)/7). */
  readonly initialCriterionEnabled: boolean;
  readonly initialCadence: DigestCadence;
}

/**
 * The E-postnotiser card of /mina-sidor/notiser (#1891, #2107, #2402, #2413): what is mailed and how often, and nothing
 * else. What reaches the bell is set in the bell itself.
 *
 * The e-mail consent comes first with its bound text (ADR 0144 Decision 4), always renders, and is locked only by its own
 * write. Under it: the match mails, while the e-mail consent and the matching consent are both on, with one passive line
 * naming where matching is turned off; the followed-company and the Branschbevakning mail consents (rows 8 and 22); and
 * the cadence the report's sections share (ADR 0087 D2), while a section it paces can be sent.
 *
 * Rows 8 and 22 each render while the e-mail consent is on, while they are on, and while they are pinned. A row's own
 * change never clears its pin, so the switch is never unmounted by its own change. With the e-mail consent off it carries
 * a line saying it is not sent.
 *
 * Hidden controls are unmounted and keep their saved values. One write per control, each carrying only its own value.
 */
export function NotificationsSection({
  initialMailConsentEnabled,
  matchConsent,
  initialTopMatchEnabled,
  initialSummaryEnabled,
  initialFollowEnabled,
  initialCriterionEnabled,
  initialCadence,
}: NotificationsSectionProps) {
  const t = useTranslations("settings");
  const tp = useTranslations("pages.minaSidor");
  const id = useId();
  const ids = {
    mailError: `${id}-mail-error`,
    matchesTitle: `${id}-matches`,
    topError: `${id}-top-error`,
    summaryError: `${id}-summary-error`,
    followTitle: `${id}-follow`,
    followError: `${id}-follow-error`,
    criterionTitle: `${id}-criterion`,
    criterionError: `${id}-criterion-error`,
    paused: `${id}-paused`,
    criterionPaused: `${id}-criterion-paused`,
    cadenceHint: `${id}-cadence-hint`,
    cadenceError: `${id}-cadence-error`,
  };

  const saves = {
    mail: useTransition(),
    top: useTransition(),
    summary: useTransition(),
    follow: useTransition(),
    criterion: useTransition(),
    cadence: useTransition(),
  };
  const focus = useFocusKeeper(Object.values(saves).some(([saving]) => saving));

  // Each unit's ref stands alone: the compiler lint reads any object holding a ref as a ref.
  const mailUnit = useRef<HTMLDivElement>(null);
  const topUnit = useRef<HTMLDivElement>(null);
  const summaryUnit = useRef<HTMLDivElement>(null);
  const followUnit = useRef<HTMLDivElement>(null);
  const criterionUnit = useRef<HTMLDivElement>(null);
  const cadenceUnit = useRef<HTMLDivElement>(null);

  const mail = useControlWrite(
    initialMailConsentEnabled,
    (enabled) => updateNotificationMailConsentAction({ enabled }),
    true,
    saves.mail,
    mailUnit,
    focus,
  );

  // The pins of rows 8 and 22.
  const [pin, setPin] = useState({
    mail: initialMailConsentEnabled,
    follow: initialFollowEnabled,
    criterion: initialCriterionEnabled,
  });
  const followPinned = pin.mail === mail.value && pin.follow;
  const criterionPinned = pin.mail === mail.value && pin.criterion;
  const follow = useControlWrite(
    initialFollowEnabled,
    (enabled) => updateFollowedCompanyNotificationConsentAction({ enabled }),
    (on) => mail.value || on || followPinned,
    saves.follow,
    followUnit,
    focus,
  );
  const criterion = useControlWrite(
    initialCriterionEnabled,
    (enabled) => updateCriterionAdMailConsentAction({ enabled }),
    (on) => mail.value || on || criterionPinned,
    saves.criterion,
    criterionUnit,
    focus,
  );
  if (pin.mail !== mail.value) {
    setPin({ mail: mail.value, follow: follow.value, criterion: criterion.value });
  } else if ((follow.value && !pin.follow) || (criterion.value && !pin.criterion)) {
    setPin({
      mail: pin.mail,
      follow: pin.follow || follow.value,
      criterion: pin.criterion || criterion.value,
    });
  }
  const followShown = mail.value || follow.value || followPinned;
  const criterionShown = mail.value || criterion.value || criterionPinned;

  const matchMailsShown = mail.value && matchConsent;
  const top = useControlWrite(
    initialTopMatchEnabled,
    (enabled) => updateTopMatchMailAction({ enabled }),
    matchMailsShown,
    saves.top,
    topUnit,
    focus,
  );
  const summary = useControlWrite(
    initialSummaryEnabled,
    (enabled) => updateMatchSummaryMailAction({ enabled }),
    matchMailsShown,
    saves.summary,
    summaryUnit,
    focus,
  );
  const cadenceShown = mail.value && ((matchConsent && summary.value) || follow.value || criterion.value);
  const cadence = useControlWrite(
    initialCadence,
    (next) => updateDigestCadenceAction({ cadence: next }),
    cadenceShown,
    saves.cadence,
    cadenceUnit,
    focus,
  );

  const cadenceOptions: ReadonlyArray<SegmentOption<DigestCadence>> = [
    { value: "Daily", label: t("backgroundMatch.cadenceDaily") },
    { value: "Weekly", label: t("backgroundMatch.cadenceWeekly") },
  ];

  return (
    <section className="jp-card" onFocus={focus.onFocus}>
      <h2 className="jp-card__title">{tp("sections.notiser")}</h2>

      <SwitchUnit
        write={mail}
        unitRef={mailUnit}
        errorId={ids.mailError}
        label={t("notificationMailConsent.toggleLabel")}
        description={t("notificationMailConsent.toggleDescription")}
        className="jp-settings-group jp-settings-control jp-settings-control--master"
      />

      {matchMailsShown && (
        <section className="jp-settings-group" aria-labelledby={ids.matchesTitle}>
          <h3 id={ids.matchesTitle} className="jp-settings-group__title">
            {t("notices.matchesTitle")}
          </h3>
          <SwitchUnit
            write={top}
            unitRef={topUnit}
            errorId={ids.topError}
            label={t("backgroundMatch.topMatchLabel")}
            description={t("backgroundMatch.topMatchDescription")}
          />
          <SwitchUnit
            write={summary}
            unitRef={summaryUnit}
            errorId={ids.summaryError}
            label={t("backgroundMatch.summaryLabel")}
            description={t("backgroundMatch.summaryDescription")}
          />
          <p className="jp-settings-control__status">
            {t.rich("notices.matchOffWhere", {
              matchning: (chunks) => (
                <Link href={MATCH_SETTINGS_HREF} className={TEXT_LINK}>
                  {chunks}
                </Link>
              ),
            })}
          </p>
        </section>
      )}

      {followShown && (
        <section className="jp-settings-group" aria-labelledby={ids.followTitle}>
          <h3 id={ids.followTitle} className="jp-settings-group__title">
            {t("notices.followTitle")}
          </h3>
          <SwitchUnit
            write={follow}
            unitRef={followUnit}
            errorId={ids.followError}
            label={t("followedCompanyNotifications.toggleLabel")}
            description={t("followedCompanyNotifications.toggleDescription")}
            status={mail.value ? undefined : { id: ids.paused, text: t("notices.mailPaused") }}
          />
        </section>
      )}

      {criterionShown && (
        <section className="jp-settings-group" aria-labelledby={ids.criterionTitle}>
          <h3 id={ids.criterionTitle} className="jp-settings-group__title">
            {t("notices.criterionTitle")}
          </h3>
          <SwitchUnit
            write={criterion}
            unitRef={criterionUnit}
            errorId={ids.criterionError}
            label={t("criterionAdMailConsent.toggleLabel")}
            description={t("criterionAdMailConsent.toggleDescription")}
            status={mail.value ? undefined : { id: ids.criterionPaused, text: t("notices.mailPaused") }}
          />
        </section>
      )}

      {cadenceShown && (
        <div
          ref={cadenceUnit}
          className="jp-settings-group jp-settings-field jp-settings-control"
        >
          <span className="jp-settings-field__label">{t("backgroundMatch.cadenceLabel")}</span>
          <Segment
            aria-label={t("backgroundMatch.cadenceLabel")}
            aria-describedby={joinIds(
              ids.cadenceHint,
              cadence.outcome?.ok === false && ids.cadenceError,
            )}
            value={cadence.value}
            onChange={cadence.change}
            options={cadenceOptions}
            pending={cadence.saving}
          />
          <p id={ids.cadenceHint} className="jp-settings-field__hint">
            {t("backgroundMatch.cadenceHint", { matching: matchConsent ? "on" : "off" })}
          </p>
          <Outcome id={ids.cadenceError} outcome={cadence.outcome} />
        </div>
      )}
    </section>
  );
}
