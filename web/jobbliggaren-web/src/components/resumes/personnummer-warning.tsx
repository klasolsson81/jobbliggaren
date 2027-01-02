import { useTranslations } from "next-intl";
import { ShieldAlert } from "lucide-react";
import type { PersonnummerScanDto } from "@/lib/dto/parsed-resume";
import { isPdf, personnummerPlace } from "@/lib/resumes/personnummer-place";

/**
 * Personnummer-varning (F4-9, ADR 0074 Invariant 1 + IMY flag-only). RSC.
 * Visas ENDAST när `found` är sant (caller-gatad). Civic varnings-ton (skild
 * från brand-bannern). Flag-only och icke-blockerande: ingen auto-borttagning,
 * användaren går vidare själv. Råvärdet finns ALDRIG i DTO:n — bara antal +
 * typer — så det kan aldrig ytas av misstag.
 */
export function PersonnummerWarning({
  personnummer,
  fileName,
}: {
  personnummer: PersonnummerScanDto;
  fileName: string;
}) {
  const t = useTranslations("resumes");
  const tPersonnummer = useTranslations("resumes.personnummer");

  if (!personnummer.found) return null;

  return (
    <section
      role="region"
      aria-label={t("personnummer.regionLabel")}
      className="jp-pnr-warning"
    >
      <span className="jp-pnr-warning__icon" aria-hidden="true">
        <ShieldAlert size={20} />
      </span>
      <div className="jp-pnr-warning__text">
        <h2 className="jp-pnr-warning__title">{t("personnummer.title")}</h2>
        <p className="jp-pnr-warning__body">
          {t("personnummer.body", { count: personnummer.count })}
          {personnummer.foundOutsideText &&
            ` ${personnummerPlace(tPersonnummer, personnummer.count, isPdf(fileName))}`}
        </p>
      </div>
    </section>
  );
}
