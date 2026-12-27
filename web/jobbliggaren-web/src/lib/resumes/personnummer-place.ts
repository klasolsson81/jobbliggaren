/** The import accepts a file by its extension, so the name tells a PDF from a Word file. */
export function isPdf(fileName: string): boolean {
  return fileName.toLowerCase().endsWith(".pdf");
}

/**
 * Where a personnummer outside the CV's main text can stand (#2556). In a PDF it can also remain from an earlier
 * version of the file. Then none of the places holds it, and only a new export removes it.
 * @param t The translator for `resumes.personnummer`.
 */
export function personnummerPlace(
  t: (key: "outsideText" | "earlierVersion", values?: { count: number }) => string,
  count: number,
  inPdf: boolean,
): string {
  const place = t("outsideText", { count });
  return inPdf ? `${place} ${t("earlierVersion")}` : place;
}
