import { redirect } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { getServerSession } from "@/lib/auth/session";
import { getMyProfile } from "@/lib/api/me";
import { NotificationsSection } from "@/components/settings/notifications-section";
import { MinaSidorShell, ProfileUnavailable } from "@/components/settings/mina-sidor-shell";
import type { Metadata } from "next";
import { PageFeedback } from "@/components/feedback/page-feedback";

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("pages");
  return { title: t("minaSidor.sections.notiser") };
}

/**
 * `/mina-sidor/notiser`, E-postnotiser (#1891, #2107, #2402, #2413): the e-mail consent, the mail switches, the
 * followed-company and Branschbevakning mail consents (rows 8 and 22) and the cadence they share. The notification
 * mails' settings link lands here (`EmailTemplates.cs`), and `NotificationMailLinksLandOnServedRoutesTests` reads this
 * file's path to prove it. It is where the e-mail consent and rows 8 and 22 are withdrawn (Art. 7(3)); row 7, the
 * matching consent, is withdrawn on Matchning.
 */
export default async function MinaSidorNotiserPage() {
  const user = await getServerSession();
  if (!user) redirect("/logga-in");

  const t = await getTranslations("pages");
  const profileResult = await getMyProfile();
  if (profileResult.kind === "unauthorized") redirect("/logga-in");

  return (
    <>
      <MinaSidorShell active="notiser">
        {profileResult.kind === "ok" ? (
          <NotificationsSection
            initialMailConsentEnabled={profileResult.data.notificationMailConsentEnabled}
            matchConsent={profileResult.data.backgroundMatchNotificationsEnabled}
            initialTopMatchEnabled={profileResult.data.topMatchMailEnabled}
            initialReportEnabled={profileResult.data.periodicReportMailEnabled}
            initialStrongInReportEnabled={profileResult.data.matchSummaryMailEnabled}
            initialTopInReportEnabled={profileResult.data.topMatchReportMailEnabled}
            initialGoodInReportEnabled={profileResult.data.goodMatchReportMailEnabled}
            initialFollowEnabled={profileResult.data.followedCompanyNotificationsEnabled}
            initialCriterionEnabled={profileResult.data.criterionAdMailConsentEnabled}
            initialCadence={profileResult.data.digestCadence}
          />
        ) : (
          <ProfileUnavailable
            title={t("minaSidor.sections.notiser")}
            retryAfterSeconds={
              profileResult.kind === "rateLimited" ? profileResult.retryAfterSeconds : undefined
            }
          />
        )}
      </MinaSidorShell>
      <PageFeedback pageKey="my-pages" />
    </>
  );
}
