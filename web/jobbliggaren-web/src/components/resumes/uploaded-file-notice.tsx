"use client";

import { useLocale, useTranslations } from "next-intl";
import type { UnreadPartsDto } from "@/lib/dto/parsed-resume";
import { personnummerPlace } from "@/lib/resumes/personnummer-place";
import { listPages } from "@/lib/resumes/unread-parts";

/** What the notice needs to know of a file. The outcome of an upload holds it. */
export interface UploadedFile {
  readonly canStoreOriginal: boolean;
  readonly unread: UnreadPartsDto;
  readonly personnummerCount?: number;
  readonly personnummerOutsideText?: boolean;
  readonly isPdf?: boolean;
}

/**
 * Said beside a CV uploaded in the match guide or in the settings, which never open the review (#2556): the file is
 * not stored, because the reader could not read all of it. Renders nothing for a file that was read whole.
 * The host puts it in a live region. That region is there before the upload, but for the first CV on the Start step:
 * there it comes with the plate, whose title takes focus.
 */
export function UploadedFileNotice({
  file,
  className,
}: {
  readonly file: UploadedFile;
  readonly className?: string;
}) {
  const t = useTranslations("resumes.upload");
  const tPersonnummer = useTranslations("resumes.personnummer");
  const tUnread = useTranslations("resumes.unreadParts");
  const locale = useLocale();
  const { pages, hasOtherPart } = file.unread;

  if (file.canStoreOriginal) return null;

  const found = file.personnummerCount ?? 0;
  const isOutsideText = found > 0 && file.personnummerOutsideText === true;
  return (
    <p className={className}>
      {pages.length > 0
        ? t(found > 0 ? "personnummerAndUnreadPages" : "fileNotSavedPages", {
            found,
            count: pages.length,
            pages: listPages(pages, locale),
            hasOtherPart: String(hasOtherPart),
          })
        : t(found > 0 ? "personnummerAndUnreadPart" : "fileNotSavedPart", { found })}
      {/* For a PDF, both sentences tell the user to export a new one. */}
      {isOutsideText
        ? ` ${personnummerPlace(tPersonnummer, found, file.isPdf === true)}`
        : file.isPdf && hasOtherPart && ` ${tUnread("newPdfMayHelp")}`}
    </p>
  );
}
