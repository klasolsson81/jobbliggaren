import { useTranslations } from "next-intl";
import type { PublicJobAdRequirementQuotes } from "@/lib/dto/public-job-ad";

const TITLE_ID = "jp-requirements-title";
const REQUIRED_TITLE_ID = "jp-requirements-required-title";
const MERITS_TITLE_ID = "jp-requirements-merits-title";

/**
 * "Krav och meriter i annonsen" (ADR 0213): the sentences a rule-based reader picked out of this ad's own text, where the
 * employer states what is required and what is a merit. Plain server HTML with no script, no link and no count. The intro
 * says that they are quotes, that they were picked automatically and that they need not be all of them.
 *
 * With nothing to quote there is no section at all, and a list with no quotes leaves out its heading too. The quotes are
 * the employer's Swedish in every locale, so each block carries `lang="sv"` (WCAG 3.1.2), and they are rendered as text,
 * never as HTML (ADR 0160 D9.6). One `<blockquote>` holds the whole list: a screen reader says "quote" once per list, and
 * a `<q>` or a pair of quotation marks would be read out on every row.
 */
export function PublicJobAdRequirements({ quotes }: { quotes: PublicJobAdRequirementQuotes | null | undefined }) {
  const t = useTranslations("publicjob.requirements");
  const required = quotes?.required ?? [];
  const merits = quotes?.merits ?? [];
  if (required.length === 0 && merits.length === 0) return null;

  return (
    <section aria-labelledby={TITLE_ID} className="mb-5">
      <h2 id={TITLE_ID} className="jp-eyebrow mb-2">
        {t("heading")}
      </h2>
      <p>{t("intro")}</p>
      {required.length > 0 && <QuoteList id={REQUIRED_TITLE_ID} heading={t("required")} quotes={required} />}
      {merits.length > 0 && <QuoteList id={MERITS_TITLE_ID} heading={t("merits")} quotes={merits} />}
    </section>
  );
}

function QuoteList({ id, heading, quotes }: { id: string; heading: string; quotes: readonly string[] }) {
  return (
    <>
      <h3 id={id} className="mt-4 mb-2 text-h4 font-bold">
        {heading}
      </h3>
      <blockquote lang="sv" className="jp-modal__description border-l-3 border-border-strong pl-2">
        <ul aria-labelledby={id} className="jp-ad-desc__list">
          {quotes.map((quote, index) => (
            <li key={index} className="break-words whitespace-pre-line">
              {quote}
            </li>
          ))}
        </ul>
      </blockquote>
    </>
  );
}
