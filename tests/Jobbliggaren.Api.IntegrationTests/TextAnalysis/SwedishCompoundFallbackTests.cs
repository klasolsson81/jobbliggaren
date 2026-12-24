using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;
using WeCantSpell.Hunspell;

namespace Jobbliggaren.Api.IntegrationTests.TextAnalysis;

/// <summary>
/// The compound fallback of <see cref="HunspellSpellChecker"/> on the shipped sv_SE dictionary
/// (#2100), measured: how many real compounds and how many realistic typos each get through. The
/// counts are exact because the dictionary bytes are pinned, so a change of the rule shows its
/// trade-off here. A sample of what the rule is for, not of the language.
/// </summary>
public class SwedishCompoundFallbackTests(ITestOutputHelper output)
{
    private static readonly HunspellSpellChecker Checker = new();

    private static readonly WordList Dictionary =
        WordList.CreateFromFiles(HunspellSpellChecker.DictionaryPath, HunspellSpellChecker.AffixPath);

    // Correctly spelled compounds of the kind Swedish CVs use.
    private const string Compounds =
        """
        produktionsredo produktionsnära produktionssatt produktionssätta leveransredo driftsäker
        driftsatt driftsätta driftsättning molnbaserad molnbaserade molntjänster webbaserad webbaserade
        webbtjänster webbutveckling databasdesign databashantering systemutveckling systemutvecklare
        systemförvaltning systemintegration kravställning kravställa kravanalys kravinsamling testdriven
        testautomatisering testautomation enhetstester integrationstester regressionstester
        kodgranskning kodgranskningar kodkvalitet kodbas mjukvaruutveckling mjukvaruarkitektur
        programvaruutveckling versionshantering felsökning felanmälan ärendehantering
        ärendehanteringssystem kundbemötande kundfokuserad kundorienterad kundnära kundtjänst
        kundservice kundmöten kundkontakt kundnöjdhet kundansvarig serviceinriktad serviceminded
        lösningsorienterad lösningsfokuserad resultatinriktad resultatorienterad resultatansvar
        målinriktad målmedveten målfokuserad kvalitetsmedveten kvalitetssäkring kvalitetssäkra
        kostnadsmedveten kostnadseffektiv tidseffektiv säkerhetsmedveten säkerhetsklassad
        säkerhetsansvarig affärsdriven affärsnära affärsutveckling affärskritisk affärskritiska
        verksamhetsnära verksamhetskritisk verksamhetskritiska verksamhetsutveckling datadriven
        datadrivna användarvänlig användarvänliga användarcentrerad användargränssnitt
        användbarhetstester tillgänglighetsanpassad tillgänglighetsanpassning prestandaoptimering
        prestandaoptimerade sökmotoroptimering processförbättring processförbättringar projektledning
        projektledare projektplanering projektgrupp projektbaserad delprojektledare teamledare
        teamarbete teamorienterad arbetsledning arbetsledare arbetsmiljöansvar arbetsmiljöarbete
        schemaläggning bemanningsplanering personalansvar personalansvarig personalplanering
        budgetansvar budgetuppföljning fakturahantering leverantörsreskontra kundreskontra
        löneadministration lönehantering bokslutsarbete månadsbokslut årsbokslut redovisningsekonom
        momsredovisning kassahantering varuplock varupåfyllning varumottagning orderhantering orderplock
        lagerarbete lagerhantering lagersaldo truckkörning truckkort godsmottagning inventeringsarbete
        butiksarbete butikssäljare försäljningsansvarig försäljningsarbete merförsäljning marknadsföring
        marknadsföringskampanjer innehållsproduktion kampanjplanering patientsäkerhet patientnära
        patientkontakt läkemedelshantering medicindelning omvårdnadsarbete omvårdnadsansvar
        vårdplanering hemtjänst äldreomsorg demensvård avdelningsansvarig journalföring gruppledare
        handledaransvar elevhälsa undervisningsmaterial lektionsplanering klassföreståndare storköksvana
        livsmedelshygien egenkontroll hygienrutiner bygglovshandlingar ritningsläsning maskinunderhåll
        maskinoperatör processoperatör svetsarbete elinstallationer felavhjälpande underhållsarbete
        underhållsplanering förbättringsarbete förändringsarbete förändringsledning utvecklingsmiljö
        utvecklingsteam utvecklingsarbete testmiljö produktionsmiljö driftmiljö infrastrukturlösningar
        säkerhetskopiering nätverksadministration informationssäkerhet dataskyddsfrågor
        myndighetskontakter myndighetsutövning handläggningstider ärendemängd beslutsunderlag
        rapportskrivning mötesprotokoll mötesbokning resebokning kalenderhantering kontorsadministration
        receptionsarbete telefonväxel språkkunskaper stresstålig stresståligt lättlärd noggrannhet
        samarbetsvillig samarbetsinriktad ansvarstagande initiativrik initiativtagande självgående
        helhetsansvar helhetssyn slutanvändare slutkund realtidsdata mikrotjänster händelsestyrd
        händelsedriven händelsedrivna komponentbaserad komponentbibliotek designsystem
        gränssnittsutveckling behörighetshantering behörighetsstyrning autentiseringsflöde
        betalningslösning betalningsflöden betalsystem lösenordshantering loggövervakning
        driftövervakning larmhantering incidenthantering leveransprecision leveransansvar
        logistikansvarig transportplanering ruttplanering fordonsunderhåll körkortsbehörighet
        hållbarhetsarbete hållbarhetsfrågor miljömedveten miljöcertifiering upphandlingsunderlag
        avtalsförhandling avtalsuppföljning leverantörskontakter leverantörsbedömning inköpsansvarig
        nyckeltalsuppföljning kvartalsrapportering rekryteringsarbete rekryteringsprocesser
        introduktionsutbildning kompetensutveckling utbildningsansvarig utbildningsmaterial
        examensarbete kandidatuppsats praktikperiod sommarjobb extrajobb deltidsanställd heltidsanställd
        timanställd tillsvidareanställd visstidsanställning driftredo testredo startredo säljredo
        marknadsredo lanseringsredo releaseredo framtidsredo stridsredo kundredo beredskapsredo
        projektnära forskningsnära tekniknära användarnära brukarnära marknadsnära praktiknära
        arbetslivsnära butiksnära driftnära säljnära klientnära elevnära hårdvarunära chefsnära
        personalnära budgetsatt tidssatt tidsatt prissatt nyckeltalssatt marknadssatt schemasatt
        drifttagen driftsatta driftsattes produktionssatta produktionssattes produktionssätter
        systemägare produktägare processägare testbar skalbar skalbarhet återanvändbar underhållsbar
        driftsäkra datasäkra tidskritisk uppdragsbaserad evidensbaserad forskningsbaserad
        värderingsstyrd målstyrd målstyrning processorienterad detaljorienterad teknikintresserad
        teknikkunnig datorvana datavan datorvan serviceinriktat servicekänsla servicemedveten
        säljinriktad säljande säljdriven säljorienterad resultatdriven affärsmässig affärsmässigt
        relationsskapande relationsbyggande teambyggande teambuilding teamspelare lagspelare ansvarsfull
        ansvarsmedveten kvalitetsinriktad kvalitetsstyrning kvalitetsmässig strukturskapande
        nyfikenhetsdriven utvecklingsdriven utvecklingsinriktad teknikdriven insiktsdriven
        användardriven behovsstyrd schemalagd schemalagda schemalagt schemalade koordineringsansvar
        huvudansvarig medansvarig skiftledare skiftansvarig platsansvarig platschef driftchef
        driftsansvarig driftansvarig produktionsansvarig produktionsledare produktionsplanering
        lageransvarig kassaansvarig butiksansvarig webbansvarig itansvarig itsupport itsystem
        backendutveckling frontendutveckling backendutvecklare frontendutvecklare fullstackutvecklare
        devopsmiljö apiutveckling pipelinehantering dashboardutveckling releasehantering sprintplanering
        sprintbaserad backloggprioritering kanbantavla scrumteam agilt scrummästare onlineförsäljning
        kundklubbsansvarig kampanjansvarig eventplanering eventansvarig workshopledare workshopledning
        storytellingkampanj budgetarbete helgarbete nattarbete skiftarbete kvällsarbete barnpassning
        barngrupp barnskötare förskolelärare fritidsledare elevassistent resursperson
        behandlingsassistent boendestödjare boendestöd stödboende brukarcentrerad brukarfokuserad
        personcentrerad personcentrerat patientfokuserad patientcentrerad rehabiliteringsinriktad
        hälsofrämjande hälsoinriktad läkemedelsdelegering delegeringsansvar läkemedelsdelning
        såromläggning provtagning blodprovstagning vitalparametrar dokumentationsansvar
        dokumentationsvana riskbedömning riskbedömningar riskanalys avvikelsehantering
        avvikelserapportering avvikelserapporter lyfthjälpmedel förflyttningsteknik städrutiner
        lokalvård fönsterputs golvvård matlagning menyplanering serveringsvana barvana kökserfarenhet
        köksansvar kallskänka varmkök allergianpassad specialkost byggarbete byggledning takläggning
        golvläggning kakelsättning plåtarbete ställningsbyggnad formsättning armeringsarbete
        betonggjutning markarbete grävmaskinsförare hjullastare lastbilschaufför yrkestrafikförare
        budkörning distributionskörning kylkedja paketsortering returhantering avvikelsefri skadefri
        olycksfri kostnadsfri felfri felfritt klagomålshantering reklamationshantering
        återkopplingssamtal medarbetarsamtal utvecklingssamtal lönesamtal lönesättande lönesatt
        kollektivavtalsfrågor arbetsrättsfrågor försäkringsärenden skadereglering skattedeklarationer
        koncernredovisning koncernbokslut likviditetsplanering kassaflödesanalys prognosarbete
        försäljningsstatistik försäljningsdriven försäljningsinriktad försäljningsrapporter mätbar
        självlärd självständighetsinriktad nytänkande lyhördhet flerspråkig tvåspråkig svensktalande
        engelskspråkig engelsktalande arabisktalande internationaliseringsarbete gränsöverskridande
        tvärfunktionell tvärfunktionella tvärfunktionellt branschledande marknadsledande världsledande
        banbrytande tidsbesparande kostnadsbesparande arbetsbesparande energibesparande resurssnål
        energisnål energieffektivt prestandakrävande minneskrävande tidskrävande datakrävande
        kompetenskrävande
        """;

    // One slip each: a dropped, doubled, swapped or wrong letter, or a missing linking "s".
    private const string Typos =
        """
        utvcklare utvekling utveckligar utveklare utveckade utvecklla erfarehet erfarenhett erfarenehet
        erfaranhet erfarenhter ansavrig ansvarg ansvarrig ansvaradde ansvarde projektledarre
        projketledare projeketledare projektledere projektlednig prjektledare projektlednign kundtjäst
        kundtjänstt kundtjänts kundjtänst kundservise kundbemötnade kundbemötade kunbemötande leverarade
        levererde levrerade leverasner leveranseer samarbette samrbete sammarbete samarbetee
        kvalitetsäkring kvalitesäkring kvalitetssäkrnig kvalitétssäkring kvallitet kvalitett sytem
        systemm systemutvekling systemutvecklig systemutevckling systematsikt databass databser
        databashantreing databashanterin webutveckling webbutvekling webbutveklare verksamhett versamhet
        verksamhetsutvekling verksamheds verksamhetsutvecklig organisaton organsiation organisatin
        organisationn admininstration administation administrtion administrativaa ekonomii ekonmi
        redovising redovisnig redovisnng fakutrering faktuerering faktureringg bokförng bokförinng
        bokföringg försäljing försälning försäljnig försäljningg föräljning försäljningsansvarg
        marknadföring marknadsförning marknadsförig marknadsfröing kommunikaton komunikation
        kommunikationn kommuniktion kommunicerra strukturrerad strukturead struktureard noggran nogrann
        noggrannt noggrannhett självgåande sjävgående självgåend självständing självstänigt
        självständigtt sjävständig problemlösnig problemlösing problemlösnning problmlösning
        arbetsledere arbetleda arbetslednig arbetsleddning arbetmiljö arbetsmilljö arbetsuppifter
        arbetsupgifter arbetsuppgfiter arbetsuppgiter schemaläggnig schemalägning shemaläggning
        personalansvrig personallansvar personalansavr budgetansvr budgettansvar budjetansvar
        lageraarbete lagerabete lagerhanterig lagerhateirng truckörkort trukkort truckörning
        varumottagnig varumotagning orderhantreing ordehantering patientsäkerthet patientsäkehet
        patienssäkerhet omvårdnand omvårnad omvårdand omvårdnadd undersköterka undersköteska
        underskötersksa sjuksköteska sjukskötersk sjuksötare läkemedelshanterig läkmedelshantering
        dokumentaion dokumentatin dokumentationn handledniing handlednig handlingsläggare handlägare
        ärendehanterig ärendehantreing ärendenhantering ärendahantering möteboknig mötesprotkoll
        planerring planeirng planerig planeringg genomfröde genomförrde genmförde implementerde
        implemeterade implementeraade implementerng utbildnig utbilding utbildningg utbilldning
        kunskapper kunskper kunnskap kunskappar kompetenns kompentens kompetes kompetensutvekling
        ansvarsområdde ansvarområde ansvarsomrdåe förbätring förbättrig förbätringsarbete
        förbättringsarbte förbättringsarbett effektivisserade effektivserade efektivisera felsöknig
        felsökninng felsökingar fellsökning integrattion integraton integrationnstester testautomatisrig
        testauttomatisering enhetsttester enhetestester driftsäting driftsätning driftsättnng
        produktionredo produktionsreddo produktionssredo produktionsrredo molnbaserrad molnbasserad
        molntjäsnter användarvänllig användavänlig användarvänlg inivierade initativ initiaitv
        initiatvirik målinrikrad målinriktadd målmedevten lösningsorientrad lösningorienterad
        lösningsorienteradd resultainriktad resultatinriktadd samordnig samordande samordnadde
        samordningg uppföljnig uppfölning upföljning uppföljningg rapporterng raportering rapportteing
        rekrytterring rekrytring rekryteringg kampajer kampannjer stresståglig stresstållig tillsamans
        tilsammans tillsammanns kontinuerlight kontinuelig kontiunerlig regelbundett regelbudnet
        dagligenn dagliggen prestandaoptimernig prestandoptimering säkerhetsanvarig säkerhetansvarig
        säkerhetskopierig nätverskadministration nätverksadminstration behörighetshanterig
        behörigethshantering kravstäling kravställnig kravstälning projektplanerig projektplannering
        kodgranksning kodgransknig versionshantreing versionhantering kalendehantering inköpsansvraig
        fakturahantreing fakturahatering fakturahantteing kassahanterng kasahantering hygienruttiner
        storköksvanna
        """;

    // Two words written together by mistake.
    private const string MissingSpaces =
        """
        arbetademed ansvaradeför tillexempel isamband tillsammansmed arbetadeinom ansvarartill
        jobbademot kunderoch kundersamt projektinom projektsamt lagersamt ledningav utvecklingav
        utvecklingsamt systemsom butikdär teamettill försäljningtill planeringinför arbetetmed
        erfarenhetfrån erfarenhetinom ansvaretför personalunder lagretunder kundtjänstunder
        """;

    [Theory]
    [InlineData("produktionsredo")]
    [InlineData("driftredo")]
    [InlineData("affärsnära")]
    [InlineData("produktionssatt")]
    public void Check_CompoundTheDictionaryCannotBuild_ReturnsTrueWithoutSuggestions(string word)
    {
        Dictionary.Check(word, TestContext.Current.CancellationToken).ShouldBeFalse("the dictionary alone rejects it, so the fallback decides.");

        Checker.Check(word, TextLanguage.Swedish).ShouldBeTrue();
        Checker.Suggest(word, TextLanguage.Swedish).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("erfarehet")] // a plain typo
    [InlineData("produktionsreddo")] // a typo in the last part
    [InlineData("produktonsredo")] // a typo in the first part
    [InlineData("produktionredo")] // the linking "s" is missing
    [InlineData("arbetadeinom")] // two words, and the first cannot begin a compound
    [InlineData("projektsamredo")] // "projektsam" borrows letters from the probe "arbete"
    public void Check_Typo_ReturnsFalse(string word) =>
        Checker.Check(word, TextLanguage.Swedish).ShouldBeFalse();

    [Fact]
    public void Check_English_GetsNoCompoundFallback()
    {
        Checker.Check("productionready", TextLanguage.English).ShouldBeFalse();
        Checker.Check("produktionsredo", TextLanguage.English).ShouldBeFalse();
    }

    [Fact]
    public void Check_TokenLongerThanAnyWord_IsNotSplit()
    {
        var word = string.Concat(Enumerable.Repeat("produktions", 4)) + "redo";

        Checker.Check(word, TextLanguage.Swedish).ShouldBeFalse();
    }

    [Fact]
    public void Check_AVeryLongRunOfLetters_IsRejectedWithoutBeingSplit()
    {
        // CV text is user input. The time is written out and not asserted: it is the dictionary's own.
        var run = new string('å', 100_000);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        Checker.Check(run, TextLanguage.Swedish).ShouldBeFalse();

        output.WriteLine($"100 000 letters: {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Fallback_AcceptsMostCompoundsAndFewTypos()
    {
        Measure(nameof(Compounds), Compounds).ShouldBe((556, 57, 37));
        Measure(nameof(Typos), Typos).ShouldBe((299, 297, 5));
        Measure(nameof(MissingSpaces), MissingSpaces).ShouldBe((28, 26, 3));
    }

    private (int Total, int RejectedByDictionary, int AcceptedByFallback) Measure(string name, string list)
    {
        var words = list.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var rejected = words.Where(w => !Dictionary.Check(w, TestContext.Current.CancellationToken)).ToList();
        var accepted = rejected.Where(w => Checker.Check(w, TextLanguage.Swedish)).ToList();
        output.WriteLine($"{name}: accepted {string.Join(' ', accepted)}");
        output.WriteLine($"{name}: still rejected {string.Join(' ', rejected.Except(accepted))}");

        return (words.Length, rejected.Count, accepted.Count);
    }
}
