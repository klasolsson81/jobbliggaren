import { describe, expect, it } from "vitest";
import sv from "../../../messages/sv";
import en from "../../../messages/en";

/**
 * ADR 0144 Decision 4 (and its amendments): the legally bound catalogue strings, pinned
 * whole in both catalogues. DESIGN.md §8 rule 7 lets security-auditor alone shorten or
 * move them.
 * `row` is the Decision 4 row.
 */
const BOUND: ReadonlyArray<{ row: string; key: string; sv: string; en: string }> = [
  { row: "1", key: "pages.auth.passwordless.entry.privacyHint", sv: "Så behandlar vi din e-postadress: <privacy>integritetspolicyn</privacy>.", en: "How we process your email address: <privacy>the privacy policy</privacy>." },
  { row: "2", key: "pages.auth.passwordless.persistence", sv: "Du förblir inloggad på den här enheten i upp till 180 dagar. Logga ut finns på varje inloggad sida.", en: "You stay logged in on this device for up to 180 days. Log out is on every logged-in page." },
  { row: "3", key: "pages.auth.passwordless.code.resting", sv: "Finns det ett mejl från Jobbliggaren följer du instruktionerna i det. Innehåller mejlet en kod skriver du in den här. Koden gäller i 15 minuter.", en: "If there is an email from Jobbliggaren, follow the instructions in it. If the email contains a code, enter it here. The code is valid for 15 minutes." },
  { row: "3", key: "pages.auth.passwordless.code.resend.receipt", sv: "Vi har tagit emot din begäran. Kontrollera inkorgen och skräpposten. Skriv in koden från det senaste mejlet.", en: "We have received your request. Check your inbox and your spam folder. Enter the code from the most recent email." },
  { row: "3", key: "pages.auth.passwordless.code.expired", sv: "Koden går inte att använda längre. Skicka en ny kod och försök igen.", en: "That code can no longer be used. Send a new code and try again." },
  { row: "3", key: "pages.auth.passwordless.code.burned", sv: "Du har skrivit fel kod tre gånger, så koden går inte att använda längre. Innehåller mejlet en inloggningslänk kan du använda den i stället, annars skickar du en ny kod.", en: "You have entered the wrong code three times, so the code can no longer be used. If the email contains a login link you can use that instead, otherwise send a new code." },
  { row: "4", key: "pages.auth.passwordless.consent.termsLabel", sv: "Jag godkänner <terms>användarvillkoren</terms>.", en: "I accept the <terms>terms of use</terms>." },
  { row: "4", key: "pages.auth.passwordless.consent.privacySibling", sv: "Vi behandlar dina uppgifter enligt <privacy>integritetspolicyn</privacy>.", en: "We process your data in accordance with the <privacy>privacy policy</privacy>." },
  { row: "5", key: "pages.auth.passwordless.link.alreadyLoggedIn.body", sv: "Fortsätter du ersätts den aktiva inloggningen av inloggningen som länken gäller, och allt du gör efteråt hamnar på det kontot.", en: "If you continue, the active login is replaced by the login the link is for, and everything you do afterwards belongs to that account." },
  { row: "7", key: "settings.backgroundMatch.toggleDescription", sv: "Slår du på det samtycker du till att vi matchar nya annonser mot din profil, sparar dem som passar i listan Mina matchningar och visar dem under Notiser. Du kan stänga av det när som helst, och då raderas listan direkt. Antalet matchande annonser på Översikt påverkas inte.", en: "Turning this on means you consent to us matching new job ads against your profile, saving the ones that fit in the list My matches and showing them under Notifications. You can turn this off at any time, and the list is then deleted right away. The number of matching job ads on the Overview is not affected." },
  { row: "8", key: "settings.followedCompanyNotifications.toggleDescription", sv: "Nya annonser från företag du följer visas alltid i appen. Slår du på det samtycker du till att vi också mejlar dem till dig. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.", en: "New ads from companies you follow always appear in the app. Turning this on means you consent to us also emailing them to you. You can withdraw your consent at any time by turning this off." },
  { row: "21", key: "settings.notificationMailConsent.toggleDescription", sv: "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och en rapport med toppmatchningar, starka matchningar och bra matchningar, när bevakningen av nya annonser är på. Rapporten kan också visa hur många andra matchningar du har fått. Samtycket gäller också nya annonser från företag du följer och från dina branschbevakningar om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst.", en: "Turning this on means you consent to us emailing you top matches right away and a report with top matches, strong matches and good matches, while the watch for new job ads is on. The report can also show how many other matches you have had. The consent also covers new ads from companies you follow and from your industry watches if you have chosen that. You choose which emails you get. You can turn this off at any time." },
  { row: "21", key: "settings.notificationMailConsent.textVersion", sv: "2", en: "2" },
  { row: "24", key: "settings.backgroundMatch.topInReportLabel", sv: "Toppmatchningar", en: "Top matches" },
  { row: "24", key: "settings.backgroundMatch.topInReportDescription", sv: "Vi mejlar dig nya toppmatchningar med titel och arbetsgivare, även de du redan har fått direkt.", en: "We email you new top matches with title and employer, including those you have already received right away." },
  { row: "23", key: "settings.backgroundMatch.goodInReportLabel", sv: "Bra matchningar", en: "Good matches" },
  { row: "23", key: "settings.backgroundMatch.goodInReportDescription", sv: "Vi mejlar dig nya bra matchningar med titel och arbetsgivare.", en: "We email you new good matches with title and employer." },
  { row: "22", key: "settings.criterionAdMailConsent.toggleLabel", sv: "Branschbevakningar", en: "Industry watches" },
  { row: "22", key: "settings.criterionAdMailConsent.toggleDescription", sv: "Nya annonser från dina branschbevakningar visas i appen. Slår du på det samtycker du till att vi också mejlar dem till dig i rapporten, med annonsens titel och arbetsgivarens namn. Du får bara annonser som vi hittar efter att du har slagit på det. Du kan dra tillbaka samtycket när som helst genom att stänga av det här.", en: "New ads from your industry watches appear in the app. Turning this on means you consent to us also emailing them to you in the report, with the ad's title and the employer's name. You only get ads that we find after you have turned it on. You can withdraw your consent at any time by turning this off." },
  { row: "22", key: "settings.criterionAdMailConsent.mailOffLine", sv: "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan e-postnotiser är av.", en: "You have said yes to emails about new ads from your industry watches. They are not sent while email notifications are off." },
  { row: "22", key: "settings.criterionAdMailConsent.reportOffLine", sv: "Du har sagt ja till mejl om nya annonser från dina branschbevakningar. De skickas inte medan rapporten är av.", en: "You have said yes to emails about new ads from your industry watches. They are not sent while the report is off." },
  { row: "22", key: "settings.criterionAdMailConsent.withdrawLabel", sv: "Stäng av mejl om branschbevakningar", en: "Turn off emails about industry watches" },
  { row: "8", key: "settings.followedCompanyNotifications.mailOffLine", sv: "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan e-postnotiser är av.", en: "You have said yes to emails about new ads from companies you follow. They are not sent while email notifications are off." },
  { row: "8", key: "settings.followedCompanyNotifications.reportOffLine", sv: "Du har sagt ja till mejl om nya annonser från företag du följer. De skickas inte medan rapporten är av.", en: "You have said yes to emails about new ads from companies you follow. They are not sent while the report is off." },
  { row: "8", key: "settings.followedCompanyNotifications.withdrawLabel", sv: "Stäng av mejl om företag du följer", en: "Turn off emails about companies you follow" },
  { row: "8 and 22", key: "settings.notices.withdraw", sv: "Stäng av", en: "Turn off" },
  { row: "9", key: "jobads.applicationHistory.incompleteNote", sv: "Sammanställningen kan vara ofullständig. Antalen kan vara för låga, och en arbetsgivare kan saknas helt i listan. En ansökan räknas med bara när vi har arbetsgivarens identitet från annonsen, och den saknas för en del ansökningar.", en: "The compilation may be incomplete. The numbers can be too low, and an employer can be missing from the list entirely. An application is only counted when we have the employer's identity from the ad, and for some applications we do not." },
  { row: "9", key: "jobads.applicationHistory.applicationCount", sv: "Minst {count, plural, one {# skickad ansökan} other {# skickade ansökningar}}", en: "At least {count, plural, one {# submitted application} other {# submitted applications}}" },
  { row: "9", key: "jobads.ui.card.previousApplications", sv: "Minst {count, plural, one {# tidigare ansökan} other {# tidigare ansökningar}} till företaget", en: "At least {count, plural, one {# previous application} other {# previous applications}} to this employer" },
  { row: "9", key: "jobads.ui.detail.previousApplications", sv: "Minst {count, plural, one {# tidigare ansökan} other {# tidigare ansökningar}} till företaget.", en: "At least {count, plural, one {# previous application} other {# previous applications}} to this employer." },
  { row: "10", key: "jobads.ui.detail.recruiterNoticeLink", sv: "Är du kontaktperson i annonsen? Läs hur vi behandlar kontaktuppgifter.", en: "Are you a contact person in the ad? Read how we process contact details." },
  { row: "10", key: "applications.ui.preservedAd.recruiterNoticeLink", sv: "Är du kontaktperson i annonsen? Läs hur vi behandlar kontaktuppgifter.", en: "Are you a contact person in the ad? Read how we process contact details." },
  { row: "10", key: "publicjob.recruiterNoticeLink", sv: "Så behandlar vi uppgifter om kontaktpersoner i annonser", en: "How we process details about contact persons in job ads" },
  { row: "11", key: "pages.sokningar.lede", sv: "Vi sparar dina 20 senaste sökningar, inklusive söktexten du skrev. Du kan läsa mer i integritetspolicyn.", en: "We keep your 20 most recent searches, including the search term you typed. You can read more in the privacy policy." },
  { row: "12", key: "settings.account.delete.description", sv: "Radering av ditt konto schemaläggs och du loggas ut på alla enheter direkt. Dina sparade uppgifter finns kvar i 30 dagar. Därefter rensas de permanent av den dagliga raderingskörningen. Du kan inte återställa kontot eller avbryta raderingen.", en: "Deletion of your account is scheduled and you are logged out on all devices immediately. Your saved data remains for 30 days. After that, the daily deletion job removes it permanently. You cannot restore the account or cancel deletion." },
  { row: "12", key: "settings.account.delete.mailOff", sv: "E-postutskick är inte aktiverat just nu, så vi kan inte skicka någon kod. Vill du radera ditt konto kan du mejla <mail>kontakt@jobbliggaren.se</mail>.", en: "Email delivery is not enabled right now, so we cannot send a code. If you want to delete your account, email <mail>kontakt@jobbliggaren.se</mail>." },
  { row: "12", key: "settings.account.delete.contactRoute", sv: "Du kan också mejla <mail>kontakt@jobbliggaren.se</mail> och be oss radera kontot.", en: "You can also email <mail>kontakt@jobbliggaren.se</mail> and ask us to delete the account." },
  { row: "12", key: "pages.auth.passwordless.notice.accountDeleted.body", sv: "Du är utloggad på alla enheter. Dina sparade uppgifter finns kvar i 30 dagar och rensas sedan permanent av den dagliga raderingskörningen. Du kan inte återställa kontot eller avbryta raderingen. Har du frågor kan du mejla <mail>kontakt@jobbliggaren.se</mail>.", en: "You are logged out on all devices. Your saved data remains for 30 days and is then removed permanently by the daily deletion job. You cannot restore the account or cancel deletion. If you have questions, email <mail>kontakt@jobbliggaren.se</mail>." },
  { row: "12", key: "pages.auth.passwordless.outcome.pendingDeletion.title", sv: "Ditt konto raderas permanent tidigast {date}.", en: "Your account will be permanently deleted no earlier than {date}." },
  { row: "12", key: "pages.auth.passwordless.outcome.pendingDeletion.body", sv: "Du kan inte återställa kontot eller avbryta raderingen. Har du frågor kan du mejla <mail>kontakt@jobbliggaren.se</mail>.", en: "You cannot restore the account or cancel deletion. If you have questions, email <mail>kontakt@jobbliggaren.se</mail>." },
  { row: "17", key: "pages.foretag.criteria.browse.source", sv: "Källa: SCB, egen bearbetning.", en: "Source: Statistics Sweden (SCB), own processing." },
  { row: "17", key: "pages.foretag.sok.source", sv: "Källa: SCB, egen bearbetning.", en: "Source: SCB, own processing." },
  { row: "17", key: "pages.foretag.criteria.ads.source", sv: "Källa: annonserna från Arbetsförmedlingens Platsbanken, urvalet från SCB:s företagsregister. Egen bearbetning.", en: "Source: the ads from the Swedish Public Employment Service's Platsbanken, the selection from Statistics Sweden's business register. Own processing." },
  { row: "18", key: "jobads.ui.contact.derived", sv: "Från annonstexten", en: "From the ad text" },
  { row: "19", key: "settings.privacy.contactRoute", sv: "Vill du ha en kopia av dina data kan du mejla <mail>kontakt@jobbliggaren.se</mail>.", en: "If you want a copy of your data, email <mail>kontakt@jobbliggaren.se</mail>." },
  { row: "20", key: "feedback.consent", sv: "Skicka med teknisk information om skärm, enhet och webbläsare", en: "Include technical information about screen, device and browser" },
  { row: "20", key: "feedback.consentHint", sv: "Frivilligt. Du kan ta tillbaka det genom att mejla oss. <privacy>Läs mer</privacy>", en: "Optional. You can withdraw it by emailing us. <privacy>Read more</privacy>" },
  { row: "6", key: "resumes.consent.title", sv: "Filen innehåller ett personnummer", en: "The file contains a personal identity number" },
  { row: "6", key: "resumes.consent.finding", sv: "Vi hittade {count, plural, one {ett personnummer} other {# personnummer}} i filen du laddade upp. Ett personnummer behöver inte finnas i ett CV och bör tas bort innan du använder innehållet.", en: "We found {count, plural, one {a personal identity number} other {# personal identity numbers}} in the file you uploaded. A personal identity number does not need to be in a CV and should be removed before you use the contents." },
  { row: "6", key: "resumes.consent.storeExplainer", sv: "Vill du spara originalfilen ändå? Den lagras krypterat och bara du kan öppna den. Att spara filen gör den inte till ditt CV. För att använda innehållet behöver du först ta bort personnumret ur filen och ladda upp den igen.", en: "Do you want to save the original file anyway? It is stored encrypted and only you can open it. Saving the file does not make it your CV. To use the contents you first need to remove the personal identity number from the file and upload it again." },
  { row: "6", key: "resumes.consent.save", sv: "Spara filen ändå", en: "Save the file anyway" },
  { row: "6", key: "resumes.consent.decline", sv: "Spara inte filen", en: "Do not save the file" },
  { row: "6", key: "resumes.consent.saving", sv: "Sparar filen…", en: "Saving the file…" },
  // Shown in the same dialog when a number stands outside the CV's main text (#2556), so it is bound with it.
  { row: "6", key: "resumes.personnummer.outsideText", sv: "{count, plural, one {Personnumret står} other {Minst ett av personnumren står}} utanför CV:ts huvudtext. Det kan till exempel stå i sidhuvudet eller sidfoten, i ett formulärfält, i en kommentar, i en spårad ändring eller i filens egenskaper.", en: "{count, plural, one {The personal identity number is} other {At least one of the personal identity numbers is}} outside the CV's main text. It may, for example, be in the header or footer, a form field, a comment, a tracked change or the file's properties." },
  { row: "6", key: "resumes.personnummer.earlierVersion", sv: "Det kan också finnas kvar från en tidigare version av filen. Exportera då CV:t som en ny PDF.", en: "It may also remain from an earlier version of the file. In that case, export the CV as a new PDF." },
  { row: "6", key: "resumes.consent.privacyLink", sv: "Så hanterar vi personnummer", en: "How we handle personal identity numbers" },
];

function read(catalogue: unknown, key: string): unknown {
  return key
    .split(".")
    .reduce<unknown>(
      (node, part) =>
        node !== null && typeof node === "object"
          ? (node as Record<string, unknown>)[part]
          : undefined,
      catalogue,
    );
}

function leafKeys(node: unknown, prefix: string): string[] {
  if (node === null || typeof node !== "object") return [prefix];
  return Object.entries(node as Record<string, unknown>).flatMap(([k, v]) =>
    leafKeys(v, `${prefix}.${k}`),
  );
}

describe("legally bound copy (ADR 0144 Decision 4)", () => {
  it.each(BOUND)("row $row: $key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });

  it("row 6: resumes.consent has exactly the pinned keys", () => {
    const pinned = BOUND.map((b) => b.key).filter((key) => key.startsWith("resumes.consent.")).sort();
    expect(leafKeys(read(sv, "resumes.consent"), "resumes.consent").sort()).toEqual(pinned);
    expect(leafKeys(read(en, "resumes.consent"), "resumes.consent").sort()).toEqual(pinned);
  });

  // #2413: mail is the e-mail consent's, so row 7 names none.
  it("row 7 names no mail", () => {
    expect(read(sv, "settings.backgroundMatch.toggleDescription")).not.toMatch(/mejl|e-?post|mail/i);
    expect(read(en, "settings.backgroundMatch.toggleDescription")).not.toMatch(/mail/i);
  });

  // #2404: the welcome guide reads rows 7 and 21 from `settings`, so it can hold no wording of its own.
  it("the welcome guide's own catalogue holds no consent sentence", () => {
    expect(JSON.stringify(sv.matchsetup)).not.toMatch(/samtyck/i);
    expect(JSON.stringify(en.matchsetup)).not.toMatch(/consent/i);
  });
});
