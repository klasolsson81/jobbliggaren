"use client";

import { useLocale, useTranslations } from "next-intl";
import type { UploadOutcome } from "@/components/resumes/cv-upload-form";
import { listPages } from "@/lib/resumes/unread-parts";

/**
 * Said beside a CV uploaded in the match guide or in the settings, which never open the review (#2556): the file is
 * not stored, because the reader could not read all of it. Renders nothing for a file that was read whole.
 * The host puts it in a live region that is there before the upload.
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
  const { pages } = outcome.unread;

  if (outcome.canStoreOriginal) return null;

  const found = outcome.kind === "pending" ? outcome.personnummerCount : 0;
  return (
    <p className={className}>
      {pages.length > 0
        ? t(found > 0 ? "personnummerAndUnreadPages" : "fileNotSavedPages", {
            found,
            count: pages.length,
            pages: listPages(pages, locale),
          })
        : t(found > 0 ? "personnummerAndUnreadPart" : "fileNotSavedPart", { found })}
    </p>
  );
}
