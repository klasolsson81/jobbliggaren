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
 * `/mina-sidor/notiser`, E-postnotiser (#1891, ADR 0217): the notification mails, one switch and one consent each, and how
 * often the report comes. The notification mails' settings link lands here (`EmailTemplates.cs`), and
 * `NotificationMailLinksLandOnServedRoutesTests` reads this file's path to prove it. It is where each mail is withdrawn
 * (Art. 7(3)); the watch for new ads is withdrawn on Matchning, and the mails about matches with it.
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
            watchOn={profileResult.data.backgroundMatchNotificationsEnabled}
            topDirect={profileResult.data.topMatchMailEnabled}
            topInReport={profileResult.data.topMatchReportMailEnabled}
            strongInReport={profileResult.data.strongMatchReportMailEnabled}
            goodInReport={profileResult.data.goodMatchReportMailEnabled}
            follow={profileResult.data.followedCompanyNotificationsEnabled}
            criterion={profileResult.data.criterionAdMailConsentEnabled}
            cadence={profileResult.data.digestCadence}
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
