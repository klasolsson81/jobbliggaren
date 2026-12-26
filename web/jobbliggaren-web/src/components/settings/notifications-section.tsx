"use client";

// "use client": the card holds its switches and the cadence, saves each change optimistically in its
// own transition, reverts a refused one, shows each outcome under the control that saved, and moves
// focus when a change removes the focused control. None of that runs in a Server Component.

import { useId, useRef, useTransition } from "react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import type { DigestCadence } from "@/lib/dto/me";
import {
  updateCriterionAdMailConsentAction,
  updateDigestCadenceAction,
  updateFollowedCompanyNotificationConsentAction,
  updateGoodMatchReportMailAction,
  updateMatchSummaryMailAction,
  updateNotificationMailConsentAction,
  updateTopMatchMailAction,
} from "@/lib/actions/me";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { Segment, type SegmentOption } from "@/components/ui/segment";
import { Outcome } from "./write-outcome";
import {
  type ControlWrite,
  SwitchUnit,
  WithdrawUnit,
  joinIds,
  useControlWrite,
  useFocusKeeper,
} from "./settings-control";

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
  /** Whether the report lists the good matches (row 23, #1665). The first yes to e-mail turns it on (ADR 0203). */
  readonly initialGoodInReportEnabled: boolean;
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
 * write. Every other switch renders only while it is on (ADR 0203, Amendment 2026-12-24): the match mails, while the
 * matching consent is on too, with one passive line naming where matching is turned off; the followed-company and the
 * Branschbevakning mail consents (rows 8 and 22); and the cadence the report's sections share (ADR 0087 D2), while a
 * section it paces can be sent.
 *
 * While the e-mail consent is off, a consent of row 8 or 22 that is on is one line with a button that withdraws it, since
 * a withdrawal may not take granting another consent first (GDPR Art. 7(3)).
 *
 * The good matches in the report are a choice under the summary's switch, shown with the group whether the summary is on
 * or not. A yes to e-mail is sent with the version of the text it was given under, since that text decides whether the
 * yes covers them (#1665).
 *
 * Hidden controls are unmounted and keep their saved values. One write per control, each carrying only its own value.
 */
export function NotificationsSection({
  initialMailConsentEnabled,
  matchConsent,
  initialTopMatchEnabled,
  initialSummaryEnabled,
  initialGoodInReportEnabled,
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
    goodError: `${id}-good-error`,
    followTitle: `${id}-follow`,
    followError: `${id}-follow-error`,
    followLine: `${id}-follow-line`,
    criterionTitle: `${id}-criterion`,
    criterionError: `${id}-criterion-error`,
    criterionLine: `${id}-criterion-line`,
    cadenceHint: `${id}-cadence-hint`,
    cadenceError: `${id}-cadence-error`,
  };

  const saves = {
    mail: useTransition(),
    top: useTransition(),
    summary: useTransition(),
    good: useTransition(),
    follow: useTransition(),
    criterion: useTransition(),
    cadence: useTransition(),
  };
  const focus = useFocusKeeper(Object.values(saves).some(([saving]) => saving));

  // Each unit's ref stands alone: the compiler lint reads any object holding a ref as a ref.
  const mailUnit = useRef<HTMLDivElement>(null);
  const topUnit = useRef<HTMLDivElement>(null);
  const summaryUnit = useRef<HTMLDivElement>(null);
  const goodUnit = useRef<HTMLDivElement>(null);
  const followUnit = useRef<HTMLDivElement>(null);
  const criterionUnit = useRef<HTMLDivElement>(null);
  const cadenceUnit = useRef<HTMLDivElement>(null);

  const mail = useControlWrite(
    initialMailConsentEnabled,
    (enabled) =>
      updateNotificationMailConsentAction({ enabled, textVersion: t("notificationMailConsent.textVersion") }),
    true,
    saves.mail,
    mailUnit,
    focus,
  );

  const follow = useControlWrite(
    initialFollowEnabled,
    (enabled) => updateFollowedCompanyNotificationConsentAction({ enabled }),
    mail.value,
    saves.follow,
    followUnit,
    focus,
  );
  const criterion = useControlWrite(
    initialCriterionEnabled,
    (enabled) => updateCriterionAdMailConsentAction({ enabled }),
    mail.value,
    saves.criterion,
    criterionUnit,
    focus,
  );

  // The line goes with its consent, so focus goes to the e-mail switch.
  function withdraw(consent: ControlWrite<boolean>) {
    consent.change(false);
    focus.started(mailUnit);
  }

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
  const good = useControlWrite(
    initialGoodInReportEnabled,
    (enabled) => updateGoodMatchReportMailAction({ enabled }),
    matchMailsShown,
    saves.good,
    goodUnit,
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
          <SwitchUnit
            write={good}
            unitRef={goodUnit}
            errorId={ids.goodError}
            label={t("backgroundMatch.goodInReportLabel")}
            description={t("backgroundMatch.goodInReportDescription")}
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

      {mail.value && (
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
          />
        </section>
      )}

      {mail.value && (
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
          />
        </section>
      )}

      {!mail.value && (follow.value || follow.saving) && (
        <WithdrawUnit
          write={follow}
          unitRef={followUnit}
          textId={ids.followLine}
          errorId={ids.followError}
          text={t("followedCompanyNotifications.mailOffLine")}
          action={t("notices.withdraw")}
          actionLabel={t("followedCompanyNotifications.withdrawLabel")}
          onWithdraw={() => withdraw(follow)}
        />
      )}

      {!mail.value && (criterion.value || criterion.saving) && (
        <WithdrawUnit
          write={criterion}
          unitRef={criterionUnit}
          textId={ids.criterionLine}
          errorId={ids.criterionError}
          text={t("criterionAdMailConsent.mailOffLine")}
          action={t("notices.withdraw")}
          actionLabel={t("criterionAdMailConsent.withdrawLabel")}
          onWithdraw={() => withdraw(criterion)}
        />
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
