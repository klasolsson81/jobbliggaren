"use client";

// "use client": each switch saves optimistically in its own transition, reverts a refused change and shows its outcome
// under itself. None of that runs in a Server Component.

import { useId, useRef, useState, useTransition } from "react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import type { DigestCadence, MailName } from "@/lib/dto/me";
import { updateDigestCadenceAction, updateMailChoicesAction } from "@/lib/actions/me";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { Segment } from "@/components/ui/segment";
import { Outcome } from "./write-outcome";
import { SwitchUnit, joinIds, useControlWrite, useFocusKeeper } from "./settings-control";

interface NotificationsSectionProps {
  /** Whether new ads are watched for the user (row 7). A match mail turns it on. */
  readonly watchOn: boolean;
  readonly topDirect: boolean;
  readonly topInReport: boolean;
  readonly strongInReport: boolean;
  readonly goodInReport: boolean;
  readonly follow: boolean;
  readonly criterion: boolean;
  readonly cadence: DigestCadence;
}

/**
 * The E-postnotiser card of /mina-sidor/notiser (ADR 0217, #1665): what is mailed, one switch each, and how often the report
 * comes. Each switch is the consent to its mail (GDPR Art. 6(1)(a)/7) and is described by the text at the top; none is
 * hidden or locked by another. "Rapporten" is a heading, since a report with nothing in it is not sent.
 *
 * A mail about matches needs the watch for new ads (row 7). Turning one on turns the watch on in the same act, so the text
 * that covers it stands at the top whenever the watch is off, and describes those four switches. Which text stood there is
 * sent with the yes: if the page showed the watch as on and it has been turned off elsewhere, the API refuses it, and the
 * page read again shows the text. The watch is turned off on Matchning, which ends these mails.
 */
export function NotificationsSection(props: NotificationsSectionProps) {
  const t = useTranslations("settings");
  const tp = useTranslations("pages.minaSidor");
  const id = useId();
  const consentId = `${id}-consent`;
  const watchId = `${id}-watch`;
  const reportId = `${id}-report`;
  const reportHintId = `${id}-report-hint`;
  const cadenceHintId = `${id}-cadence-hint`;
  const cadenceErrorId = `${id}-cadence-error`;

  const saves = {
    topDirect: useTransition(),
    top: useTransition(),
    strong: useTransition(),
    good: useTransition(),
    follow: useTransition(),
    criterion: useTransition(),
    cadence: useTransition(),
  };
  const topDirectUnit = useRef<HTMLDivElement>(null);
  const topUnit = useRef<HTMLDivElement>(null);
  const strongUnit = useRef<HTMLDivElement>(null);
  const goodUnit = useRef<HTMLDivElement>(null);
  const followUnit = useRef<HTMLDivElement>(null);
  const criterionUnit = useRef<HTMLDivElement>(null);
  const cadenceUnit = useRef<HTMLDivElement>(null);
  const focus = useFocusKeeper(Object.values(saves).some(([saving]) => saving));

  // The text a match mail is turned on under stays for the visit, so the rows never move under the next press. It stands
  // whenever the watch is off now, also when it was on as the page opened.
  const [openedWithWatchOn] = useState(props.watchOn);
  const textCoversWatch = !(props.watchOn && openedWithWatchOn);
  const mail = (name: MailName, aboutMatches: boolean) => (enabled: boolean) =>
    updateMailChoicesAction({ mails: [name], enabled, grantsWatch: enabled && aboutMatches && textCoversWatch });

  const topDirect = useControlWrite(props.topDirect, mail("topMatch", true), true, saves.topDirect, topDirectUnit, focus);
  const top = useControlWrite(props.topInReport, mail("topMatchInReport", true), true, saves.top, topUnit, focus);
  const strong = useControlWrite(props.strongInReport, mail("strongMatchInReport", true), true, saves.strong, strongUnit, focus);
  const good = useControlWrite(props.goodInReport, mail("goodMatchInReport", true), true, saves.good, goodUnit, focus);
  const follow = useControlWrite(props.follow, mail("followedCompany", false), true, saves.follow, followUnit, focus);
  const criterion = useControlWrite(props.criterion, mail("criterionAds", false), true, saves.criterion, criterionUnit, focus);

  const reportOn = top.value || strong.value || good.value || follow.value || criterion.value;
  const cadence = useControlWrite(props.cadence, (next) => updateDigestCadenceAction({ cadence: next }), reportOn, saves.cadence, cadenceUnit, focus);

  const matchDescribedBy = joinIds(consentId, watchId);

  return (
    <section className="jp-card" onFocus={focus.onFocus}>
      <h2 className="jp-card__title">{tp("sections.notiser")}</h2>

      <div className="jp-settings-group jp-settings-field">
        <p id={consentId} className="jp-settings-field__hint">{t("mailChoices.consent")}</p>
        <p id={watchId} className="jp-settings-field__hint">
          {t.rich(textCoversWatch ? "mailChoices.watchOff" : "mailChoices.watchOn", {
            matchning: (chunks) => (
              <Link href={MATCH_SETTINGS_HREF} className={TEXT_LINK}>
                {chunks}
              </Link>
            ),
          })}
        </p>
      </div>

      <SwitchUnit
        write={topDirect}
        unitRef={topDirectUnit}
        errorId={`${id}-top-direct-error`}
        label={t("mailChoices.topDirect")}
        description={t("mailChoices.topDirectHint")}
        describedBy={matchDescribedBy}
        className="jp-settings-group jp-settings-control jp-settings-control--master"
      />

      <div className="jp-settings-group" role="group" aria-labelledby={reportId} aria-describedby={reportHintId}>
        <h3 id={reportId} className="jp-settings-group__title">
          {t("mailChoices.report")}
        </h3>
        <p id={reportHintId} className="jp-settings-field__hint">
          {t("mailChoices.reportHint")}
        </p>
        <div className="jp-settings-parts">
          <div>
          <SwitchUnit write={top} unitRef={topUnit} errorId={`${id}-top-error`} label={t("mailChoices.top")} description={t("mailChoices.topHint")} describedBy={matchDescribedBy} />
          <SwitchUnit write={strong} unitRef={strongUnit} errorId={`${id}-strong-error`} label={t("mailChoices.strong")} describedBy={matchDescribedBy} />
          <SwitchUnit write={good} unitRef={goodUnit} errorId={`${id}-good-error`} label={t("mailChoices.good")} describedBy={matchDescribedBy} />
          <SwitchUnit write={follow} unitRef={followUnit} errorId={`${id}-follow-error`} label={t("mailChoices.follow")} describedBy={consentId} />
          <SwitchUnit write={criterion} unitRef={criterionUnit} errorId={`${id}-criterion-error`} label={t("mailChoices.criterion")} describedBy={consentId} />
          </div>
          {reportOn && (
            <div ref={cadenceUnit} className="jp-settings-field jp-settings-control">
              <span className="jp-settings-parts__label">{t("backgroundMatch.cadenceLabel")}</span>
              <Segment
                aria-label={t("backgroundMatch.cadenceLabel")}
                aria-describedby={joinIds(cadenceHintId, cadence.outcome?.ok === false && cadenceErrorId)}
                value={cadence.value}
                onChange={cadence.change}
                options={[
                  { value: "Daily", label: t("backgroundMatch.cadenceDaily") },
                  { value: "Weekly", label: t("backgroundMatch.cadenceWeekly") },
                ]}
                pending={cadence.saving}
              />
              <p id={cadenceHintId} className="jp-settings-field__hint">
                {t("backgroundMatch.cadenceHint")}
              </p>
              <Outcome id={cadenceErrorId} outcome={cadence.outcome} />
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
