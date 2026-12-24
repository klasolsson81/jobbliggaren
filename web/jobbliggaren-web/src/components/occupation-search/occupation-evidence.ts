import type { useTranslations } from "next-intl";

type Translate = ReturnType<typeof useTranslations<"components.occupationSearch">>;

// How many matched names are spelled out before "och N till".
const MAX_EVIDENCE_NAMES = 3;

// Many occupation names carry a comma of their own ("Projektledare, IT"), so a comma between names
// would merge them. The semicolon is the list separator Swedish and English both use when the items
// contain commas.
const EVIDENCE_NAME_SEPARATOR = "; ";

/** "träff på A; B; C och 4 till", in the server's order; nothing for a label-only hit. */
export function occupationEvidence(
  t: Translate,
  matchedNames: ReadonlyArray<string>,
): string | undefined {
  if (matchedNames.length === 0) return undefined;
  const names = matchedNames.slice(0, MAX_EVIDENCE_NAMES).join(EVIDENCE_NAME_SEPARATOR);
  const more = matchedNames.length - MAX_EVIDENCE_NAMES;
  return more > 0 ? t("groupEvidenceMore", { names, more }) : t("groupEvidence", { names });
}
