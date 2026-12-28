import "server-only";
import { useLocale, useTranslations } from "next-intl";
import type { UnreadPartsDto } from "@/lib/dto/parsed-resume";
import { hasUnreadParts, listPages } from "@/lib/resumes/unread-parts";

/**
 * The uploaded file is not stored, because the reader could not read all of it (#2556). Shown on both review pages:
 * the review covers only the parts that were read. Renders nothing for a file that was read whole.
 * `suggestNewPdf` is for a PDF. The advice is about a part of the file, so it stays out when only pages are named.
 */
export function CvUnreadParts({
  unread,
  suggestNewPdf,
}: {
  unread: UnreadPartsDto;
  suggestNewPdf: boolean;
}) {
  const t = useTranslations("resumes.unreadParts");
  const locale = useLocale();

  if (!hasUnreadParts(unread)) return null;

  return (
    <p className="max-w-[68ch] text-body-sm text-text-primary">
      {unread.pages.length > 0
        ? t("fileNotSavedPages", {
            count: unread.pages.length,
            pages: listPages(unread.pages, locale),
            hasOtherPart: String(unread.hasOtherPart),
          })
        : t("fileNotSavedPart")}
      {suggestNewPdf && unread.hasOtherPart && ` ${t("newPdfMayHelp")}`}
    </p>
  );
}
