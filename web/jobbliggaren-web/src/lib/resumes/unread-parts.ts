import type { UnreadPartsDto } from "@/lib/dto/parsed-resume";

/** The reader could not read some page or part of the uploaded file (#2556). */
export function hasUnreadParts(unread: UnreadPartsDto): boolean {
  return unread.pages.length > 0 || unread.hasOtherPart;
}

/** "2", "2 och 3", "2, 3 och 5". */
export function listPages(pages: readonly number[], locale: string): string {
  return new Intl.ListFormat(locale, { type: "conjunction" }).format(
    pages.map(String),
  );
}
