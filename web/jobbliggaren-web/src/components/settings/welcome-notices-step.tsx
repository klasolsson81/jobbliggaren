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
  readonly onChange: <K extends keyof NoticeSettings>(control: K, value: NoticeSettings[K]) => void;
}

/**
 * The welcome guide's matching and e-mail step (#2404, ADR 0204): two consents, each in its own
 * group with its bound text (ADR 0144 D4, rows 7 and 21), both always rendered. The mail types render
 * under the e-mail consent while both consents are on, and the cadence under the report while that is
 * on. What the report contains is chosen on Mina sidor, and its text says so. Hidden controls are
 * unmounted. Nothing here writes; the guide's save does.
 *
 * A fragment, because the hairline between the two groups needs them as siblings.
 */
export function WelcomeNoticesStep({ draft, onChange }: WelcomeNoticesStepProps) {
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
        {shown.reportMail && (
          <div className="jp-settings-control">
            <ToggleRow
              label={t(NOTICE_LABEL_KEY.reportMail)}
              description={t("reportMail.guideDescription")}
              checked={draft.reportMail}
              onChange={(next) => onChange("reportMail", next)}
            />
          </div>
        )}
        {shown.cadence && (
          <div className="jp-settings-parts">
            <div className="jp-settings-field jp-settings-control">
              <span id={cadenceLabelId} className="jp-settings-parts__label">
                {t(NOTICE_LABEL_KEY.cadence)}
              </span>
              <Segment
                aria-labelledby={cadenceLabelId}
                aria-describedby={cadenceHintId}
                value={draft.cadence}
                onChange={(next) => onChange("cadence", next)}
                options={[
                  { value: "Daily", label: t(CADENCE_LABEL_KEY.Daily) },
                  { value: "Weekly", label: t(CADENCE_LABEL_KEY.Weekly) },
                ]}
              />
              <p id={cadenceHintId} className="jp-settings-field__hint">
                {t("backgroundMatch.cadenceHint")}
              </p>
            </div>
          </div>
        )}
      </div>
    </>
  );
}
