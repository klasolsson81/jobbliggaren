"use client";

// "use client": every control is a switch or a segment that reports the user's change to the guide.

import { useId } from "react";
import { useTranslations } from "next-intl";
import { Segment } from "@/components/ui/segment";
import { ToggleRow } from "@/components/ui/toggle-row";
import {
  CADENCE_LABEL_KEY,
  NOTICE_LABEL_KEY,
  noticeVisibility,
  type NoticeSettings,
} from "@/lib/onboarding/welcome-notices";

interface WelcomeNoticesStepProps {
  readonly draft: NoticeSettings;
  /** Row 8 or row 22, read only: with either on, the cadence also paces mails this step does not show. */
  readonly otherReportMail: boolean;
  readonly onChange: <K extends keyof NoticeSettings>(control: K, value: NoticeSettings[K]) => void;
}

/**
 * The welcome guide's matching and e-mail step (#2404, ADR 0204): two consents, each in its own
 * group with its bound text (ADR 0144 D4, rows 7 and 21), both always rendered. The mail types and
 * the cadence render under the e-mail consent while both consents are on. Hidden controls are
 * unmounted. Nothing here writes; the guide's save does.
 *
 * A fragment, because the hairline between the two groups needs them as siblings.
 */
export function WelcomeNoticesStep({ draft, otherReportMail, onChange }: WelcomeNoticesStepProps) {
  const t = useTranslations("settings");
  const cadenceLabelId = useId();
  const cadenceHintId = useId();
  const shown = noticeVisibility(draft);

  return (
    <>
      <div className="jp-settings-group">
        <div className="jp-settings-control jp-settings-control--master">
          <ToggleRow
            label={t(NOTICE_LABEL_KEY.matchConsent)}
            description={t("backgroundMatch.toggleDescription")}
            checked={draft.matchConsent}
            onChange={(next) => onChange("matchConsent", next)}
          />
        </div>
      </div>
      <div className="jp-settings-group">
        <div className="jp-settings-control jp-settings-control--master">
          <ToggleRow
            label={t(NOTICE_LABEL_KEY.mailConsent)}
            description={t("notificationMailConsent.toggleDescription")}
            checked={draft.mailConsent}
            onChange={(next) => onChange("mailConsent", next)}
          />
        </div>
        {shown.topMatchMail && (
          <div className="jp-settings-control">
            <ToggleRow
              label={t(NOTICE_LABEL_KEY.topMatchMail)}
              description={t("backgroundMatch.topMatchDescription")}
              checked={draft.topMatchMail}
              onChange={(next) => onChange("topMatchMail", next)}
            />
          </div>
        )}
        {shown.summaryMail && (
          <div className="jp-settings-control">
            <ToggleRow
              label={t(NOTICE_LABEL_KEY.summaryMail)}
              description={t("backgroundMatch.summaryDescription")}
              checked={draft.summaryMail}
              onChange={(next) => onChange("summaryMail", next)}
            />
          </div>
        )}
        {shown.cadence && (
          <div className="jp-settings-field jp-settings-control">
            <span id={cadenceLabelId} className="jp-settings-field__label">
              {t(NOTICE_LABEL_KEY.cadence)}
            </span>
            <Segment
              aria-labelledby={cadenceLabelId}
              aria-describedby={otherReportMail ? cadenceHintId : undefined}
              value={draft.cadence}
              onChange={(next) => onChange("cadence", next)}
              options={[
                { value: "Daily", label: t(CADENCE_LABEL_KEY.Daily) },
                { value: "Weekly", label: t(CADENCE_LABEL_KEY.Weekly) },
              ]}
            />
            {otherReportMail && (
              <p id={cadenceHintId} className="jp-settings-field__hint">
                {t("backgroundMatch.cadenceHint", { matching: "on" })}
              </p>
            )}
          </div>
        )}
      </div>
    </>
  );
}
