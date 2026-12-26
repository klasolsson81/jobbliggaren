"use client";

import { useLocale, useTranslations } from "next-intl";
import type { UploadOutcome } from "@/components/resumes/cv-upload-form";
import { hasUnreadParts, listPages } from "@/lib/resumes/unread-parts";

/**
 * Said beside a CV uploaded in the match guide or in the settings, which never open the review (#2556): the file is
 * not stored, because the reader could not read all of it. Renders nothing for a file that was read whole.
 */
export function UploadedFileNotice({
  outcome,
  className,
}: {
  readonly outcome: UploadOutcome;
  readonly className?: string;
}) {
  const t = useTranslations("resumes.upload");
  const locale = useLocale();
  const { unread } = outcome;

  if (!hasUnreadParts(unread)) return null;

  const hasPersonnummer = outcome.kind === "pending" && outcome.personnummerCount > 0;
  return (
    <p className={className}>
      {unread.pages.length > 0
        ? t(hasPersonnummer ? "personnummerAndUnreadPages" : "fileNotSavedPages", {
            count: unread.pages.length,
            pages: listPages(unread.pages, locale),
          })
        : t(hasPersonnummer ? "personnummerAndUnreadPart" : "fileNotSavedPart")}
    </p>
  );
}
