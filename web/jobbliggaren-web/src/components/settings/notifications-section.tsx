"use client";

// "use client": the card holds its switches and the cadence, saves each change optimistically in its
// own transition, reverts a refused one, shows each outcome under the control that saved, and moves
// focus when a change removes or disables the focused control. None of that runs in a Server Component.

import { useId, useRef, useTransition } from "react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import type { DigestCadence } from "@/lib/dto/me";
import {
  updateDigestCadenceAction,
  updateFollowedCompanyNotificationConsentAction,
  updateMatchSummaryMailAction,
  updateNotificationMailAction,
  updateTopMatchMailAction,
} from "@/lib/actions/me";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { Segment, type SegmentOption } from "@/components/ui/segment";
import { Outcome } from "./write-outcome";
import { SwitchUnit, joinIds, useControlWrite, useFocusKeeper } from "./settings-control";

interface NotificationsSectionProps {
  /** Every notification mail on, or paused (ADR 0164). A pause, never a consent. */
  readonly initialMailEnabled: boolean;
  /**
   * The saved background-match consent (row 7). Read only: since #2402 it is given and withdrawn on Matchning, and
   * this page only decides from it whether anything about matching renders (security V45).
   */
  readonly matchConsent: boolean;
  readonly initialTopMatchEnabled: boolean;
  readonly initialSummaryEnabled: boolean;
  /** The saved followed-company mail consent (default off, Art. 6(1)(a)/7). */
  readonly initialFollowEnabled: boolean;
  readonly initialCadence: DigestCadence;
}

/**
 * The E-postnotiser card of /mina-sidor/notiser (#1891, #2107, #2402): what is mailed and how often, and nothing else.
 * The e-mail switch first, then the match mails, the followed-company mail consent (row 8), and the cadence the summary
 * and the follow mail share (ADR 0087 D2). What reaches the bell is set in the bell itself.
 *
 * The match mails' group renders only while the matching consent is on (security V45): it holds the Toppmatch and
 * summary switches, which render while the e-mail switch is on too, and one passive line naming where matching is
 * turned off. With the consent off, nothing on this page is about matching: no line, no link, no switch.
 *
 * Row 8 carries its bound text (ADR 0144 Decision 4), always renders, and is locked only by its own write (security
 * V2). Hidden controls keep their saved values. The cadence renders while a mail it paces can be sent.
 *
 * One write per control, each carrying only its own value.
 */
export function NotificationsSection({
  initialMailEnabled,
  matchConsent,
  initialTopMatchEnabled,
  initialSummaryEnabled,
  initialFollowEnabled,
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
    paused: `${id}-paused`,
    cadenceHint: `${id}-cadence-hint`,
    cadenceError: `${id}-cadence-error`,
  };

  const saves = {
    mail: useTransition(),
    top: useTransition(),
    summary: useTransition(),
    follow: useTransition(),
    cadence: useTransition(),
  };
  const focus = useFocusKeeper(Object.values(saves).some(([saving]) => saving));

  // Each unit's ref stands alone: the compiler lint reads any object holding a ref as a ref.
  const mailUnit = useRef<HTMLDivElement>(null);
  const topUnit = useRef<HTMLDivElement>(null);
  const summaryUnit = useRef<HTMLDivElement>(null);
  const followUnit = useRef<HTMLDivElement>(null);
  const cadenceUnit = useRef<HTMLDivElement>(null);

  const mail = useControlWrite(
    initialMailEnabled,
    (enabled) => updateNotificationMailAction({ enabled }),
    true,
    saves.mail,
    mailUnit,
    focus,
  );
  const follow = useControlWrite(
    initialFollowEnabled,
    (enabled) => updateFollowedCompanyNotificationConsentAction({ enabled }),
    true,
    saves.follow,
    followUnit,
    focus,
  );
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
  const cadenceShown = mail.value && ((matchConsent && summary.value) || follow.value);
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
        label={t("notices.mailLabel")}
        className="jp-settings-group jp-settings-control jp-settings-control--master"
      />

      {matchConsent && (
        <section className="jp-settings-group" aria-labelledby={ids.matchesTitle}>
          <h3 id={ids.matchesTitle} className="jp-settings-group__title">
            {t("notices.matchesTitle")}
          </h3>
          <p className="jp-settings-control__status">
            {t.rich("notices.matchOffWhere", {
              matchning: (chunks) => (
                <Link href={MATCH_SETTINGS_HREF} className={TEXT_LINK}>
                  {chunks}
                </Link>
              ),
            })}
          </p>
          {matchMailsShown && (
            <>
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
            </>
          )}
        </section>
      )}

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
            disabled={cadence.saving}
          />
          <p id={ids.cadenceHint} className="jp-settings-field__hint">
            {t("backgroundMatch.cadenceHint")}
          </p>
          <Outcome id={ids.cadenceError} outcome={cadence.outcome} />
        </div>
      )}
    </section>
  );
}
