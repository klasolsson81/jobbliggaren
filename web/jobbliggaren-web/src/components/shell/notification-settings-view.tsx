"use client";

// "use client": the view holds the bell's settings as the user last set them, saves each switch in its own
// transition, reverts a refused one and keeps focus on a switch while it saves. None of that runs on the server.

import { useId, useState, useTransition } from "react";
import { useTranslations } from "next-intl";
import { ToggleRow } from "@/components/ui/toggle-row";
import type { ActionResult } from "@/lib/actions/_action-result";
import {
  updateNotificationFeedCriterionAdsAction,
  updateNotificationFeedFollowedAdsAction,
  updateNotificationFeedMatchesAction,
} from "@/lib/actions/me";
import {
  updateNotificationFeedAction,
  updateNotificationFeedNonTopMatchesAction,
} from "@/lib/actions/notification-feed";
import type { NotificationFeedSettings } from "@/lib/dto/notification-feed";

/**
 * #2402 — the bell's settings view: what reaches the bell, set where the bell is. "Visa notiser" first, then the group
 * "Notiser om" with one switch per type, then "Bara Toppmatch". Every switch is a delivery choice, never a consent, and
 * writes only its own value.
 *
 * The values are the ones the view opened with, then the user's own: a poll that lands meanwhile never overwrites them
 * (the bell reads again once the view is left, if anything was saved). The Matchningar switch and "Bara Toppmatch" are
 * there only while matching is on, which the view knows only from `matches` being non-null: no line, no link and no
 * control says anything about the consent (security V35, V36). With "Visa notiser" off the group and "Bara Toppmatch"
 * unmount and keep their values. A switch never changes the view (WCAG 3.2.2).
 *
 * A saving switch stays focusable and ignores input (`pending`, #1391). A save is confirmed once, in a polite region of
 * the view's own; a refusal shows under its switch, which goes back to the value it had.
 */
export function NotificationSettingsView({
  initial,
  onSaved,
}: {
  initial: NotificationFeedSettings;
  /** A save the server confirmed: what the bell shows has changed. */
  onSaved: () => void;
}) {
  const t = useTranslations("common.notifications");
  const id = useId();
  const groupTitleId = `${id}-types`;
  const [receipt, setReceipt] = useState("");

  // Emptied when a save starts, so the next confirmation is a change the region announces.
  const started = () => setReceipt("");
  const confirmed = () => {
    setReceipt(t("settingsSaved"));
    onSaved();
  };

  const master = useBellSetting(
    initial.enabled,
    (enabled) => updateNotificationFeedAction({ enabled }),
    true,
    started,
    confirmed,
  );
  const typesShown = master.value === true;
  const matches = useBellSetting(
    initial.matches,
    (enabled) => updateNotificationFeedMatchesAction({ enabled }),
    typesShown && initial.matches !== null,
    started,
    confirmed,
  );
  const followed = useBellSetting(
    initial.followedCompanyAds,
    (enabled) => updateNotificationFeedFollowedAdsAction({ enabled }),
    typesShown,
    started,
    confirmed,
  );
  const criterion = useBellSetting(
    initial.companyWatchCriterionAds,
    (enabled) => updateNotificationFeedCriterionAdsAction({ enabled }),
    typesShown,
    started,
    confirmed,
  );
  // Sent as what reaches the bell: "Bara Toppmatch" on means Bra match and Stark match do not.
  const nonTop = useBellSetting(
    initial.nonTopMatches,
    (enabled) => updateNotificationFeedNonTopMatchesAction({ enabled }),
    typesShown && matches.value === true,
    started,
    confirmed,
  );

  return (
    <div className="jp-notif__settings">
      <span className="sr-only" role="status" aria-live="polite" aria-atomic="true">
        {receipt}
      </span>
      <BellSwitch setting={master} label={t("settingsMaster")} errorId={`${id}-master-error`} master />
      {typesShown && (
        <div className="jp-notif__group" role="group" aria-labelledby={groupTitleId}>
          <p id={groupTitleId} className="jp-notif__group-title">
            {t("settingsTypes")}
          </p>
          {matches.value !== null && (
            <BellSwitch
              setting={matches}
              label={t("settingsMatches")}
              errorId={`${id}-matches-error`}
              groupLabelId={groupTitleId}
            />
          )}
          <BellSwitch
            setting={followed}
            label={t("settingsFollowed")}
            errorId={`${id}-followed-error`}
            groupLabelId={groupTitleId}
          />
          <BellSwitch
            setting={criterion}
            label={t("settingsCriterion")}
            errorId={`${id}-criterion-error`}
            groupLabelId={groupTitleId}
          />
        </div>
      )}
      {typesShown && matches.value === true && nonTop.value !== null && (
        <BellSwitch
          setting={{ ...nonTop, value: !nonTop.value, change: (topOnly) => nonTop.change(!topOnly) }}
          label={t("settingsTopOnly")}
          description={t("settingsTopOnlyDescription")}
          errorId={`${id}-top-only-error`}
        />
      )}
    </div>
  );
}

/** `null` while the setting does not apply (matching is off), and then its switch is not shown. */
interface BellSetting {
  readonly value: boolean | null;
  readonly pending: boolean;
  readonly error: string | null;
  readonly change: (next: boolean) => void;
}

function BellSwitch({
  setting,
  label,
  description,
  errorId,
  groupLabelId,
  master = false,
}: {
  setting: BellSetting;
  label: string;
  description?: string;
  errorId: string;
  groupLabelId?: string;
  master?: boolean;
}) {
  return (
    <div className={master ? "jp-notif__setting jp-notif__setting--master" : "jp-notif__setting"}>
      <ToggleRow
        label={label}
        description={description}
        checked={setting.value === true}
        onChange={setting.change}
        pending={setting.pending}
        describedBy={setting.error !== null ? errorId : undefined}
        groupLabelId={groupLabelId}
      />
      {setting.error !== null && (
        <p id={errorId} className="jp-notif__notice jp-notif__notice--inline" role="alert">
          {setting.error}
        </p>
      )}
    </div>
  );
}

/**
 * One switch's value and its write: set at once, sent alone, put back when refused. A refusal is shown only while the
 * switch is: hiding or showing it clears the refusal, so one that lands while it is unmounted never appears later.
 */
function useBellSetting(
  initial: boolean | null,
  send: (enabled: boolean) => Promise<ActionResult>,
  shown: boolean,
  started: () => void,
  confirmed: () => void,
): BellSetting {
  const [value, setValue] = useState<boolean | null>(initial);
  const [pending, startSave] = useTransition();
  const [view, setView] = useState<{ shown: boolean; error: string | null }>({ shown, error: null });
  if (view.shown !== shown) {
    setView({ shown, error: null });
  }

  function change(next: boolean) {
    if (pending) return;
    const previous = value;
    started();
    setView((current) => ({ ...current, error: null }));
    setValue(next);
    startSave(async () => {
      const result = await send(next);
      if (result.success) {
        confirmed();
        return;
      }
      setValue(previous);
      setView((current) => ({ ...current, error: result.error }));
    });
  }

  return { value, pending, error: view.error, change };
}
