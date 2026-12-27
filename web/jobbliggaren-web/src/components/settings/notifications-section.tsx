"use client";

// "use client": the card holds its switches and the cadence, saves each change optimistically in its
// own transition, reverts a refused one, shows each outcome under the control that saved, and moves
// focus when a change removes the focused control. None of that runs in a Server Component.

import { useId, useMemo, useRef, useTransition } from "react";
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
  updatePeriodicReportMailAction,
  updateTopMatchMailAction,
  updateTopMatchReportMailAction,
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
  /** Whether the report is sent at all (ADR 0164, #1665). The match choices under it keep their values. */
  readonly initialReportEnabled: boolean;
  /** Whether the report lists the top matches (row 24, #1665). The first yes to e-mail turns it on (ADR 0203). */
  readonly initialTopInReportEnabled: boolean;
  readonly initialStrongInReportEnabled: boolean;
  /** Whether the report lists the good matches (row 23, #1665), turned on in the same way. */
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
 * There are two mails, and each has one switch: Toppmatchningar direkt and Rapporten. What the report contains, top
 * matches among it, and how often it comes are chosen under Rapporten and render only while it is on (#1665).
 *
 * The e-mail consent comes first with its bound text (ADR 0144 Decision 4), always renders, and is locked only by its own
 * write. Every other switch renders only while it is on (ADR 0203, Amendment 2026-12-24), and the matches' switches only
 * while the matching consent is on too, with one passive line naming where matching is turned off.
 *
 * Turning e-mail or the report off withdraws the consents of rows 8 and 22 in the same save, so neither can stand while
 * its switch is not shown (ADR 0164, GDPR Art. 7(3)), and both are off when the switch above them is on again.
 *
 * A yes to e-mail is sent with the version of the text it was given under, since that text decides whether the yes covers
 * the top and the good matches in the report (#1665).
 *
 * Hidden controls are unmounted, and the others keep their saved values. One write per control, each carrying only its own value.
 */
export function NotificationsSection({
  initialMailConsentEnabled,
  matchConsent,
  initialTopMatchEnabled,
  initialReportEnabled,
  initialTopInReportEnabled,
  initialStrongInReportEnabled,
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
    topError: `${id}-top-error`,
    reportError: `${id}-report-error`,
    contentLabel: `${id}-report-content`,
    topInReportError: `${id}-top-in-report-error`,
    strongError: `${id}-strong-error`,
    goodError: `${id}-good-error`,
    followError: `${id}-follow-error`,
    criterionError: `${id}-criterion-error`,
    cadenceHint: `${id}-cadence-hint`,
    cadenceError: `${id}-cadence-error`,
  };

  const saves = {
    mail: useTransition(),
    top: useTransition(),
    report: useTransition(),
    topInReport: useTransition(),
    strong: useTransition(),
    good: useTransition(),
    follow: useTransition(),
    criterion: useTransition(),
    cadence: useTransition(),
  };
  // Each unit's ref stands alone: the compiler lint reads any object holding a ref as a ref.
  const mailUnit = useRef<HTMLDivElement>(null);
  const topUnit = useRef<HTMLDivElement>(null);
  const reportUnit = useRef<HTMLDivElement>(null);
  const topInReportUnit = useRef<HTMLDivElement>(null);
  const strongUnit = useRef<HTMLDivElement>(null);
  const goodUnit = useRef<HTMLDivElement>(null);
  const followUnit = useRef<HTMLDivElement>(null);
  const criterionUnit = useRef<HTMLDivElement>(null);
  const cadenceUnit = useRef<HTMLDivElement>(null);
  const unitsAbove = useMemo(() => [reportUnit, mailUnit], []);
  const focus = useFocusKeeper(Object.values(saves).some(([saving]) => saving), unitsAbove);

  const mail = useControlWrite(
    initialMailConsentEnabled,
    (enabled) =>
      updateNotificationMailConsentAction({ enabled, textVersion: t("notificationMailConsent.textVersion") }),
    true,
    saves.mail,
    mailUnit,
    focus,
  );

  const report = useControlWrite(
    initialReportEnabled,
    (enabled) => updatePeriodicReportMailAction({ enabled }),
    mail.value,
    saves.report,
    reportUnit,
    focus,
  );
  const partsShown = mail.value && report.value;

  const follow = useControlWrite(
    initialFollowEnabled,
    (enabled) => updateFollowedCompanyNotificationConsentAction({ enabled }),
    partsShown,
    saves.follow,
    followUnit,
    focus,
  );
  const criterion = useControlWrite(
    initialCriterionEnabled,
    (enabled) => updateCriterionAdMailConsentAction({ enabled }),
    partsShown,
    saves.criterion,
    criterionUnit,
    focus,
  );

  // A yes saved just before the report or all e-mail was turned off ended with it, and the reads between may never have
  // been rendered. What the page was last read with is then what holds.
  if (!partsShown && !mail.saving && !report.saving) {
    for (const consent of [follow, criterion]) {
      if (!consent.saving && consent.differsFromStored) consent.showStored();
    }
  }

  // A yes the server refused because e-mail or the report was turned off elsewhere: its switch is gone from the page read
  // again, so the switch that is off says it. Which one comes from that read, never from the refusal, and nothing is said
  // when the user turned it off themself. While both are on, the refusal stands at its own switch and names no reason.
  const off = !mail.value ? mail : !report.value ? report : null;
  for (const consent of [follow, criterion]) {
    if (!consent.conflict || off === null) continue;
    consent.forgetConflict();
    if (!off.chosenHere) off.tell(t(off === mail ? "notices.notSavedMailOff" : "notices.notSavedReportOff"));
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
  const topInReport = useControlWrite(
    initialTopInReportEnabled,
    (enabled) => updateTopMatchReportMailAction({ enabled }),
    partsShown && matchConsent,
    saves.topInReport,
    topInReportUnit,
    focus,
  );
  const strong = useControlWrite(
    initialStrongInReportEnabled,
    (enabled) => updateMatchSummaryMailAction({ enabled }),
    partsShown && matchConsent,
    saves.strong,
    strongUnit,
    focus,
  );
  const good = useControlWrite(
    initialGoodInReportEnabled,
    (enabled) => updateGoodMatchReportMailAction({ enabled }),
    partsShown && matchConsent,
    saves.good,
    goodUnit,
    focus,
  );
  const cadence = useControlWrite(
    initialCadence,
    (next) => updateDigestCadenceAction({ cadence: next }),
    partsShown,
    saves.cadence,
    cadenceUnit,
    focus,
  );

  const cadenceOptions: ReadonlyArray<SegmentOption<DigestCadence>> = [
    { value: "Daily", label: t("backgroundMatch.cadenceDaily") },
    { value: "Weekly", label: t("backgroundMatch.cadenceWeekly") },
  ];

  // With every choice under Innehåll off, the report has nothing to send however often it is set to come.
  const reportHasContent =
    (matchConsent && (topInReport.value || strong.value || good.value)) || follow.value || criterion.value;

  return (
    <section className="jp-card" onFocus={focus.onFocus}>
      <h2 className="jp-card__title">{tp("sections.notiser")}</h2>

      <div className="jp-settings-group">
        <SwitchUnit
          write={mail}
          unitRef={mailUnit}
          errorId={ids.mailError}
          label={t("notificationMailConsent.toggleLabel")}
          description={t("notificationMailConsent.toggleDescription")}
          className="jp-settings-control jp-settings-control--master"
        />
        {/* It governs both mails, so it stands above them, and outside the consent's own bound text. */}
        {matchMailsShown && (
          <p className="jp-settings-control__status">
            {t.rich("notices.matchOffWhere", {
              matchning: (chunks) => (
                <Link href={MATCH_SETTINGS_HREF} className={TEXT_LINK}>
                  {chunks}
                </Link>
              ),
            })}
          </p>
        )}
      </div>

      {matchMailsShown && (
        <SwitchUnit
          write={top}
          unitRef={topUnit}
          errorId={ids.topError}
          label={t("backgroundMatch.topMatchLabel")}
          description={t("backgroundMatch.topMatchDescription")}
          className="jp-settings-group jp-settings-control jp-settings-control--master"
        />
      )}

      {mail.value && (
        <div className="jp-settings-group">
          <SwitchUnit
            write={report}
            unitRef={reportUnit}
            errorId={ids.reportError}
            label={t("reportMail.toggleLabel")}
            description={t("reportMail.toggleDescription")}
            className="jp-settings-control jp-settings-control--master"
          />
          {partsShown && (
            <div className="jp-settings-parts">
              <div role="group" aria-labelledby={ids.contentLabel}>
                <p id={ids.contentLabel} className="jp-settings-parts__label">
                  {t("reportMail.contentLabel")}
                </p>
                {matchConsent && (
                  <>
                    <SwitchUnit
                      write={topInReport}
                      unitRef={topInReportUnit}
                      errorId={ids.topInReportError}
                      label={t("backgroundMatch.topInReportLabel")}
                      description={t("backgroundMatch.topInReportDescription")}
                    />
                    <SwitchUnit
                      write={strong}
                      unitRef={strongUnit}
                      errorId={ids.strongError}
                      label={t("backgroundMatch.summaryLabel")}
                    />
                    <SwitchUnit
                      write={good}
                      unitRef={goodUnit}
                      errorId={ids.goodError}
                      label={t("backgroundMatch.goodInReportLabel")}
                      description={t("backgroundMatch.goodInReportDescription")}
                    />
                  </>
                )}
                <SwitchUnit
                  write={follow}
                  unitRef={followUnit}
                  errorId={ids.followError}
                  label={t("followedCompanyNotifications.toggleLabel")}
                  description={t("followedCompanyNotifications.toggleDescription")}
                />
                <SwitchUnit
                  write={criterion}
                  unitRef={criterionUnit}
                  errorId={ids.criterionError}
                  label={t("criterionAdMailConsent.toggleLabel")}
                  description={t("criterionAdMailConsent.toggleDescription")}
                />
              </div>
              <div ref={cadenceUnit} className="jp-settings-field jp-settings-control">
                <span className="jp-settings-parts__label">{t("backgroundMatch.cadenceLabel")}</span>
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
                  {t(reportHasContent ? "backgroundMatch.cadenceHint" : "reportMail.contentMissing")}
                </p>
                <Outcome id={ids.cadenceError} outcome={cadence.outcome} />
              </div>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
