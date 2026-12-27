import { describe, expect, it } from "vitest";
import sv from "../../../messages/sv/content-legal.json";
import en from "../../../messages/en/content-legal.json";

const SIGNED: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.10.list.6",
    sv: "Återkalla samtycke. Där behandlingen grundas på ditt samtycke kan du återkalla samtycket när som helst, utan att det påverkar lagligheten av behandlingen dessförinnan. Samtycket till bevakning av nya annonser, samtycket till e-postnotiser, samtycket till mejl om företag du följer och samtycket till mejl om branschbevakningar återkallar du genom att stänga av dem i dina inställningar. Har du skickat med teknisk information i en feedback kontaktar du oss på e-postadressen ovan, så raderar vi den.",
    en: "Withdraw consent. Where the processing is based on your consent, you can withdraw your consent at any time, without it affecting the lawfulness of the processing carried out beforehand. You withdraw your consent to the watch for new job ads, your consent to email notifications, your consent to emails about companies you follow and your consent to emails about industry watches by turning them off in your settings. If you have included technical information with feedback, contact us at the email address above and we will delete it.",
  },
];

// Signature 3 (security-auditor, ADR 0166): the paragraphs that tell a contact person the ad is shown on a public page.
// Pinned whole in both languages, so the signed text cannot drift after the signature (Art. 12).
const SIGNED_PUBLIC_PAGE: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.5.paragraphs.0",
    sv: "Jobbannonser från Platsbanken kan innehålla uppgifter om en kontaktperson hos arbetsgivaren, till exempel namn, e-postadress och telefonnummer för arbetet. Innan en annons sparas tar vi automatiskt bort e-postadresser och telefonnummer ur annonstexten. Kontaktpersonens uppgifter sparas i stället strukturerat och avskilt, utanför fritextsökningen, så att du kan följa upp en ansökan med rätt person. Borttagningen ur texten är regelbaserad och kan missa uppgifter som skrivits på ovanliga sätt eller som ligger i en bild, och den tar inte bort namn i den löpande texten. Annonserna visas också på en publik sida som sökmotorer kan indexera. Sidan visar aldrig kontaktuppgifterna, men ett namn i annonsens löpande text syns där.",
    en: "Job ads from Platsbanken can contain details of a contact person at the employer, for example a name, a work email address and a work phone number. Before an ad is stored, we automatically remove email addresses and phone numbers from the ad text. The contact person's details are instead stored in a structured, separate field outside the free-text search, so that you can follow up an application with the right person. The removal from the text is rule-based and can miss details written in unusual ways or embedded in an image, and it does not remove names in the running text. The ads are also shown on a public page that search engines can index. The page never shows the contact details, but a name in the ad's running text is visible there.",
  },
  {
    key: "recruiterNotice.intro",
    sv: "Jobbliggaren hämtar jobbannonser som öppna data från Arbetsförmedlingens Platsbanken och visar dem, både för dig som söker jobb och på en publik sida som sökmotorer kan indexera. Om du står som kontaktperson i en annons behandlar vi därför vissa uppgifter om dig, trots att du inte är användare hos oss. Den här sidan beskriver vad vi behandlar, varför, hur länge och vilka rättigheter du har.",
    en: "Jobbliggaren retrieves job ads as open data from Arbetsförmedlingen's Platsbanken and shows them, both to jobseekers and on a public page that search engines can index. If you are named as a contact person in an ad, we therefore process some data about you even though you are not a user of the service. This page describes what we process, why, for how long and which rights you have.",
  },
  {
    key: "recruiterNotice.sections.0.paragraphs.1",
    sv: "Innan annonstexten sparas tar vi automatiskt bort e-postadresser, telefonnummer och personnummer ur den löpande texten. Kontaktuppgifterna sparas i stället strukturerat och avskilt, utanför fritextsökningen. Borttagningen ur texten är regelbaserad. Den kan missa uppgifter som skrivits på ovanliga sätt eller som ligger i en bild, och den tar inte bort namn: ett namn i annonsens löpande text finns kvar i texten.",
    en: "Before the ad text is stored, we automatically remove email addresses, phone numbers and personal identity numbers from the running text. The contact details are instead stored in a structured, separate field outside the free-text search. The removal is rule-based. It can miss details written in unusual ways or embedded in an image, and it does not remove names: a name in the ad's running text stays in the text.",
  },
  {
    key: "recruiterNotice.sections.0.paragraphs.2",
    sv: "Annonsen visas också på en publik sida på jobbliggaren.se så länge annonsen är öppen. Vem som helst kan öppna sidan utan att logga in, och sökmotorer kan indexera den. Sidan visar annonsens titel, arbetsgivarens namn och hela annonstexten så som vi har sparat den. Den visar aldrig det avskilda kontaktblocket, men ett namn i annonsens löpande text syns där och kan hittas via en sökmotor. Mottagare är därför allmänheten och sökmotorerna.",
    en: "The ad is also shown on a public page at jobbliggaren.se for as long as the ad is open. Anyone can open the page without logging in, and search engines can index it. The page shows the ad's title, the employer's name and the whole ad text as we have stored it. It never shows the separate contact block, but a name in the ad's running text is visible there and can be found through a search engine. The recipients are therefore the public and search engines.",
  },
  {
    key: "recruiterNotice.sections.1.paragraphs.0",
    sv: "Den lagliga grunden är berättigat intresse (artikel 6.1 f). Intressena är två. Den som söker ett jobb behöver kunna hitta annonsen och följa upp sin egen ansökan med rätt person hos arbetsgivaren, och Jobbliggaren har ett eget intresse av att annonserna går att hitta för allmänheten. Vi har vägt de intressena mot dina rättigheter innan vi började visa annonserna publikt. Arbetsförmedlingens annonsvillkor innebär att annonsören ska ha kontaktpersonens samtycke till publiceringen och att annonsdata får visas hos andra aktörer som hämtar annonser via API:t.",
    en: "The legal basis is legitimate interest (Article 6(1)(f)). There are two interests. A jobseeker needs to be able to find the ad and follow up their own application with the right person at the employer, and Jobbliggaren has its own interest in making the ads findable by the public. We weighed those interests against your rights before we began showing the ads publicly. Arbetsförmedlingen's advertising terms require the advertiser to have the contact person's consent to the publication, and state that ad data may be shown by other actors retrieving ads via the API.",
  },
  {
    key: "recruiterNotice.sections.2.paragraphs.0",
    sv: "Kontaktuppgifterna på en annons raderas när annonsen inte längre går att söka i tjänsten, till exempel när den har arkiverats eller försvunnit ur Platsbankens flöde. Den publika sidan svarar då att annonsen inte längre är tillgänglig. Ett namn i annonsens löpande text raderas inte av det: det finns kvar i annonstexten hos oss tills du begär radering.",
    en: "The contact details on an ad are deleted when the ad can no longer be found in the service, for example when it has been archived or has left the Platsbanken feed. The public page then answers that the ad is no longer available. A name in the ad's running text is not deleted by that: it stays in the ad text with us until you request erasure.",
  },
  {
    key: "recruiterNotice.sections.3.paragraphs.1",
    sv: "Du har också rätt att begära radering (artikel 17). Eftersom ditt namn kan förekomma i annonsens löpande text raderar vi då hela vår kopia av annonsen och hindrar att den hämtas in igen. Vi ber sedan sökmotorerna ta bort annonsens adress hos oss. Vi kan inte ta bort annonsen hos Arbetsförmedlingen, som är den som har publicerat den, och inte heller kopior som sökmotorer, länkförhandsvisningar eller andra har gjort.",
    en: "You also have the right to request erasure (Article 17). Because your name can appear in the ad's running text, we then erase our entire copy of the ad and block it from being retrieved again. We then ask search engines to remove the ad's address on our site. We cannot remove the ad at Arbetsförmedlingen, which is the publisher, nor copies that search engines, link previews or others have made.",
  },
];

// Signature 4 (security-auditor, ADR 0175 D12, #1663 PR 2): following companies, Branschbevakningar and their
// retention, the consent section's scope, and the withdrawal paragraph that replaces signature 2's. List 7's bell
// sentence ("och under Notiser") is her signature for #1663 PR 3, 2026-11-20.
const SIGNED_COMPANY_WATCHES: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.2.list.6",
    sv: "Företag du följer. Följer du ett företag sparar vi vilket företag det är och de val du gör i filtret för det, till exempel Endast annonser som matchar min profil eller vilka orter annonserna ska gälla. Varje natt går vi igenom nya annonser från företagen du följer och sparar en träff för varje ny annons som passar de orter du eventuellt har valt. Antalet nya annonser visas för dig på Översikt, och träffarna på sidan Nya annonser från bevakade företag och under Notiser. Vi jämför annonserna med dina matchningsönskemål, och resultatet sparas inte. Vi sparar också vad du har sett av dem, så att samma annons inte visas som ny igen. Det här ingår i tjänsten och kräver inget samtycke. E-post om företag du följer skickas bara med ditt samtycke, se avsnittet Bevakningsnotiser i bakgrunden.",
    en: "Companies you follow. If you follow a company, we store which company it is and the choices you make in its filter, for example Only ads that match my profile or which locations the ads should cover. Every night we go through new ads from the companies you follow and store a hit for each new ad that fits any locations you have chosen. The number of new ads is shown to you on the Overview, and the hits on the page New ads from followed companies and under Notifications. We compare the ads with your matching preferences, and the result is not stored. We also store what you have seen of them, so that the same ad is not shown as new again. This is part of the service and requires no consent. Emails about companies you follow are only sent with your consent, see the section Background watch notifications.",
  },
  {
    key: "privacy.sections.2.list.7",
    sv: "Branschbevakningar. Skapar du en branschbevakning sparar vi de branscher och kommuner du väljer och det namn du eventuellt ger den. Vi använder dem för att visa företag i SCB:s företagsregister som har sitt säte i de kommunerna och hör till de branscherna, och annonserna från dem. Varje natt går vi igenom nya annonser från de företagen och sparar en träff för varje ny annons, oavsett om den matchar din profil. Antalet nya annonser visas på Översikt, och annonserna visas på bevakningens sida med nya annonser och under Notiser. Vilka av dem som matchar dina matchningsönskemål räknas fram när du öppnar sidan och sparas inte. Vi sparar också hur långt du har sett, när du senast ändrade bevakningens branscher eller kommuner och hur långt den nattliga genomgången har kommit, så att bara det som är nytt för dig räknas. Matchar en bevakning fler företag än vi kan gå igenom sparar vi inga nya träffar för den. Det här ingår i tjänsten och kräver inget samtycke. E-post om branschbevakningar skickas bara med ditt samtycke, se avsnittet Bevakningsnotiser i bakgrunden. Inga uppgifter om dig lämnas till SCB.",
    en: "Industry watches. If you create an industry watch, we store the industries and municipalities you choose and any name you give it. We use them to show companies in Statistics Sweden's business register that have their registered office in those municipalities and belong to those industries, and the ads from them. Every night we go through new ads from those companies and store a hit for each new ad, whether or not it matches your profile. The number of new ads is shown on the Overview, and the ads are shown on the watch's page of new ads and under Notifications. Which of them match your matching preferences is worked out when you open the page and is not stored. We also store how far you have seen, when you last changed the watch's industries or municipalities and how far the nightly run has got, so that only what is new to you is counted. If a watch matches more companies than we can go through, we store no new hits for it. This is part of the service and requires no consent. Emails about industry watches are only sent with your consent, see the section Background watch notifications. No data about you is passed to Statistics Sweden.",
  },
  {
    key: "privacy.sections.6.paragraphs.0",
    sv: "Om du vill kan du slå på fyra saker, var för sig: bevakning av nya annonser, e-postnotiser och, som egna val under e-postnotiser, mejl om nya annonser från företag du följer och mejl om nya annonser från dina branschbevakningar. Behandlingen i det här avsnittet sker bara för det du själv aktivt slår på. Den rättsliga grunden är ditt samtycke (artikel 6.1 a). Alla fyra är avstängda som standard. Slår du på något av dem sparar vi en uppgift om att och när du lämnade ditt samtycke till just det, så att vi kan visa att behandlingen är laglig. Slår du på bevakningen av nya annonser matchar vi nya annonser mot din profil i bakgrunden. Dem som passar sparar vi i listan Mina matchningar, tillsammans med hur väl de passar och vilka av dina kompetenser de matchar, och vi visar dem under Notiser. Listan börjar med aktiva annonser från de senaste 7 dagarna. Antalet matchande annonser på Översikt räknar vi fram för sig, utifrån dina matchningsönskemål. Det ingår i tjänsten och kräver inget samtycke. Med e-postnotiser mejlar vi dig toppmatchningar direkt och en rapport med toppmatchningar, starka matchningar och bra matchningar, när bevakningen av nya annonser är på. I samma rapport mejlar vi nya annonser från företag du följer och från dina branschbevakningar, om du har valt det. Gav du samtycke till bevakningen innan e-postnotiser blev ett eget val, omfattade det samtycket redan mejlen, och därför är e-postnotiser på för dig om du inte hade stängt av dem. Nya annonser från företag du följer och från dina branschbevakningar visas i appen utan samtycke, eftersom det ingår i tjänsten. Det beskrivs i avsnittet Konto, profil och ansökningar.",
    en: "If you want, you can turn on four things, each on its own: a watch for new job ads, email notifications and, as separate choices under email notifications, emails about new ads from companies you follow and emails about new ads from your industry watches. The processing in this section only takes place for what you actively turn on yourself. The legal basis is your consent (Article 6(1)(a)). All four are off by default. If you turn any of them on, we store a record that you gave your consent to it and when, so that we can demonstrate that the processing is lawful. If you turn on the watch for new job ads, we match new job ads against your profile in the background. We save the ones that fit in the list My matches, together with how well they fit and which of your skills they match, and we show them under Notifications. The list starts with active job ads from the last 7 days. We work out the number of matching job ads on the Overview separately, from your matching preferences. That is part of the service and requires no consent. With email notifications, we email you top matches right away and a report with top matches, strong matches and good matches, while the watch for new job ads is on. In the same report we email new ads from companies you follow and from your industry watches, if you have chosen that. If you consented to the watch before email notifications became a choice of their own, that consent already covered the emails, so email notifications are on for you unless you had turned them off. New ads from companies you follow and from your industry watches are shown in the app without consent, because that is part of the service. This is described in the section Account, profile and applications.",
  },
  {
    key: "privacy.sections.6.paragraphs.2",
    sv: "Notiserna skickas med e-post till adressen du har på ditt konto och levereras av Scaleway SAS i Frankrike, som behandlar e-posten i leverantörens region fr-par. Leverantören utfäster i personuppgiftsbiträdesavtalet att behandlingen sker inom EU. Vad det innebär för dina uppgifter står i avsnittet Mottagare av uppgifter nedan.",
    en: "The notifications are sent by email to the address on your account and delivered by Scaleway SAS in France, which processes the email in the provider's fr-par region. The provider undertakes in the data processing agreement that the processing takes place within the EU. What that means for your data is described in the section Recipients of data below.",
  },
  {
    key: "privacy.sections.9.list.10",
    sv: "Företag du följer. Vilka företag du följer och träffarna på deras annonser sparas så länge ditt konto finns. Slutar du följa ett företag visas varken företaget eller dess träffar längre, men uppgifterna finns kvar tills ditt konto raderas enligt punkterna ovan.",
    en: "Companies you follow. Which companies you follow and the hits on their ads are kept for as long as your account exists. If you stop following a company, neither the company nor its hits are shown any longer, but the data remains until your account is deleted in accordance with the points above.",
  },
  {
    key: "privacy.sections.9.list.11",
    sv: "Branschbevakningar. En branschbevakning sparas tills du tar bort den eller tills ditt konto raderas enligt punkterna ovan. Tar du bort den raderas den direkt, tillsammans med dess träffar och de företag vi har räknat fram för den. En träff rensas automatiskt vid den nattliga genomgången efter att annonsen har slutat vara aktiv, och den visas inte någonstans efter att annonsen har slutat vara aktiv. Har du samtyckt till mejl om branschbevakningar sparar vi när du senast gav samtycket och när du återkallade det så länge ditt konto finns.",
    en: "Industry watches. An industry watch is kept until you remove it or until your account is deleted in accordance with the points above. If you remove it, it is deleted immediately, together with its hits and the companies we worked out for it. A hit is removed automatically in the nightly run after the ad has stopped being active, and it is not shown anywhere once the ad has stopped being active. If you have consented to emails about industry watches, we keep the time when you last gave that consent and when you withdrew it for as long as your account exists.",
  },
  {
    // #2138 (ADR 0208)
    key: "privacy.sections.9.list.12",
    sv: "Sparade matchningar. De annonser vi har sparat åt dig i Mina matchningar finns kvar så länge de är aktiva, men längst tills du stänger av bevakningen av nya annonser eller tills ditt konto raderas enligt punkterna ovan. När en annons inte längre är aktiv visas den inte i listan, och matchningen raderas automatiskt, oftast natten efter och senast inom en vecka. Tar du bort någon av yrkesgrupperna Präster, Pastorer m.fl., Diakoner eller Chefer och ledare inom trossamfund ur dina matchningsönskemål raderas matchningarna från den yrkesgruppen direkt. Stänger du av bevakningen raderas alla matchningar direkt. När du gav samtycket till bevakningen och när du senast återkallade det sparas så länge ditt konto finns.",
    en: "Saved matches. The job ads we have saved for you in My matches are kept for as long as they are active, but no longer than until you turn off the watch for new job ads or until your account is deleted in accordance with the points above. When a job ad is no longer active it is not shown in the list, and the match is deleted automatically, usually the following night and within a week at the latest. If you remove any of the occupational groups Präster, Pastorer m.fl., Diakoner or Chefer och ledare inom trossamfund (priests, pastors and similar, deacons, and leaders of religious communities) from your matching preferences, the matches from that occupational group are deleted immediately. If you turn the watch off, all matches are deleted immediately. When you gave the consent to the watch and when you last withdrew it are kept for as long as your account exists.",
  },
];

// Signature 6 (security-auditor, #1665, the DPIA addendum's T7): the paragraphs that describe the Branschbevakning mail.
const SIGNED_CRITERION_MAIL: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.6.paragraphs.1",
    sv: "Rapporten kommer varje dag eller varje vecka, som du själv väljer, och bara när det finns något nytt. Den kan ha tre delar: matchningar, nya annonser från företag du följer och nya annonser från dina branschbevakningar. Rapporten listar toppmatchningar, starka matchningar och bra matchningar, med annonsens titel och arbetsgivarens namn. Du väljer själv vilka. Toppmatchningar som vi redan har mejlat dig direkt kan stå med igen, och rapporten kan komma även om den bara innehåller sådana. Gav du samtycke till e-postnotiser innan toppmatchningar och bra matchningar ingick i rapporten listar vi dem bara om du själv slår på dem i dina inställningar. Av bra matchningar, och av toppmatchningar som vi inte redan har mejlat dig, kommer bara de med som vi har sparat efter att de slogs på för dig. När de slogs på och när du stängde av dem sparar vi så länge ditt konto finns. Rapporten kan också visa hur många andra matchningar du har fått. En del är med bara så länge samtycket till den gäller. För branschbevakningar innehåller rapporten annonsernas titlar, arbetsgivarnas namn och hur många annonser som är nya, men inte vad du har döpt bevakningen till eller vilka branscher och kommuner du har valt. Bara träffar som vi har sparat efter att du gav samtycket kommer med, och de jämförs inte med din profil när rapporten skapas. Vi sparar vad som har mejlats och när, så att samma annons annars inte mejlas igen.",
    en: "The report arrives every day or every week, as you choose, and only when there is something new. It can have three parts: matches, new ads from companies you follow and new ads from your industry watches. The report lists top matches, strong matches and good matches, with the ad's title and the employer's name. You choose which of them yourself. Top matches that we have already emailed you right away can be listed again, and the report can arrive even if it holds only those. If you consented to email notifications before top matches and good matches were part of the report, we list them only if you turn them on yourself in your settings. Of good matches, and of top matches that we have not already emailed you, only those that we have saved after they were turned on for you are included. We keep the time when they were turned on and when you turned them off for as long as your account exists. The report can also show how many other matches you have had. A part is included only as long as the consent to it applies. For industry watches, the report contains the titles of the ads, the names of the employers and how many ads are new, but not what you have named the watch or which industries and municipalities you have chosen. Only hits that we have stored after you gave your consent are included, and they are not compared with your profile when the report is created. We store what has been emailed and when, so that the same ad is otherwise not emailed again.",
  },
  {
    key: "privacy.sections.6.paragraphs.3",
    sv: "Du kan när som helst återkalla ett samtycke genom att stänga av det i dina inställningar. Återkallar du samtycket till bevakning av nya annonser slutar vi att i bakgrunden matcha nya annonser mot din profil, och vi raderar direkt de matchningar vi har sparat. De försvinner då från Mina matchningar och Notiser, och vi mejlar dig inte heller några matchningar. Antalet matchande annonser på Översikt påverkas inte. Slår du på bevakningen igen fyller vi på listan med aktiva annonser från de senaste 7 dagarna. Matchningar på annonser som kom in innan du stängde av bevakningen mejlar vi inte. För att kunna skilja ut dem, och för att kunna visa när samtycket har gällt, sparar vi när du senast återkallade det. Stänger du av e-postnotiser slutar vi mejla dig både matchningar och nya annonser från företag du följer och från dina branschbevakningar, men bevakningen fortsätter i appen om du har den på. Samtyckena till mejl om företag du följer och om branschbevakningar återkallas samtidigt. Återkallar du samtycket till mejl om företag du följer slutar vi mejla dem till dig. Så länge det samtycket gäller och du har valt Endast annonser som matchar min profil för ett företag, jämför vi företagets nya annonser med din profil när mejlet skapas, även om du har återkallat samtycket till bevakning av nya annonser. Återkallar du samtycket till mejl om branschbevakningar slutar vi mejla dem till dig, men de visas som vanligt i appen. Slår du på mejlen om företag du följer eller om branschbevakningar igen mejlar vi bara annonser som vi hittar därefter. Stänger du bara av de direkta mejlen om toppmatchningar eller de starka matchningarna i rapporten slutar vi skicka just det, men dina samtycken står kvar. Toppmatchningar kan fortfarande stå med i rapporten om du har valt det. Stänger du av hela rapporten skickar vi den inte. Samtyckena till mejl om företag du följer och om branschbevakningar återkallas samtidigt. Dina val av matchningar och samtycket till e-postnotiser står kvar. Slår du på rapporten igen kan den ta med matchningar som vi har sparat medan den var av, men inga som vi sparade för mer än 14 dagar sedan. Stänger du av toppmatchningar eller bra matchningar i rapporten listar vi dem inte förrän du själv slår på dem igen. Då listar vi bara matchningar som vi sparar därefter, och toppmatchningar som vi redan har mejlat dig direkt. Att du återkallar ett samtycke påverkar inte att behandlingen var laglig innan du återkallade det.",
    en: "You can withdraw a consent at any time by turning it off in your settings. If you withdraw your consent to the watch for new job ads, we stop matching new job ads against your profile in the background, and we delete the matches we have saved right away. They then disappear from My matches and Notifications, and we email you no matches either. The number of matching job ads on the Overview is not affected. If you turn the watch on again, we fill the list with active job ads from the last 7 days. We do not email you matches for job ads that came in before you turned the watch off. To be able to tell them apart, and to be able to show when the consent has applied, we store when you last withdrew it. If you turn off email notifications, we stop emailing you both matches and new ads from companies you follow and from your industry watches, but the watch continues in the app if you have it on. The consents to emails about companies you follow and about industry watches are withdrawn at the same time. If you withdraw your consent to emails about companies you follow, we stop emailing them to you. As long as that consent applies and you have chosen Only ads that match my profile for a company, we compare the company's new ads with your profile when the email is created, even if you have withdrawn your consent to the watch for new job ads. If you withdraw your consent to emails about industry watches, we stop emailing them to you, but they are shown in the app as usual. If you turn the emails about companies you follow or about industry watches on again, we only email ads that we find after that. If you only turn off the emails sent right away about top matches or the strong matches in the report, we stop sending just that, but your consents remain. Top matches can still be listed in the report if you have chosen that. If you turn off the whole report, we do not send it. The consents to emails about companies you follow and about industry watches are withdrawn at the same time. Your choices of matches and the consent to email notifications remain. If you turn the report on again, it can include matches that we saved while it was off, but none that we saved more than 14 days ago. If you turn off top matches or good matches in the report, we do not list them until you turn them on again yourself. We then list only matches that we save after that, and top matches that we have already emailed you right away. Withdrawing a consent does not affect the lawfulness of the processing before you withdrew it.",
  },
];

// Signature 5 (security-auditor, #1981 PR 4 plan ruling 8, 2026-10-24): the DMARC aggregate reports dmarc@ receives,
// published under Art. 14(5)(b).
const SIGNED_DMARC_REPORTS: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.3.list.10",
    sv: "Rapporter om e-post som skickas i vårt namn. E-postleverantörer som tar emot mejl där jobbliggaren.se står som avsändare, till exempel Google, skickar oss sammanställningar över vilka servrar som har skickat sådana mejl och om mejlen klarade kontrollen av att de verkligen kom från oss. Sammanställningarna innehåller de avsändande servrarnas IP-adresser, antal mejl och kontrollernas resultat, men inte mejlens innehåll. En IP-adress kan ibland höra till en enskild person, till exempel den som skickar e-post från en egen server. Rapporterna tas emot i vår brevlåda dmarc@jobbliggaren.se. Tjänsten läser in dem automatiskt och sparar IP-adressen, antalet mejl, om mejlen klarade kontrollerna, avsändardomänen, vilken leverantör som rapporterade och vilken period rapporten gäller. Uppgifterna visas bara för den som administrerar tjänsten. Vårt berättigade intresse är att upptäcka om någon skickar e-post i vårt namn utan att få göra det, och att våra egna mejl inte stoppas som förfalskade. Uppgifterna kommer från de leverantörer som skickar rapporterna, inte från den som skickade mejlet. Rapporterna innehåller inga kontaktuppgifter till dem det gäller, så vi kan inte informera dem direkt och beskriver därför behandlingen här. Vill du utöva dina rättigheter för en sådan uppgift behöver du ange vilken IP-adress det gäller.",
    en: "Reports on email sent in our name. Email providers that receive emails where jobbliggaren.se appears as the sender, for example Google, send us summaries of which servers have sent such emails and whether the emails passed the check that they really came from us. The summaries contain the sending servers' IP addresses, the number of emails and the results of the checks, but not the content of the emails. An IP address can sometimes belong to an individual, for example someone who sends email from their own server. The reports are received in our mailbox dmarc@jobbliggaren.se. The service imports them automatically and stores the IP address, the number of emails, whether the emails passed the checks, the sender domain, which provider reported and which period the report covers. The data is shown only to those who administer the service. Our legitimate interest is to detect whether anyone sends email in our name without being allowed to, and to keep our own emails from being stopped as forged. The data comes from the providers that send the reports, not from the person who sent the email. The reports contain no contact details for the people concerned, so we cannot inform them directly and therefore describe the processing here. If you want to exercise your rights regarding such data, you need to state which IP address it concerns.",
  },
  {
    key: "privacy.sections.7.paragraphs.7",
    sv: "STRATO GmbH (leverantör för inkommande e-post, Tyskland) tar emot och lagrar den e-post du skickar till vår kontaktadress kontakt@jobbliggaren.se, till exempel när du vill utöva dina rättigheter. De uppgifter som lämnas är din e-postadress och det du själv skriver i meddelandet. Vi behåller sådan korrespondens i tolv månader efter att ärendet har avslutats. Om posten aldrig blir ett avslutat ärende behåller vi den i tolv månader från det att den kom in. STRATO tar också emot och lagrar de rapporter om e-post som skickas i vårt namn som andra e-postleverantörer skickar till dmarc@jobbliggaren.se, se avsnittet Säkerhet, drift och produktfunktioner.",
    en: "STRATO GmbH (provider for incoming email, Germany) receives and stores the email you send to our contact address kontakt@jobbliggaren.se, for example when you want to exercise your rights. The data disclosed is your email address and what you write in the message yourself. We keep such correspondence for twelve months after the matter has been closed. If the message never becomes a closed matter, we keep it for twelve months from the day it arrived. STRATO also receives and stores the reports on email sent in our name that other email providers send to dmarc@jobbliggaren.se, see the section Security, operations and product features.",
  },
  {
    key: "privacy.sections.9.list.14",
    sv: "Rapporter om e-post som skickas i vårt namn. Rapporterna sparas i tolv månader från det att de kom in och raderas därefter. I vår databas sker raderingen automatiskt.",
    en: "Reports on email sent in our name. The reports are kept for twelve months from the day they arrived and are then deleted. In our database they are deleted automatically.",
  },
];

// The backup recipient and retention (#197). security-auditor made the published text a precondition for the first
// upload (2026-11-29, 2026-11-30): the recipient entry is false the moment a backup reaches a provider it does not name.
const BACKUP_RECIPIENT: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.7.paragraphs.4",
    sv: "Scaleway SAS (leverantör för e-post och för lagring av säkerhetskopior, Frankrike) levererar all e-post från tjänsten via Scaleway Transactional Email. Det gäller både de notiser du själv slår på och e-post om ditt konto, till exempel för att bekräfta din e-postadress eller meddela att adressen har ändrats. E-posten behandlas i leverantörens region fr-par, och leverantören utfäster i personuppgiftsbiträdesavtalet att behandlingen sker inom EU.",
    en: "Scaleway SAS (provider for email and for backup storage, France) delivers all email from the service via Scaleway Transactional Email. That covers both the notifications you turn on yourself and email about your account, for example to confirm your email address or to tell you that the address has been changed. The email is processed in the provider's fr-par region, and the provider undertakes in the data processing agreement that the processing takes place within the EU.",
  },
  {
    key: "privacy.sections.7.paragraphs.5",
    sv: "För e-posten lämnas din e-postadress och meddelandets innehåll till Scaleway SAS. Att du får notisen visar samtidigt att du har slagit på bevakningen. Byter du e-postadress går aviseringen om bytet till din tidigare adress, som därmed också lämnas till leverantören.",
    en: "For email, the data disclosed to Scaleway SAS is your email address and the content of the message. Receiving the notification also shows that you have turned that feature on. If you change your email address, the notice about the change goes to your previous address, which is therefore also disclosed to the provider.",
  },
  {
    key: "privacy.sections.7.paragraphs.6",
    sv: "Scaleway SAS lagrar också våra säkerhetskopior, som finns för att tjänsten ska kunna återställas efter ett fel. Varje natt görs en kopia av tjänstens databas, där ditt konto, din profil, dina ansökningar, ditt cv och dina övriga uppgifter i tjänsten finns. Skärmbilder i feedback och tjänstens interna kö för bakgrundsjobb ingår inte. Kopian krypteras på vår server innan den skickas. Krypteringsnycklarna till cv, personliga brev, anteckningar och uppföljningar ingår inte i den kopian utan skickas som en egen krypterad kopia. Scaleway SAS får bara krypterade kopior och har ingen nyckel till dem. Kopiorna lagras i leverantörens region fr-par i Frankrike, inom EU. Hur länge de sparas står i avsnittet Säkerhet längre ner.",
    en: "Scaleway SAS also stores our backups, which exist so that the service can be restored after a failure. Every night a copy is made of the service's database, which holds your account, your profile, your applications, your CV and your other data in the service. Screenshots in feedback and the service's internal queue for background jobs are not included. The copy is encrypted on our server before it is sent. The encryption keys for CVs, cover letters, notes and follow-ups are not part of that copy but are sent as a separate encrypted copy. Scaleway SAS receives only encrypted copies and holds no key to them. The copies are stored in the provider's fr-par region in France, within the EU. How long they are kept is stated in the section Security further down.",
  },
  {
    key: "privacy.sections.9.list.15",
    sv: "Säkerhetskopior. Uppgifter som har raderats ur tjänsten finns kvar i våra säkerhetskopior tills kopiorna har raderats helt. Hur länge kopiorna sparas står i avsnittet Säkerhet längre ner.",
    en: "Backups. Data that has been deleted from the service remains in our backups until the backups have been entirely deleted. How long the backups are kept is stated in the section Security further down.",
  },
  {
    key: "privacy.sections.14.paragraphs.1",
    sv: "När den permanenta raderingskörningen rensar ditt konto tas din krypteringsnyckel bort ur den aktiva databasen. Kvarvarande krypterade uppgifter där går då inte att läsa (kryptoradering). Kontoraderingen tar inte bort säkerhetskopior omedelbart. Varje kopia av databasen raderas automatiskt efter 30 dagar. Kopian av krypteringsnycklarna ersätts vid varje lyckad nattlig säkerhetskopiering och raderas annars automatiskt efter 90 dagar. För att skydda kopiorna mot att skrivas över kan en raderad eller ersatt kopia sedan finnas kvar hos leverantören som tidigare version, i 7 dagar till för en kopia av databasen och i 1 dygn till för kopian av krypteringsnycklarna, innan leverantörens dagliga rensning raderar den helt. En kopia av databasen är alltså helt borta inom cirka 40 dagar efter att den gjordes. Inom cirka 3 dygn efter nästa lyckade nattliga säkerhetskopiering går dina krypterade uppgifter därför inte heller att läsa i de äldre kopiorna. Dina övriga uppgifter finns kvar i kopiorna av databasen tills dessa har raderats helt.",
    en: "When the permanent deletion job cleans up your account, your encryption key is removed from the active database. Remaining encrypted data there can no longer be read (crypto-erasure). Account deletion does not remove backups immediately. Each copy of the database is deleted automatically after 30 days. The copy of the encryption keys is replaced at every successful nightly backup and is otherwise deleted automatically after 90 days. To protect the copies against being overwritten, a deleted or replaced copy may then remain with the provider as an earlier version, for 7 more days for a copy of the database and for 1 more day for the copy of the encryption keys, before the provider's daily clean-up deletes it entirely. A copy of the database is thus entirely gone within about 40 days of being made. Within about 3 days of the next successful nightly backup, your encrypted data can therefore no longer be read in the older copies either. Your other data remains in the copies of the database until those have been entirely deleted.",
  },
  {
    key: "recruiterNotice.sections.0.paragraphs.3",
    sv: "För drift och säkerhetskopiering anlitar vi leverantörer som behandlar uppgifterna för vår räkning (personuppgiftsbiträden). Vilka de är står i integritetspolicyn, i avsnittet Mottagare av uppgifter.",
    en: "For hosting and backups we engage suppliers that process the data on our behalf (data processors). Who they are is stated in the privacy policy, in the section Recipients of data.",
  },
  {
    key: "recruiterNotice.sections.2.paragraphs.2",
    sv: "Uppgifter som har raderats finns kvar i våra krypterade säkerhetskopior tills kopiorna är helt borta, inom cirka 40 dagar efter raderingen.",
    en: "Data that has been deleted remains in our encrypted backups until the backups are entirely gone, within about 40 days of the deletion.",
  },
];

// The counts-only replay of the CV import over stored original files (#2365 L8a). security-auditor ruled this wording
// (2026-12-01); the published text is a gate for the replay's first run.
// The sentence in list.3 about a file that could not be read whole came with #2556 and is not part of that ruling:
// security-auditor ruled it on 2026-12-26 and Klas approved this wording the same day. It says "notice" and "during
// the import" because the original is withheld only where the import itself sees an unread part.
// "In the file" in the same item is Klas's wording of 2026-12-27 (#2556), read by security-auditor that day: the check
// also reads text beside the CV's main text.
const CV_IMPORT_REPLAY: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.2.paragraphs.2",
    sv: "En cv-fil du laddar upp kan innehålla uppgifter om andra personer, till exempel referenser. Sådana uppgifter behandlas bara som en del av ditt eget dokument, till exempel när filens text läses ut för din egen cv-granskning eller när tjänsten läser sparade filer för att hitta och rätta fel i cv-importen, se nästa stycke. Uppgifterna visas aldrig för någon annan och används aldrig för att kontakta någon. Filen lagras krypterad.",
    en: "A CV file you upload may contain information about other people, for example references. Such information is processed only as part of your own document, for example when the file's text is read out for your own CV review or when the service reads stored files to find and correct faults in the CV import, see the next paragraph. That information is never shown to anyone else and never used to contact anyone. The file is stored encrypted.",
  },
  {
    key: "privacy.sections.2.paragraphs.3",
    sv: "För att hitta och rätta fel i cv-importen kan tjänsten på vårt initiativ läsa sparade originalfiler på nytt. Tjänsten öppnar då filen på vår server och läser in den med samma cv-import som tjänsten använder idag när ett cv laddas upp. Sedan räknar tjänsten hur det gick jämfört med när filen laddades upp, till exempel om importen hittade några kompetenser. Filen och dess innehåll visas inte för någon. Det enda om filerna som lämnar en sådan körning är antal för alla filer tillsammans, aldrig något om en enskild fil eller person. Inget nytt sparas om dig eller om någon annan som nämns i filen, och filen ändras inte. Filerna i ett konto som håller på att raderas läses inte, och inte heller en fil som du har sparat trots att vi hittade ett personnummer i den. Läsningen bygger på samma rättsliga grund som importen, fullgörande av avtal (artikel 6.1 b). Vi bedömer att den är förenlig med det ändamål du laddade upp filen för (artikel 6.4), eftersom den bara görs för att cv-importen i tjänsten ska fungera. Läsningen gör inte att filen sparas längre, se avsnittet Hur länge vi sparar uppgifter.",
    en: "To find and correct faults in the CV import, the service may on our own initiative read stored original files again. The service then opens the file on our server and reads it with the same import the service uses today when a CV is uploaded. After that, the service counts how it went compared with when the file was uploaded, for example whether the import found any skills. The file and its content are not shown to anyone. The only information about the files that leaves such a run is counts for all the files together, never anything about an individual file or person. Nothing new is stored about you or about anyone else mentioned in the file, and the file is not changed. The files of an account that is being deleted are not read, nor is a file you saved even though we found a personal identity number in it. The reading rests on the same legal basis as the import, performance of a contract (Article 6(1)(b)). We assess that it is compatible with the purpose for which you uploaded the file (Article 6(4)), because it is done only so that the CV import in the service works. The reading does not cause the file to be kept for longer, see the section How long we keep data.",
  },
  {
    key: "privacy.sections.2.list.3",
    sv: "Din uppladdade originalfil av cv:t. När du importerar ett cv sparar vi filen du laddade upp i original och krypterad, så att du kan ladda ner den igen och senare arbeta vidare från den. Märker vi vid importen att vi inte kan läsa hela filen sparas den inte. Tjänsten kan också läsa den sparade filen för att hitta och rätta fel i cv-importen, på det sätt som beskrivs ovan. Hittar vi ett personnummer i filen sparas filen bara om du uttryckligen godkänner det när du laddar upp den; utan ditt godkännande sparas den inte. Kontrollen är regelbaserad och kan missa ett nummer, till exempel ett som skrivits på ett ovanligt sätt eller som ligger i en bild. En fil som du har sparat trots att vi hittade ett personnummer i den läses inte för att hitta och rätta fel. Du kan när som helst ångra ditt val genom att ta bort utkastet eller cv:t, då raderas filen direkt.",
    en: "Your uploaded original CV file. When you import a CV, we store the file you uploaded in its original form and encrypted, so you can download it again and later continue working from it. If we notice during the import that we cannot read the whole file, it is not stored. The service may also read the stored file to find and correct faults in the CV import, in the way described above. If we find a personal identity number in the file, the file is stored only if you explicitly approve it when you upload the file; without your approval it is not stored. The check is rule-based and can miss a number, for example one written in an unusual way or contained in an image. A file you saved even though we found a personal identity number in it is not read to find and correct faults. You can withdraw your choice at any time by removing the draft or the CV, and the file is then deleted immediately.",
  },
  {
    key: "terms.sections.4.paragraphs.1",
    sv: "Det innehåll du själv lägger upp, till exempel ditt cv och dina ansökningstexter, är och förblir ditt. Du behåller alla rättigheter till det. Du ger oss en begränsad rätt att behandla innehållet för två ändamål: dels för att driva tjänsten åt dig, till exempel lagra, visa och matcha det mot annonser, dels, för en cv-fil du har laddat upp, för att hitta och rätta fel i cv-importen på det sätt som beskrivs i integritetspolicyn. Den rätten gäller bara så länge det behövs för att leverera tjänsten till dig och upphör när du raderar innehållet eller ditt konto. Vi använder inte ditt innehåll för något annat än de två ändamålen, och vi säljer det inte vidare.",
    en: "The content you upload yourself, for example your CV and your application texts, is and remains yours. You retain all rights to it. You grant us a limited right to process the content for two purposes: first, to run the service for you, for example to store, display and match it against ads, and second, for a CV file you have uploaded, to find and correct faults in the CV import in the way described in the privacy policy. That right applies only for as long as it is needed to deliver the service to you and ends when you delete the content or your account. We do not use your content for anything other than those two purposes, and we do not sell it on.",
  },
];

// The matching preferences, and what a religious occupation among them can say (#2512; Klas, 2026-12-23).
const MATCHING_PREFERENCES: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "privacy.sections.2.list.1",
    sv: "Språkval och dina matchningsönskemål, till exempel yrke, region, anställningsform och kompetenser du vill matcha mot. Används för att visa relevanta jobb och anpassa tjänsten efter dina val. Anger du hur många år du har arbetat i ett yrke sparar vi det också. Det visas i dina matchningsönskemål och påverkar inte matchningen. Väljer du ett religiöst yrke, till exempel präst, pastor eller diakon, kan valet säga något om din tro. Du bestämmer själv om du vill ange det, och du kan ta bort det när du vill.",
    en: "Language preference and your matching preferences, for example occupation, region, type of employment and skills you want to match against. Used to show relevant jobs and to tailor the service to your choices. If you state how many years you have worked in an occupation, we store that too. It is shown in your matching preferences and does not affect the matching. If you choose a religious occupation, for example priest, pastor or deacon, the choice may say something about your faith. It is up to you whether to state it, and you can remove it at any time.",
  },
];

const SCB_ADVERTISING_BLOCK: ReadonlyArray<{ key: string; sv: string; en: string }> = [
  {
    key: "terms.sections.4.paragraphs.3",
    sv: "Uppgifterna om företag kommer från SCB:s företagsregister, där ett företag kan ha reklamspärr, det vill säga ha avsagt sig marknadsföring via post, e-post och telefon. Eftersom vi inte visar vilka företag som har reklamspärr får du inte använda uppgifterna för att marknadsföra varor eller tjänster till företagen via post, e-post eller telefon.",
    en: "The company data comes from Statistics Sweden's business register, where a company can have an advertising block, meaning that it has opted out of marketing by post, email and telephone. Because we do not show which companies have an advertising block, you may not use the data to market goods or services to the companies by post, email or telephone.",
  },
];

const WITHDRAWN_BY_BACKUP_VERSIONING: ReadonlyArray<{ catalogue: unknown; locale: string; claim: string }> = [
  { catalogue: sv, locale: "sv", claim: "Efter nästa lyckade nattliga säkerhetskopiering går dina krypterade uppgifter därför inte heller att läsa i de äldre kopiorna." },
  { catalogue: sv, locale: "sv", claim: "Dina övriga uppgifter finns kvar i kopiorna av databasen tills dessa har raderats." },
  { catalogue: sv, locale: "sv", claim: "Uppgifter som har raderats finns kvar i våra krypterade säkerhetskopior tills kopiorna raderas efter 30 dagar." },
  { catalogue: sv, locale: "sv", claim: "Uppgifter som har raderats ur tjänsten finns kvar i våra säkerhetskopior tills kopiorna har raderats." },
  { catalogue: en, locale: "en", claim: "After the next successful nightly backup, your encrypted data can therefore no longer be read in the older copies either." },
  { catalogue: en, locale: "en", claim: "Your other data remains in the copies of the database until those have been deleted." },
  { catalogue: en, locale: "en", claim: "Data that has been deleted remains in our encrypted backups until the backups are deleted after 30 days." },
  { catalogue: en, locale: "en", claim: "Data that has been deleted from the service remains in our backups until the backups have been deleted." },
];

// What the passages above said before, and the replay makes false.
const WITHDRAWN_BY_CV_IMPORT_REPLAY: ReadonlyArray<{ catalogue: unknown; locale: string; claim: string }> = [
  { catalogue: sv, locale: "sv", claim: "bara för din egen användning" },
  { catalogue: sv, locale: "sv", claim: "används aldrig för något annat ändamål" },
  { catalogue: sv, locale: "sv", claim: "Vi använder inte ditt innehåll för något annat ändamål" },
  { catalogue: en, locale: "en", claim: "only for your own use" },
  { catalogue: en, locale: "en", claim: "never used for any other purpose" },
  { catalogue: en, locale: "en", claim: "We do not use your content for any other purpose" },
];

// #1815. The last two came with #2556: the check also reads text that stands outside the CV's main text, so the
// policy says "in the file" (Klas, 2026-12-27).
const WITHDRAWN_PERSONNUMMER_CLAIM: ReadonlyArray<{ catalogue: unknown; locale: string; claim: string }> = [
  { catalogue: sv, locale: "sv", claim: "Innehåller filens text ett personnummer" },
  { catalogue: en, locale: "en", claim: "If the file's text contains a personal identity number" },
  { catalogue: sv, locale: "sv", claim: "ett personnummer i filens text" },
  { catalogue: en, locale: "en", claim: "a personal identity number in the file's text" },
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

describe("content-legal consent-withdrawal copy (ADR 0164 D8, security-auditor signature 2)", () => {
  it.each(SIGNED)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal public-page notice (ADR 0166, security-auditor signature 3)", () => {
  it.each(SIGNED_PUBLIC_PAGE)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal company watches and Branschbevakningar (ADR 0175, security-auditor signature 4)", () => {
  it.each(SIGNED_COMPANY_WATCHES)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal DMARC aggregate reports (#1981, security-auditor signature 5)", () => {
  it.each(SIGNED_DMARC_REPORTS)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal Branschbevakning mail (#1665, security-auditor signature 6)", () => {
  it.each(SIGNED_CRITERION_MAIL)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal backup recipient and retention (#197)", () => {
  it.each(BACKUP_RECIPIENT)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });

  it.each(WITHDRAWN_BY_BACKUP_VERSIONING)("$locale no longer says \"$claim\"", ({ catalogue, claim }) => {
    expect(JSON.stringify(catalogue)).not.toContain(claim);
  });
});

describe("content-legal matching preferences (#2512)", () => {
  it.each(MATCHING_PREFERENCES)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal SCB advertising block (#2403)", () => {
  it.each(SCB_ADVERTISING_BLOCK)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });
});

describe("content-legal CV import replay (#2365 L8a)", () => {
  it.each(CV_IMPORT_REPLAY)("$key stands whole in sv and en", ({ key, sv: s, en: e }) => {
    expect(read(sv, key)).toBe(s);
    expect(read(en, key)).toBe(e);
  });

  it.each(WITHDRAWN_BY_CV_IMPORT_REPLAY)("$locale no longer says \"$claim\"", ({ catalogue, claim }) => {
    expect(JSON.stringify(catalogue)).not.toContain(claim);
  });
});

describe("content-legal personnummer check on an uploaded CV file (#1815)", () => {
  it.each(WITHDRAWN_PERSONNUMMER_CLAIM)("$locale no longer says \"$claim\"", ({ catalogue, claim }) => {
    expect(JSON.stringify(catalogue)).not.toContain(claim);
  });
});
