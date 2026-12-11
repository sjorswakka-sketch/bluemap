# Fase 23 — Unity is de hoofdversie

Op 28 november 2026 gaf sjors het laatste go. De branch `claude/affectionate-mendel-vc1idx`, tot nu toe de Godot-game, is doorgeschoven naar de Unity-migratie. Dat is een gewone vooruitspoeling: de Godot-commit `a8a988be27835dec979d2523a3a85a34385eac54` is een voorouder van de Unity-branch, er is niets overschreven en er is geen force-push gebruikt. Pull request 28 is daarmee samengevoegd.

## Wat er nu op de hoofdbranch staat

- Het Unity-project in `unity/`, met alle 22 overgezette fases en hun controles.
- De **volledige Godot-bron, ongewijzigd**: alle 1.732 oorspronkelijke bestanden staan nog op dezelfde plek met dezelfde bytes en Git-modes. Je kunt het project nog steeds in Godot 4.4.1 openen.
- Beide bouwroutes: `Windows-versie bouwen` bouwt en test de Godot-game zoals altijd; `Unity-migratie controleren` controleert de Unity-bron en de gepubliceerde Unity-download, nu ook bij elke wijziging op de hoofdbranch.

De speelbare Unity-versie is de [Windows-download 0.75](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase79-preview-992125a7), zie hieronder. De omschakeling zelf veranderde geen spelcode en is gedaan op de eindcontroles van fase 22: 801 controles in de echte Windows-speler, 820 Python-tests en alle stappen van de broncontrole.

## Afwerkronde: een gewone opstart

Direct na de omschakeling is de opstart afgewerkt. De game begint nu met een **titelscherm**: Doorgaan (het avontuur dat je het laatst hebt opgeslagen wordt geopend, met je taal en volume), Nieuw spel, Nieuw spel+ zodra je het hebt uitgespeeld, geluid, bediening, opslag en import, afsluiten en de taalknop. Een nieuw avontuur opent met de **openingspagina's** van de Godot-game; in Nieuw spel+ is dat de legende van de Blauwe Kaart. Je levens staan als **hartjes** in beeld, getekend met het oorspronkelijke hartjesbeeld. Escape brengt je vanuit de menu's terug naar het titelscherm; "Opslaan en naar profielen" in het pauzemenu doet dat nu ook. Het scherm voor import van je Godot-opslag zit achter **Opslag en import**.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase23-preview-4259c060), versie 0.19.0-phase23. ZIP `BlueMapUnityPreview-phase-23-4259c060-Windows-x64.zip`: 76,774,718 bytes, SHA256 `26fdedb8b39596df5f96d9e20c19eea148baf397d7500411f4533aabf4401dcf`. De echte Windows-speler slaagt voor 802 controles en alle 820 Python-tests zijn groen. Het titelscherm is in de automatische test getekend en op zijn keuzes gecontroleerd; de gewone opstart met muis en toetsenbord is niet door een mens nagelopen.

Voor wie verder wil bouwen staat in [unity/UITBREIDEN.md](../../unity/UITBREIDEN.md) hoe de game in elkaar zit, hoe je inhoud en regels toevoegt en wat eerst een opknapbeurt nodig heeft voordat graphics en engine worden geüpgraded.

## Versie 0.20: eigen naam, bewegend water en eigen Unity-inhoud

- **Het programma heet `BlueMapQuest.exe`.** Eerdere downloads heten nog `BlueMapUnityProbe.exe` en blijven controleerbaar; de opslag staat los van de programmanaam.
- **Het water beweegt**, volgens de regels van de Godot-game: glinsteringen op het meer (elke tegel in zijn eigen ritme), stroming op stromend water en rimpels op stil water, stoom boven de warmwaterbron en een geiser die elke twaalf seconden drie seconden spuit. De stoom is getekend met vierkante wolkjes in plaats van ronde. De waterval, de springende vis en vonken ontbreken nog.
- **Unity kan eigen inhoud dragen.** Nieuwe voorwerpen en teksten staan in één bestand dat van de Unity-game zelf is en worden bovenop de oorspronkelijke catalogus gelegd; iets oorspronkelijks vervangen wordt geweigerd, door de game en door de controle `tools/unity_content.py`. Het bestand is leeg uitgeleverd. Kaarten, vijanden, gesprekken, opdrachten, recepten en winkels kunnen nog niet via deze laag worden uitgebreid; [unity/UITBREIDEN.md](../../unity/UITBREIDEN.md) beschrijft hoe dat per soort wordt opengesteld. De vergelijking met Godot blijft gelden voor alles wat oorspronkelijk is.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase24-preview-028e06bc), versie 0.20.0-phase24. ZIP `BlueMapUnityPreview-phase-24-028e06bc-Windows-x64.zip`: 76,777,959 bytes, SHA256 `500ea16903bc2743bf570b312f901cdb22d66c5d7abf39003a1a43589ef4ed13`. De echte Windows-speler slaagt voor 805 controles en alle 826 Python-tests zijn groen. In de eindtest is een proefvoorwerp toegevoegd, in beide talen getoond, opgeslagen, herladen en teruggeschreven voor Godot, en daarna weer verwijderd.

## Versie 0.21: hoe een klap voelt

- **Vonken en schokgolven**, volgens `scripts/entities/fx.gd`: vijf witte vonken bij een rake klap, zestien in de eigen kleur van een vijand die valt, acht warme vonken bij oppakken. Deze effecten van de Godot-game ontbraken in Unity nog.
- **De camera kijkt vooruit**: hij schuift zacht tot dertig pixels in je looprichting en komt terug als je stilstaat. Dit is nieuw ten opzichte van Godot.
- **De controller trilt** kort bij een rake klap en steviger als je zelf geraakt wordt. Ook nieuw; niet met een echte controller getest en nog niet uit te zetten.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase25-preview-a384ab91), versie 0.21.0-phase25. ZIP `BlueMapUnityPreview-phase-25-a384ab91-Windows-x64.zip`: 76,781,752 bytes, SHA256 `52d1d8b63089c61bf122ce4ef8d207f93e5d86d1dd1417c168003bea1aeae7bb`. De echte Windows-speler slaagt voor 806 controles en alle 826 Python-tests zijn groen. De effecten zelf zijn in de eindtest gecontroleerd; dat ze aan de echte gevechtsgebeurtenissen hangen is in de bron gecontroleerd, niet in een gespeeld gevecht. In automatische tests van eerdere fases staan deze effecten uit, zodat hun beeldvergelijkingen geldig blijven.

## Versie 0.22: een levende wereld

- **Vuurvliegjes** buiten in het donker, **vlinders** op een droge dag en **vallende bladeren** in het bos. Ze horen bij plek en uur: niet in sneeuw of woestijn, niet binnen, niet in de regen.
- **Voetsporen** in sneeuw en zand, één per stap, die na zes seconden vervagen.
- **De springende vis** op het meer, met plons en kring, zoals in `scripts/entities/meer_water.gd`. Dit hoorde bij de Godot-game en ontbrak nog.

Vuurvliegjes, vlinders, bladeren en voetsporen zijn nieuw ten opzichte van Godot. Alles is versiering. De renderer is niet vervangen: de eindtests van eerdere fases vergelijken gerenderde beelden en zouden daarmee ongeldig worden. Echte schaduwen en lichtbronnen die schaduw werpen zitten er dus nog niet in.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase26-preview-571be86b), versie 0.22.0-phase26. ZIP `BlueMapUnityPreview-phase-26-571be86b-Windows-x64.zip`: 76,785,633 bytes, SHA256 `60cb3e8018959467afddc09748c5f91c043566164df655311672ec31e4674a1c`. De echte Windows-speler slaagt voor 807 controles en alle 826 Python-tests zijn groen. Hoe het er in beweging uitziet heeft nog geen mens beoordeeld; in het testbeeld zijn de vuurvliegjes klein.

## Versie 0.23: een instellingenscherm

In het pauzemenu onder **Meer instellingen…** en op het titelscherm onder **Instellingen** regel je taal, muziek, geluid en dempen (die horen bij je profiel) en de schakelaars van deze computer: volledig scherm, controllertrilling, de camera die vooruitkijkt, vonken en schokgolven, de levende wereld en bewegend water. De schakelaars blijven bewaard in de eigen instellingen van de game. Automatische tests houden ze alleen in het geheugen en lezen of wijzigen je eigen instellingen niet.

Dit is één nieuw scherm in het bestaande tekensysteem; de andere menu's zijn niet opnieuw opgebouwd. Volledig scherm is niet door een mens geprobeerd, ook niet op een scherm dat geen 16:9 is.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase27-preview-b3debe8e), versie 0.23.0-phase27. ZIP `BlueMapUnityPreview-phase-27-b3debe8e-Windows-x64.zip`: 76,791,917 bytes, SHA256 `b4d7ab384c2749015be6f68670085950e8bdd3d8a7df6d1924521b4c2c186656`. De echte Windows-speler slaagt voor 808 controles en alle 826 Python-tests zijn groen.

## Versie 0.24: eigen gesprekken, opdrachten en praatjes

De inhoudlaag van versie 0.20 kan nu ook **gesprekken**, **opdrachten** en **extra praatjes voor bestaande bewoners** dragen. Een extra praatje heeft altijd een voorwaarde, zodat het oorspronkelijke gesprek van een bewoner de terugval blijft; een praatje zonder voorwaarde wordt geweigerd, net als het vervangen van een oorspronkelijk gesprek of een oorspronkelijke opdracht. `tools/unity_content.py` controleert ook dat verwijzingen bestaan, dat voorwaarden en acties bekend zijn en dat elke Nederlandse tekst een Engelse heeft.

Er is nog geen nieuw verhaal toegevoegd: het bestand is leeg uitgeleverd en voor spelers verandert er niets zichtbaars. Nieuwe gebieden en vijanden kunnen nog niet via deze laag.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase28-preview-f90ccc01), versie 0.24.0-phase28. ZIP `BlueMapUnityPreview-phase-28-f90ccc01-Windows-x64.zip`: 76,793,799 bytes, SHA256 `ffd661138b5019fcad3a6495997770a7a15a96316882871def8e8cf8df57cfc8`. De echte Windows-speler slaagt voor 809 controles en alle 836 Python-tests zijn groen. In de eindtest is een proefgesprek met keuze gevoerd met Oudste Bram, een proefopdracht gestart en afgerond, in beide talen, met opslaan, herladen en terugschrijven voor Godot.

## Versie 0.25: de gekozen stijl

Sjors koos op 3 december 2026 uit vijf opties de stijl "warm verhaal" met de lijnen van "helder en strak" alleen om figuren en vijanden.

- **Warm verhaal**: lichte tinten warmer, schaduwen koeler, een zachte gloed op lichte plekken en donkerdere hoeken. Het is een bewerking van het beeld van de wereldcamera (`WarmStoryEffect.cs`, `BlueMapWarmStory.shader`); menu's en het HUD worden daarna getekend en blijven zoals ze waren.
- **Lijn om figuren**: de speler, bewoners en vijanden krijgen een dunne donkere lijn (`FigureOutline.cs`); bomen, huizen en voorwerpen niet.

Beide staan aan en zijn los uit te zetten bij Instellingen. In automatische tests van eerdere fases blijft de camera volledig onaangeroerd, zodat hun beeldvergelijkingen geldig blijven.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase29-preview-ce313e15), versie 0.25.0-phase29. ZIP `BlueMapUnityPreview-phase-29-ce313e15-Windows-x64.zip`: 76,802,633 bytes, SHA256 `b4b2cc1f5aafcd4f47a7fdb90b33e3890cf17a2efa2f0c468370300c8e919d3a`. De echte Windows-speler slaagt voor 810 controles en alle 836 Python-tests zijn groen. De eindtest meet op het gerenderde beeld dat het midden warmer wordt en de rand donkerder, en telt de lijnen om de figuren. Hoe het er in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.26: de basis voor de nieuwe pixel-art look

Sjors legde op 3 december 2026 een stijlgids vast voor een nieuwe pixel-art look: tegels van 64 pixels, personages van 96 pixels hoog, een vast palet, zon van linksboven en een beeld dat alleen op hele veelvouden wordt getoond. Die look wordt in stappen gebouwd; dit is stap 1, de techniek.

- **Schakelaar**: bij Instellingen staat "Nieuwe look (in opbouw): scherpe pixels". Hij staat uit, zodat de game er standaard uitziet als versie 0.25.
- **Hele veelvouden**: staat hij aan, dan kiest `PixelPicture.cs` de beeldmaat zo dat een getekende pixel precies een heel aantal schermpixels groot is (2x op 1080p, 4x op 4K) en zet de camera op het raster van getekende pixels. In het venster van 1152 x 648 verandert er niets.
- **Tekenbladen**: `PixelArtLibrary.cs` laadt gewone PNG-tekenbladen uit `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt` volgens `index.json`. Een blad kan door handwerk worden vervangen zonder code te wijzigen. Het eerste blad is de held in vooraanzicht (14 beelden); het is nog niet in het spel te zien.

Sorteren op voetpunt en doorschijnende boomkruinen had de game al. De nieuwe tekeningen zelf volgen per onderdeel: terrein, voorwerpen, personages, effecten, menu's.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase30-preview-bbb012ac), versie 0.26.0-phase30. ZIP `BlueMapUnityPreview-phase-30-bbb012ac-Windows-x64.zip`: 76,820,973 bytes, SHA256 `47b1c4e9b48ca69316e5b7332489ac0db9e382ec567fa0de497e3363ff9d2ac9`. De echte Windows-speler slaagt voor 811 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm uitziet heeft nog geen mens beoordeeld.

## Versie 0.27: de nieuwe look krijgt zijn grond

Stap 2 van de nieuwe pixel-art look. Staat de schakelaar "Nieuwe look (in opbouw)" bij Instellingen aan, dan tekent de game gras, pad en water opnieuw op 64 pixels per tegel.

- **Tekenblad**: `terrain.png` in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt` bevat gras, pad en water als naadloos herhalende vlakken van 256 pixels, een vlak met randruis, en losse tekeningen van bloemen en graspollen. Wie het blad vervangt door handwerk hoeft geen code te wijzigen.
- **Overgangen**: `PixelTerrain.cs` laat de hogere soort (gras boven pad boven water) met een rafelige rand in de lagere groeien, rondt hoeken af en geeft water een oever met ondiep water. Er is geen rechte naad meer langs het raster.
- **Bovenop het origineel**: de oorspronkelijke tegels en hun botsvlakken blijven staan; de nieuwe grond ligt er net boven. Bomen, struiken, stenen, de put en het hek staan op het nieuwe gras doordat hun oude gras is weggelaten.

Nog niet: huizen, voorwerpen, figuren, effecten en menu's zijn nog de oude tekeningen en steken af tegen de donkerdere grond. Sneeuw, zand, moeras, grot en steen zijn nog niet opnieuw getekend. Het nieuwe water beweegt nog niet zelf.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase31-preview-5c36da21), versie 0.27.0-phase31. ZIP `BlueMapUnityPreview-phase-31-5c36da21-Windows-x64.zip`: 76,979,295 bytes, SHA256 `e03114622fafe99a992ec343a66ef06ba1ac2352828c346fc6bbadbde7773d9e`. De echte Windows-speler slaagt voor 812 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm uitziet heeft nog geen mens beoordeeld.

## Versie 0.28: de nieuwe look krijgt zijn voorwerpen

Stap 3 van de nieuwe pixel-art look. Met de schakelaar "Nieuwe look (in opbouw)" aan tekent de game nu ook de voorwerpen die bij de kaart zelf horen opnieuw op 64 pixels per tegel.

- **Tekenblad**: `objects.png` in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt` bevat bomen (4), dode bomen, struiken, stenen, hek, put, kisten, brugplanken, dak (9 delen), muur (9 delen), raam, deur en de stenen tempelmuur.
- **Bomen**: de bestaande kruin van elke gewone boom krijgt de tekening van de hele nieuwe boom en houdt zijn plek, volgorde en doorschijnen als je erachter loopt. Zet je de look uit, dan komt de oude tekening terug.
- **Huizen**: `PixelTerrain.cs` kiest per tegel het juiste deel van dak en muur aan de hand van de buren (nok, dakrand, zijkant, schaduw onder de dakrand, stenen voet) en legt raam of deur erbovenop.

Nog niet: losse voorwerpen (lantaarns, borden, winkelgevel, fontein, standbeeld), figuren, effecten en menu's zijn nog de oude tekeningen. Dennen, wilgen en de ondergronden en muren van andere gebieden zijn nog niet opnieuw getekend.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase32-preview-def476a7), versie 0.28.0-phase32. ZIP `BlueMapUnityPreview-phase-32-def476a7-Windows-x64.zip`: 77,012,512 bytes, SHA256 `e6dc1d131d85410f1769c20002828780b989ba7e7d475d0f7123ebaf999a83bd`. De echte Windows-speler slaagt voor 813 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm uitziet heeft nog geen mens beoordeeld.

## Versie 0.29: de nieuwe look in het dorp

De losse tekeningen van het dorp in de nieuwe look. Over de dorpshuizen lag nog een oude tekening (smederij, winkel, tempelpoort, gilde, herberg); die is nu opnieuw getekend, net als de lantaarn, het bord en de bewaarsteen. De fontein is ook getekend; sinds versie 0.30 toont de game haar ook.

- **Bestanden**: `loose-landmarks.png`, `loose-lantern.png`, `loose-sign.png`, `loose-fountain.png` en `loose-savestone.png` in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt`, met in `index.json` een regel `loose:<naam van de oorspronkelijke opname>`.
- **Regel**: een nieuwe tekening is precies tweemaal zo groot als de opname die zij vervangt en heeft haar draaipunt linksboven. `RouteSourcePresentation.SetPixelLook` wisselt alleen de tekening; plek, volgorde en botsvlak blijven die van het origineel.

Nog niet: figuren, de overige losse voorwerpen (schietschijven, fakkels, bijenkorf, waterval, grondstoffen, kisten), effecten en menu's. Losse voorwerpen en ondergronden van andere gebieden zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase33-preview-0f0bb7cb), versie 0.29.0-phase33. ZIP `BlueMapUnityPreview-phase-33-0f0bb7cb-Windows-x64.zip`: 77,034,342 bytes, SHA256 `0adbd0e0752848d1e973b8c8527071533a6b258fdc1d378ee47ecd04500a1b6c`. De echte Windows-speler slaagt voor 814 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm uitziet heeft nog geen mens beoordeeld.

## Versie 0.30: de held in de nieuwe look

De held is opnieuw getekend, 96 pixels hoog op een vak van 64 bij 96: van voren, van achteren en van opzij (naar rechts is naar links gespiegeld), elk met stilstaan (6 beelden), lopen (8), rennen (8) en een handeling (6). De fontein op het dorpsplein toont nu ook de nieuwe tekening.

- **Bestanden**: `hero.bytes` (een PNG-blad van 1792 bij 288 met een andere uitgang, zodat het ingepakt in de game zit) en `loose-fountain-flowing.png` in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt`, met in `index.json` de bladen `hero:<down|up|left>:<idle|walk|run|act>`.
- **Code**: `PlayerWorld.ShowPixelHero` kiest blad en beeld uit richting en beweging en verbergt de oude lagen; staat de nieuwe look uit, dan is alles zoals voorheen.

Nog niet: in de nieuwe look draagt de held een vast pak, dus gekozen haar, kleding, hoed en uitrusting zijn daar niet te zien. Dorpelingen, dieren en vijanden zijn nog oud en daardoor kleiner dan de held. Rollen, boogschieten, drinken en vissen hebben nog geen eigen beelden.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase34-preview-c2ef6b35), versie 0.30.0-phase34. ZIP `BlueMapUnityPreview-phase-34-c2ef6b35-Windows-x64.zip`: 77,081,891 bytes, SHA256 `e95cacfc1cb40b422a76321ddd3354eab452168b61a746e326ab36eb259437bf`. De echte Windows-speler slaagt voor 815 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.31: de bewoners in de nieuwe look

Alle 33 bewoners met een eigen tekening en de twee dorpswerkers (tuinman en bode) zijn opnieuw getekend, even groot als de held: van voren, van achteren en van opzij, stilstaand (4 beelden) en lopend (8 beelden). Elke bewoner heeft eigen kleuren en kenmerken: hoed, puntmuts, muts of helm, kap, hoofdband, baard, lang haar, gewaad of schort.

- **Bestand**: `people.bytes` (een PNG-blad van 2304 bij 3360 met een andere uitgang) in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt`, een rij per bewoner, met in `index.json` de bladen `people:<naam van het oorspronkelijke blad>:<down|up|left>:<idle|walk>`.
- **Code**: `RouteSourcePresentation.PixelPerson` wisselt de tekening voor bewoners met een dagroutine (`UpsertResident`) en voor bewoners die alleen staan; plek, volgorde en botsvlak blijven die van het origineel.

Nog niet: wat bewoners in de hand hielden (staf, speer, boog, lantaarn, boek, schep). Paars bestaat niet in het vaste palet, dus paarse kleren zijn blauw of roodbruin. Alle bewoners hebben hetzelfde postuur. De kat, dieren, vijanden en de figuren uit herinneringen zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase35-preview-60ee3a7f), versie 0.31.0-phase35. ZIP `BlueMapUnityPreview-phase-35-60ee3a7f-Windows-x64.zip`: 77,771,010 bytes, SHA256 `7f369595041bd546677c09d7635b58b5b134ffa9e324178a9247eef650389035`. De echte Windows-speler slaagt voor 816 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.32: de eerste dieren en vijanden in de nieuwe look

Negen dieren en vijanden zijn opnieuw getekend, met de hand in code zoals de held: de groene, rode en blauwe slijm, de vleermuis, de haas, de mot, de meeuw, de vos en de kat. Elk heeft evenveel beelden als het origineel, met dezelfde betekenis (rustig, geschrokken of op de vlucht), op vakken van 64 bij 64: twee keer het oorspronkelijke vak, getoond op dubbele dichtheid, zodat grootte, plek, schaduw en botsvlak gelijk blijven.

- **Bestand**: `foes.bytes` (een PNG-blad van 256 bij 576 met een andere uitgang) in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt`, een rij per dier, met in `index.json` de bladen `foe:<naam van het oorspronkelijke blad>`.
- **Code**: `EncounterPresentation.PixelFrame` geeft de nieuwe tekening voor een beeld van een oorspronkelijk blad, of niets als dat dier nog oud is. Het gevecht (`EncounterPresentation.Actor`) en de kaart (`RouteSourcePresentation.PixelCreature`) vragen het daar op.

Nog niet: de andere 26 vijanden en dieren, waaronder de skeletten, de magier, de golems en alle eindbazen. In een gebied kunnen oud en nieuw dus naast elkaar staan. Paars bestaat niet in het vaste palet: de vleermuis is grijsblauw. De controle heeft ze in het Fluisterbos gezien, rustend en in een gevecht; haas, mot, meeuw en de rode en blauwe slijm zijn daar niet in beeld geweest.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase36-preview-f173fa2c), versie 0.32.0-phase36. ZIP `BlueMapUnityPreview-phase-36-f173fa2c-Windows-x64.zip`: 77,794,124 bytes, SHA256 `7b3771bea849eae0c286a7f8e5f47bf32b8fb83b19c49d3aafb4d7dd6c004fc3`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.33: acht dieren en vijanden erbij in de nieuwe look

Erbij gekomen: de zandhaas, de woestijnvos, de moerasvors, de waterslang, de slijmspuwer, de magier, de prismamot en het skelet met boog. Samen met versie 0.32 zijn nu 17 van de 35 dieren en vijanden nieuw. Het skelet kijkt vier kanten op; daarvoor kan een dier nu een blad per rij hebben (`foe:<blad>`, `foe:<blad>:1`, ...), en `EncounterPresentation.PixelFrame` neemt de rij als derde waarde.

Nog niet: de andere 18, waaronder de golems en alle eindbazen. Paars bestaat niet in het vaste palet: de magier en de prismamot zijn blauw. Het skelet dat naar links kijkt is het gespiegelde beeld van rechts, dus daar valt het licht van de verkeerde kant. De zandhaas en de woestijnvos zijn de haas en de vos in andere kleuren. De dieren van de woestijn en het moeras zijn alleen op het tekenblad bekeken, niet in de game.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase37-preview-485d4abc), versie 0.33.0-phase37. ZIP `BlueMapUnityPreview-phase-37-485d4abc-Windows-x64.zip`: 77,828,081 bytes, SHA256 `b1964f20d953d832bc02f25b444b00416057191b0d483260147ad9ef277106e7`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.34: alle dieren en vijanden in de nieuwe look

De laatste 18 zijn getekend, waaronder de golems, de slijmkoning en de wachter van de diepte; alle 35 bladen hebben nu een nieuwe tekening. Een nieuw vak is twee keer het oorspronkelijke vak (64, 96, 128 of 192 pixels) en wordt op dubbele dichtheid getoond. `foes.bytes` is nu 1536 bij 3040.

Nog niet goed: de grote vijanden zijn dezelfde tekencode met meer pixels (elk dier is getekend op een veld van 64 bij 64 eenheden), dus ze hebben grovere vormen en minder detail dan hun grootte toelaat. Paars bestaat niet in het vaste palet: de leegtegolem is blauw, de wachter grijs met blauwe kristallen. Vijf zijn een andere vijand in andere kleuren (sluiper, huidmot, hoeder, leegtegolem, wachter). De eindbazen en de meeste andere zijn alleen op het tekenblad bekeken, niet in de game. Projectielen, pilaren en aanvalseffecten zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase38-preview-538663bb), versie 0.34.0-phase38. ZIP `BlueMapUnityPreview-phase-38-538663bb-Windows-x64.zip`: 77,901,590 bytes, SHA256 `8037806ffb6ec18b9a1b500a692b78c082cdfb85e832bd72d40956440c58c29a`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.35: het bos in de nieuwe look

Het eerste hele gebied na het dorp. In het Fluisterbos en aan de bosrand zijn de 27 losse tekeningen die nog oud waren opnieuw getekend (planten om te verzamelen, bessenstruiken, noten, paddenstoelen, takken, stenen, koperrots, stronk, kist, hekken, schietschijf, vlag, sporen, waterval), samen in `loose-forest.bytes`. De ruïnemuur (tegel `stone`), de trap van de ruïne en de grotingang zijn nieuwe tegels in `objects.png`; een grotingang krijgt alleen in de open lucht gras onder zich.

Nog niet goed: planten en struiken zijn uit ronde vormen getekend en lijken op elkaar. Roze en paars bestaan niet in het palet. Andere toestanden van een voorwerp (open kist, geplukte struik) zijn nog oud. De waterval beweegt niet. De controle telt in het bos de nieuwe tekeningen en de 68 muurtegels; de rest is op een getekende kaart bekeken. Buiten dorp en bos zijn grond en voorwerpen nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase39-preview-078908f8), versie 0.35.0-phase39. ZIP `BlueMapUnityPreview-phase-39-078908f8-Windows-x64.zip`: 77,942,167 bytes, SHA256 `d1feb8a7d019a6b789481c631b6903d8304e79658d8801197217dd26902b2448`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.36: de grond van de kust in de nieuwe look

Op de zes kustkaarten (kust, haven, landtong, riviermonding, meeuweneiland, getijdenbaai) is de grond opnieuw getekend: zee, ondiep water, strand, duin, klif en de planken van de steigers, in `coast.bytes`. De grondlaag (`PixelTerrain.cs`) kent nu acht soorten grond in een vaste volgorde van laag naar hoog (zee, ondiep, zoet water, strand, pad, duin, gras, klif); een hogere soort groeit met een rafelige rand in elke lagere ernaast, en waar zee of ondiep water het land raakt ligt branding.

Nog niet goed: alleen de grond is nieuw; voorwerpen, gebouwen en bewoners van de kust zijn nog oud. De zee beweegt in de nieuwe look niet. De klif heeft geen hoogte. In de getijdenholte zijn alleen zeewater en planken nieuw. De controle telt op de kustkaart alle 2.088 tegels; de andere vijf kaarten zijn op een getekende kaart bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase40-preview-c9f750c9), versie 0.36.0-phase40. ZIP `BlueMapUnityPreview-phase-40-c9f750c9-Windows-x64.zip`: 78,030,345 bytes, SHA256 `aebe6030833d5975a2a2b00e10ac61803ff879712535bd54db32a45fcfd8acc9`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.37: de voorwerpen van de kust in de nieuwe look

De losse voorwerpen van de kustkaarten en de getijdenholte staan in de index `BlueMapWorldArt` en worden langs dezelfde weg vervangen als die van het bos: een tekening `loose:<bestandsnaam>` van precies twee keer de grootte. 47 nieuwe tekeningen in `loose-coast.bytes`: vuurtoren, nettenschuur, havenkantoor, werkplaatsdeur, zeilboten met meerring, getijdenstations, zeekaarten, waterrad, sluis, rustende wachter, afdak, bank, logboeken en alles wat je aan de kust verzamelt. Vijf tekeningen bestonden al (kruiden, wortels, zaden, braam, bord), omdat de bestandsnaam van de inhoud is afgeleid.

Nog niet goed: de twee bewoners van de haven zijn oud. De rustende wachter is de zwakste tekening. Bloemen lijken op elkaar; roze en paars bestaan niet in het palet. Andere toestanden van een voorwerp zijn oud. De controle telt op de kustkaart de nieuwe tekeningen; de andere kaarten zijn niet in de game bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase41-preview-594e0478), versie 0.37.0-phase41. ZIP `BlueMapUnityPreview-phase-41-594e0478-Windows-x64.zip`: 78,075,333 bytes, SHA256 `d9403936cdab8539acfca83cde396e6e8e2ba0ee74ac2414773a5a596f55a642`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.38: de grot en de mijn in de nieuwe look

De grondlaag kent twee soorten grond meer: de grotvloer (`cave_floor`, ook onder kristallen en stalagmieten) en de rots (`cave_wall`), de hoogste soort. De rots groeit met een rafelige, beschaduwde rand in de vloer; er zijn dus geen muurtegels. De ring van buren telt nu vier bits per buur, zodat er tot vijftien soorten grond kunnen zijn. Grond en tegels staan in `cave.bytes`, vijftien losse tekeningen in `loose-cave.bytes`; de vijf spiegels met lichtstraal zijn de originelen op dubbele grootte, omgezet naar het palet (`to_palette` in `make_cave.py`).

Nog niet goed: de wanden hebben geen hoogte. De mijnwerker en de waterlaag in de mijn zijn oud. Het paarse echokristal is donkerblauw. Op de Stoompiek en in de resonantiekamer staat de nieuwe rots naast oude grond. De controle telt in de grot alle tegels; de mijn is op een getekende kaart bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase42-preview-1767893f), versie 0.38.0-phase42. ZIP `BlueMapUnityPreview-phase-42-1767893f-Windows-x64.zip`: 78,118,086 bytes, SHA256 `aa6a7a826b1195a6c67f323d8b3b71e1d4eb02fb7e7e77dc8c9e82a7f35176b8`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.39: de sneeuw in de nieuwe look

De grondlaag kent twee soorten grond meer: ijs (`ice`, boven water en onder het pad) en sneeuw (`snow`, ook onder pollen, struiken en dennen; boven gras en onder klif en rots). Op een kaart met sneeuw staan rotsen, de put en kratten op sneeuw in plaats van op gras. De den is net als de gewone boom een hele nieuwe boom op de plek van de oude kruin (`PixelTerrain.Tree`, variant 8 en hoger). Grond, pollen, struiken, rotsen en dennen staan in `snow.bytes`, 33 losse tekeningen in `loose-snow.bytes`; alles komt uit `make_snow.py`.

Nog niet goed: de daken hebben geen sneeuw. De vier bewoners en de oude water- en berglaag zijn oud. Spinazie, boerenkool en veldsla lijken op elkaar; rode kool is wijnrood en de alpenaster blauw. Het vuur in de vuurkorf beweegt niet. De controle telt in het IJsdal alle tegels, het ijs en de dennen; de Dampkroon is op een getekende kaart bekeken, de Bergpas niet.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase43-preview-e7ff4044), versie 0.39.0-phase43. ZIP `BlueMapUnityPreview-phase-43-e7ff4044-Windows-x64.zip`: 78,175,988 bytes, SHA256 `50b5007e5212ac4dcb44c77f8e77272da35520057beb7c8e814ca82e45580d40`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.40: de woestijn in de nieuwe look

De grondlaag kent twee soorten grond meer: woestijnzand (`dune_sand`, ook onder pollen en cactussen; boven duin en onder gras) en zandsteen (`sandstone`, boven klif en onder de grotvloer); nu veertien soorten. Het zandsteen werpt net als de rots een diepe schaduw op wat eronder ligt. Op een kaart met woestijnzand staan dode bomen op zand in plaats van op gras. De cactus is een staande tekening van anderhalve tegel hoog, gesorteerd op zijn voet zoals de dode boom. `oasis_grass` is het gewone gras. Grond, pollen en cactussen staan in `desert.bytes`, negen losse tekeningen in `loose-desert.bytes`; alles komt uit `make_desert.py`.

Nog niet goed: het zandsteen heeft geen hoogte. Het pad is de donkere aarde van het dorp. De bewoner en de oude waterlaag zijn oud. De amandel- en de pistacheboom lijken op elkaar. De controle telt in de Dorstvallei alle tegels, het zandsteen en de cactussen; de Zonnekloof is niet bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase44-preview-345776e0), versie 0.40.0-phase44. ZIP `BlueMapUnityPreview-phase-44-345776e0-Windows-x64.zip`: 78,230,531 bytes, SHA256 `6812af444c2cef85dde5f2bd7cf0a7cefd58fdbed1e50844f19f4a3830cd64bf`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.41: het moeras in de nieuwe look

De grondlaag kent twee soorten grond meer: moeraswater (`bog_water`, boven water en onder ijs) en modder (`mud`, boven ijs en onder het strand); nu zestien soorten. Meer passen er niet: de ring van buren heeft vier bits per buur. Een volgend gebied met eigen grond vraagt eerst een bredere ring. Het moeraswater krijgt een donkere oever en een rand van kroos. `marsh_grass` is het gewone gras, ook onder pollen, riet en wilgen. Het riet is een staande tekening van anderhalve tegel hoog, gesorteerd op zijn voet zoals de cactus. De wilg is net als de den een hele nieuwe boom op de plek van de oude kruin (`PixelTerrain.Tree`, variant 16 en hoger). Grond, pollen, riet en wilgen staan in `marsh.bytes`, twaalf losse tekeningen in `loose-marsh.bytes`; alles komt uit `make_marsh.py`.

Nog niet goed: de wilgen aan de rand staan in een strakke rij. De vlonders zijn de brug uit het dorp en het pad is de aarde van het dorp. De drie tentoonstellingstafels verschillen alleen in het lint; de kattenstaart is wijnrood. De oude waterlaag is oud. De controle telt in het Kruipmoeras alle tegels, de wilgen en het riet.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase45-preview-2377f836), versie 0.41.0-phase45. ZIP `BlueMapUnityPreview-phase-45-2377f836-Windows-x64.zip`: 78,311,169 bytes, SHA256 `dc365f0ea10f8d8613a6a65066e3d30098bc9ea49c9e38b2e31f81906a061b66`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.42: de rietkluis en de ruïnes in de nieuwe look

Gebouwde plekken houden rechte randen. Hun tegels gaan daarom niet door de grondlaag met rangen, maar zijn hele tekeningen, net als het dak en de huismuur; de grondlaag (zestien soorten, vol) is niet verbreed. `ruin_floor`, `ruin_cracked` en `ruin_pillar` krijgen een vloertegel uit zestien die op elkaar aansluiten, in vier standen van schaduw (geen, muur erboven, muur links, beide). `ruin_wall` toont de bovenkant van de muur, of de voorkant waar er geen muur onder ligt. De barst ligt als detail op de vloer; de zuil is een staande tekening van anderhalve tegel hoog, gesorteerd op zijn voet. De trap gebruikt de bestaande tekening uit het bos. Alles staat in `vault.bytes`, negen losse tekeningen in `loose-vault.bytes`; alles komt uit `make_vault.py`.

Nog niet goed: grote muurvlakken zijn eentonig. Het water in de rietkluis heeft een rechte rand en de brug is die uit het dorp. Welke zuil afgebroken is volgt uit de plek op de kaart. De bewoner is oud. De controle telt in de ruïnes alle tegels, de barsten en de zuilen; de rietkluis is op een getekende kaart bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase46-preview-03ee0f35), versie 0.42.0-phase46. ZIP `BlueMapUnityPreview-phase-46-03ee0f35-Windows-x64.zip`: 78,370,220 bytes, SHA256 `4545247f293717a905c58e92b12d133f065e5894c32cece684e685bac749350b`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.43: de tempel van binnen in de nieuwe look

Weer hele tegels met rechte randen, zoals in de rietkluis. `hall` in `PixelTerrain.Build` is waar op een kaart met `temple_floor`; alleen daar krijgen `temple_wall` (bovenkant of voorkant), `carpet` (drie kolommen bij drie rijen, naar de buren), `void_stairs` en `temple_door` hun nieuwe tegel. In het dorp houdt de tempelmuur zijn tekening van buiten. `temple_floor` en `temple_rune` krijgen een vloertegel uit een dambord van zestien, in vier standen van schaduw; de rune ligt als detail op de vloer. Alles staat in `temple.bytes`, drie losse tekeningen in `loose-temple.bytes`; alles komt uit `make_temple.py`.

Nog niet goed: runen, trap en zegel zijn blauw in plaats van paars. De runen bewegen niet. De loper heeft bij de uitstulping geen nette hoek. `carpet` en `void_stairs` op andere kaarten (arenahal, dieptes) zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase47-preview-e97559ca), versie 0.43.0-phase47. ZIP `BlueMapUnityPreview-phase-47-e97559ca-Windows-x64.zip`: 78,440,261 bytes, SHA256 `00cdedef6681d8debb994f6535221048eacc8b66fc3fce2bd9c5b8cc82a04c27`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.44: de arena en de arenahal in de nieuwe look

Weer hele tegels met rechte randen. `stadium` in `PixelTerrain.Build` is waar op een kaart met `arena_wall` en zonder `grass`; alleen daar krijgen `arena_sand` en `wood_floor` (zestien tegels in vier standen van schaduw), `arena_wall` (bovenkant of voorkant), `arena_tribune`, `arena_gate`, `arena_arch`, `counter` (linkereind, midden, rechtereind, als detail op de planken) en `carpet` (de loper van de tempel) hun nieuwe tegel. Een krat krijgt daar geen gras maar planken onder zich. In het dorp houdt de arena haar oude muur. Alles staat in `arena.bytes`, vijf losse tekeningen in `loose-arena.bytes`; alles komt uit `make_arena.py`.

Nog niet goed: het publiek (`arena_crowd.gd`) en het scorebord (tekst) zijn oud. De banken en de poorten in de zijmuren zijn niet gedraaid. De arena in het dorp is oud. De controle telt in de ring alle tegels; de hal is op een getekende kaart bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase48-preview-9e4111e4), versie 0.44.0-phase48. ZIP `BlueMapUnityPreview-phase-48-9e4111e4-Windows-x64.zip`: 78,539,315 bytes, SHA256 `5d79eeeffb5e46044cde832890c6f178be2e0c849fbd560ff46564140059878f`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.45: de dieptes in de nieuwe look

Weer hele tegels met rechte randen. `deep` in `PixelTerrain.Build` is waar op een kaart met `void_floor` (de twee dieptes en de echozaal in de grot). `void_floor`, `rune_pad` en `void_crystal` krijgen een vloertegel uit zestien, in vier standen van schaduw; als muur telt daarbij `void_wall` en ook `cave_wall`. De runenplaat ligt als detail op de vloer; het kristal is een staande tekening van anderhalve tegel hoog. `void_wall` toont bovenkant of voorkant; `void_stairs` gebruikt de trap van de tempel. Alles staat in `depths.bytes`, vijf losse tekeningen in `loose-depths.bytes`; alles komt uit `make_depths.py`.

Nog niet goed: paars is diepblauw geworden. De wachter is een stilstaande, hoekige tekening. Twee vormen kristal. In de echozaal sluit de rechte vloer hard aan op de grotwand. De controle telt in de eerste diepte alle tegels; de tweede diepte en de echozaal zijn niet in de build bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase49-preview-b17fbde1), versie 0.45.0-phase49. ZIP `BlueMapUnityPreview-phase-49-b17fbde1-Windows-x64.zip`: 78,596,970 bytes, SHA256 `606f9e0b7c5fe936af224ae83376cc92e67d565c84ef90da459a03bc4d7e5eeb`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.46: de getijdenholte in de nieuwe look

Weer hele tegels met rechte randen. `tidal` in `PixelTerrain.Build` is waar op een kaart met `ad_wetstone`. `ad_wetstone` krijgt een vloertegel uit zestien, in vier standen van schaduw; `ad_seawall` toont bovenkant of voorkant. De zee (`ce_sea`) blijft de grond van de kust; ligt er vloer boven een zeetegel, dan komt de rand van de kade erop te liggen, ligt er muur boven, dan schuim. Alles staat in `tidal.bytes` en komt uit `make_tidal.py`.

Nog niet goed: een kleine stap. De steen is warm grijs geworden en lijkt op die van de ruïnes. Grote vlakken zijn eentonig. Links, rechts en onder het water is de rand een rechte lijn. Niets beweegt.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase50-preview-07b752cd), versie 0.46.0-phase50. ZIP `BlueMapUnityPreview-phase-50-07b752cd-Windows-x64.zip`: 78,664,988 bytes, SHA256 `d8e9bc479e89b52f7d5945e7a62fac5b49490b3e83c7b940f66b0bae77c55611`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.47: de kamers in de nieuwe look

Weer hele tegels met rechte randen. `indoor` in `PixelTerrain.Build` is waar op een kaart met `wood_wall` (herberg, winkel, smederij, bibliotheek, huis, vissershut, werkplaats aan de kust); `study` op een kaart met `meer_bibvloer` (de bibliotheek). `wood_floor`, `meer_bibvloer`, `crate`, `counter`, `bed` en `mat` krijgen een vloertegel uit zestien, in vier standen van schaduw: parket in de bibliotheek, anders de planken van de arenahal; krat, toonbank, bed en mat liggen daar als detail op. `wood_wall` toont bovenkant of voorkant, `shelf` is een boekenkast, `meer_tapijt` het groene kleed (drie kolommen bij drie rijen), `carpet` de loper van de tempel. Alles staat in `indoor.bytes`, 24 losse tekeningen in `loose-indoor.bytes`; alles komt uit `make_indoor.py`.

Nog niet goed: tafels en toonbanken hebben bijna de kleur van de vloer. De kamers met planken lijken op elkaar. De boekenkasten tegen de zijmuur zijn niet gedraaid. De drie gasten aan de avondtafel (`supper_actor.gd`) zijn oud. De controle telt de bibliotheek en de herberg; de andere kamers zijn op getekende kaarten bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase51-preview-ec925c06), versie 0.47.0-phase51. ZIP `BlueMapUnityPreview-phase-51-ec925c06-Windows-x64.zip`: 78,697,404 bytes, SHA256 `fcc9d023b6ae4ba58815a0cd7ac28cab40f3951ed83f557979f73bbd5d198347`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.48: het dauwbos, de misttuin, de wachthof en het meer in de nieuwe look

De grond van deze kaarten was al nieuw. In `PixelTerrain.Rank` telt `meer_sand` nu als zand (dat van de kust) en tellen `meer_reeds`, `meer_paal` en `meer_lelie` als water. Het riet (dat van het moeras) en de meerpaal zijn staande tekeningen, de waterlelie ligt als detail op het water. Paal en lelie staan in `lake.bytes`, 23 losse tekeningen in `loose-dew.bytes`; alles komt uit `make_dew.py`.

Nog niet goed: het zand is geler dan het oude meerzand. Veel struiken lijken op elkaar. De runenstenen zijn blauwgroen in plaats van bijna zwart. De visser, de gast en de bewoners (`supper_actor.gd`, `memory_actor.gd`) zijn oud. De controle telt het meer; de andere drie kaarten zijn niet opnieuw in de build bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase52-preview-0089dc42), versie 0.48.0-phase52. ZIP `BlueMapUnityPreview-phase-52-0089dc42-Windows-x64.zip`: 78,727,116 bytes, SHA256 `e3b3446c52a810a413b680d27fa1b785219527d0f1585e33476d3ce4874b7a9e`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.49: oude resten in de nieuwe look

41 losse tekeningen in `loose-rest.bytes`, uit `make_rest.py`. 16 daarvan zijn staande figuren (`memory_actor.gd`, `supper_actor.gd`, `coast_resident.gd`): de dorpeling uit `make_people.py` met wat hij vasthoudt. Zo een figuur is hoger dan twee keer het origineel. `SetPixelLook` in `RouteSourcePresentation.cs` staat daarom een grotere tekening toe; het draaipunt in de index zegt waar de hoek van het origineel ligt (8 naar rechts, 28 omlaag). De andere 25 zijn precies twee keer zo groot: de werkplekken van het huis, de roosters en wielen van de opening, de boomgaardbomen, de margrieten, het hek, de vlag bij het oefenterrein, het kleed van de vissersmaaltijd en de waarschuwingsring van de koning.

Nog niet goed: de figuren staan stil en kijken naar voren; wat ze vasthouden zweeft naast de hand. Nog oud: het publiek en het scorebord van de arena, het gebouw bij het meer en grote tekeningen op de grond (zonnebron, stoompiek, tenten, iglo, waterwerken, hekken aan de kust). De controle telt de werkplekken in het dorp; de figuren zijn niet op hun plek in de build bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase53-preview-c54201fc), versie 0.49.0-phase53. ZIP `BlueMapUnityPreview-phase-53-c54201fc-Windows-x64.zip`: 78,790,572 bytes, SHA256 `fb8257234af7b8e1cb44173283058048ab8900df4280cfc89e21f02689bf164c`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.50: de laatste oude resten in de nieuwe look

16 losse tekeningen in `loose-last.bytes` (4096 x 2640), uit `make_last.py`. Het publiek van de arena (`arena_crowd.gd`) is een tekening van 141 dorpelingen uit `make_people.py`, elk op de plek van een oude toeschouwer, de onderste rijen van achteren. Vijftien andere zijn niet opnieuw getekend: `restyle` verdubbelt het origineel met de Scale2x-regel en kiest voor elke kleur de dichtstbijzijnde van het palet; paars wordt het blauw van dezelfde lichtheid.

Nog niet goed: het publiek staat stil en heeft twaalf soorten figuren. De omgekleurde tekeningen hebben de oude vorm; de iglo is grijs. Nog oud zijn alleen grondtekeningen: de muren van de zonnekloof, de terrassen van de dampkroon en dunne lijnen op water en kust. De controle telt het publiek in de arena; de rest is op het tekenblad bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase54-preview-345296eb), versie 0.50.0-phase54. ZIP `BlueMapUnityPreview-phase-54-345296eb-Windows-x64.zip`: 78,994,870 bytes, SHA256 `48c6658e5e046615f625166d1b4dcc08ebdfc6b9253e40d669793046287e9127`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.51: de Dampkroon en de Zonnekloof zonder hun grote oude tekening

Over de nieuwe grond van `steampeak` en `sunwell` lag een groot oud plaatje (`mountain_scenery.gd`, `regional_adventures.gd`), want een oud grondplaatje wordt boven de nieuwe tegels getekend. `SetPixelLook` staat nu ook een kleinere tekening toe; het draaipunt zegt waar de hoek van het origineel ligt. Het plaatje van de Dampkroon is vervangen door een leeg plaatje van 2 bij 2, die van de Zonnekloof door de zonneschermen met hun schaduw, uitgesneden en omgekleurd (`loose-peak.bytes`). In `PixelTerrain.Build` krijgt `cave_wall` op een sneeuwkaart een rotswand als de tegel erboven of twee erboven geen rots is, en `path` trappen als links en rechts rots ligt (`peak.bytes`). Alles komt uit `make_peak.py`.

Nog niet goed: de wand lijkt op een gemetselde muur en is grijsbruin in plaats van blauwgrijs. Aan de zijkanten van een terras staat geen wand. De controle telt wand en trappen op de Dampkroon; de Zonnekloof is op een getekende kaart bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase55-preview-23c08e76), versie 0.51.0-phase55. ZIP `BlueMapUnityPreview-phase-55-23c08e76-Windows-x64.zip`: 79,004,788 bytes, SHA256 `09960d0f7c29b0e75d117b19972d8bf3cbbd836b276bc3a2c8b425e84bf887cd`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.52: de held draagt wat de speler aantrekt

In de nieuwe look liep altijd dezelfde held rond. `make_wardrobe.py` tekent hem nu in 82 vormen (hoed: geen, breed, muts, punt, band; haar: kort of lang; tuniek of jurk; rug: niets, mantel, rugzak of sjaal; en twee keer het eigen reispak). Een vel in `Resources/BlueMapHeroLooks` heeft geen kleuren: rood zegt welk materiaal een pixel is, groen hoe licht. `RouteAvatarAppearance.Wears` leest kleding, kapsel en uitrusting zoals `Compose` dat doet; `HeroWardrobe` kiest het vel en schildert het, met voor tuniek, broek, haar, mantel, sjaal en hoed per lichtheid de dichtstbijzijnde kleur van het palet. Het schilderen gebeurt alleen als de kleding verandert. `PlayerWorld.ShowPixelHero` gebruikt de garderobe in het spel en de vaste vellen daarbuiten.

Nog niet goed: maar twee kapsels; rok, korte broek, schoenen, handschoenen en ogen zijn niet te zien; paars en roze worden grijsblauw en beige; het voorbeeld in het menu toont de oude tekening. De controle kleedt de held één keer om; de andere combinaties zijn als tekening bekeken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase56-preview-81d28750), versie 0.52.0-phase56. ZIP `BlueMapUnityPreview-phase-56-81d28750-Windows-x64.zip`: 82,771,054 bytes, SHA256 `4d8777e84203d90f50ef0597802e53f71fdad34e98f0ff75af80cd8db948929a`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.53: zwaard en boog in de nieuwe look

Boven de nieuwe held stond bij een slag of schot nog de opname van de lijntekening van het origineel (`generated:sword`, `generated:bow`), gedraaid naar de mikrichting. `make_hand.py` tekent de vier zwaarden met hun zwaai (en een tweede rij met de bredere zwaai van de combo) en de boog met drie standen van de pees, elk in 24 richtingen. `PlayerCombatPresentation` rekent de hoek uit zoals het origineel (`_draw_sword`, `_draw_bow`) en kiest het plaatje van die richting; er wordt niets gedraaid. Mikt de held van de kijker af, dan staat het plaatje achter hem. Met de schakelaar uit, of bij een onbekend wapen, blijft de oude tekening.

Nog niet goed: het zwaard draait om het midden van de held en zit niet in de hand; stapjes van 15 graden; de lijnen van de technieken zijn oud; gereedschap en drankje zijn in Unity niet te zien. De controle toont de boog, de combo en een zwaai één keer.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase57-preview-64f83fbc), versie 0.53.0-phase57. ZIP `BlueMapUnityPreview-phase-57-64f83fbc-Windows-x64.zip`: 82,947,580 bytes, SHA256 `538f2d21868f6641dcc1512197ac9d76a28d698391a6b583aa62d550242b615c`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.54: het zwaard in de hand

Het nieuwe zwaard draaide om het midden van de held. `make_hand.py` tekent nu een vuist om het gevest, 8 pixels van het midden van het plaatje. `PlayerWorld.ShowPixelHero` rekent per beeld van de slag uit waar de hand van de geheven arm staat (dezelfde formule als `make_hero.py`), en `PlayerCombatPresentation` legt de vuist daar, op hele pixels. Waar de slag raakt is niet veranderd.

Nog niet goed: de arm wijst niet naar de mikrichting; de zwaai is iets verschoven ten opzichte van het raakvlak; de boog zweeft nog; de controle meet één zwaai van voren.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase58-preview-785b4380), versie 0.54.0-phase58. ZIP `BlueMapUnityPreview-phase-58-785b4380-Windows-x64.zip`: 82,960,292 bytes, SHA256 `eccb38a4732bd91dba4ee6f532ba146595cc9609f06e6772830b338c5327e5b8`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.55: de arm mikt mee

De arm van de held ging bij een slag alleen omhoog. `make_hand.py` tekent de arm nu in de plaatjes van zwaard en boog, vanaf de schouder (het midden van het plaatje) tot de vuist, in alle 24 richtingen. `make_wardrobe.py` tekent in de beelden van de handeling op die plek alleen een mouw (ook in `hero.bytes`). `PlayerWorld.ShowPixelHero` geeft de schouder door en `PlayerCombatPresentation` legt het midden van het plaatje erop. De held neemt die houding nu ook aan bij een schot. Van voren of van achteren gezien wordt hij gespiegeld als de speler naar links mikt.

Nog niet goed: de arm heeft geen elleboog en is altijd bloot; één arm aan de boog; de held verspringt bij het spiegelen; de zwaai is iets verschoven ten opzichte van het raakvlak.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase59-preview-ebedc117), versie 0.55.0-phase59. ZIP `BlueMapUnityPreview-phase-59-ebedc117-Windows-x64.zip`: 82,848,306 bytes, SHA256 `da024d2c23bed920cd828560165fea390fd1ed638f381f25206d87340d60abe2`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.56: de effecten in de nieuwe look

Waarschuwingen van vijanden, ringen, banen, de lijnen van de technieken en de sporen van pijlen waren gladde lijnen (`LineRenderer`). `PixelLines` schildert ze nu op het pixelraster (64 pixels per tegel) in de dichtstbijzijnde kleur van het palet; een lijn die minder dan half dekkend is wordt een dambord. Er is een plaatje op de grond en een bovenop alles. `EncounterPresentation.Line` en `PlayerCombatPresentation.Line` geven hun lijnen daaraan door zolang de nieuwe look aan staat. In `FeelRouteController.FxRect` vallen vonken en schokgolven op het raster, met een hele maat en een paletkleur.

Nog niet goed: de lijnen zijn niet opnieuw ontworpen; lijnen boven de grond liggen over alles heen; de projectielen zelf zijn nog oud. De controle telt alleen de lijnen van een techniek van de held.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase60-preview-891994fc), versie 0.56.0-phase60. ZIP `BlueMapUnityPreview-phase-60-891994fc-Windows-x64.zip`: 82,852,667 bytes, SHA256 `4ff3428909dcc9efdba7e3a85d225a428e2f334bd80c77928b1fe42bbe1c0412`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.57: de projectielen in de nieuwe look

Pijlen, stenen, slijmballen, bollen, scherven en doorns waren de kleine tekeningen van het origineel, gedraaid naar hun vlucht. `make_shots.py` tekent ze nieuw in `shots.bytes` (vakjes van 64 pixels): de pijl van de held, de pijl van een vijand, de scherf en de doorn in 24 richtingen, de steen in 8 standen, de slijmbal en de bol in 4 beelden. `EncounterPresentation.PixelShot` kiest het beeld bij de richting of de leeftijd; `Shot` legt het op hele pixels, zonder draaien. Een projectiel dat vervaagt dooft.

Nog niet goed: bol en scherf zijn blauw in plaats van paars (het palet heeft geen paars); de slijmbal valt op gras weinig op; de controle toont van elke soort één stilstaand projectiel.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase61-preview-47919b0d), versie 0.57.0-phase61. ZIP `BlueMapUnityPreview-phase-61-47919b0d-Windows-x64.zip`: 82,891,487 bytes, SHA256 `a61f0ff67d542191a2c7d804880fd6cc28513b6032cc16162c20f7b9aa486786`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.58: meer kapsels en kleding

De held van de nieuwe look werd uit een van 82 hele vellen gekozen, met twee kapsels. `make_looks.py` tekent nu lagen in `Resources/BlueMapHeroLooks`: 17 lijven zonder haar (broek, jurk, rok of korte broek, maal niets, mantel, rugzak of sjaal op de rug, plus het eigen reispak), 12 lagen haar en 4 hoeden. Een laag bevat alleen de pixels die verschillen van de kale held. `HeroWardrobe.Show` legt het haar over het lijf en de hoed over het haar, laat het haar boven de rand van een hoed weg en schildert het geheel. `index.json` zegt welke van de dertien vormen elk van de 90 kapsels toont.

Nog niet goed: veel kapsels delen een vorm; lang haar ligt altijd over mantel en rugzak; bovenkleding heeft een vorm; schoenen, handschoenen en ogen ontbreken.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase62-preview-dc6902ae), versie 0.58.0-phase62. ZIP `BlueMapUnityPreview-phase-62-dc6902ae-Windows-x64.zip`: 80,080,239 bytes, SHA256 `0d0334fc7d225a42ee2cb7e12654094871db5c30407f095c36a710f0763ec397`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.59: de iconen van voorwerpen

De iconen waren de 16 pixels grote tekeningen van het origineel. `make_icons.py` neemt ze over in `icons.bytes`: elke kleur wordt de dichtstbijzijnde van het palet en het icoon wordt met de regel van Scale2x vergroot naar 32 pixels (de boomgaard-iconen, die al 32 pixels waren, krijgen alleen de paletkleuren). De bibliotheek heeft een rij per blad (`icon:<blad>`). `PixelIcons.Draw` tekent een icoon in een menu een heel aantal keren vergroot in het midden van de plek van het oude; `InventoryPanel` en `ProgressionPanel` gebruiken het zolang de nieuwe look aan staat, en `RouteSourcePresentation.PickupLook` toont het bij een voorwerp op de grond.

Nog niet goed: het zijn de oude tekeningen in een nieuw jasje; het palet heeft geen fel rood of paars; in de tas staat een icoon kleiner in zijn vakje; op de grond zijn de pixels dubbel zo groot als die van de wereld.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase63-preview-112dccf0), versie 0.59.0-phase63. ZIP `BlueMapUnityPreview-phase-63-112dccf0-Windows-x64.zip`: 80,135,935 bytes, SHA256 `204dc378f29ae835313372dbdb5e3ef7c4467c96d7d8cc15b8071cd3720ad344`. De echte Windows-speler slaagt voor 817 controles en alle 837 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.60: stijl 2 begint, met de held

Stijl 2 is de nieuwe standaard voor de hele game (zie `BOUWPLAN-V2.md` naast de repo). `PixelPicture` maakt het beeld ongeveer 640 bij 360 getekende pixels, 32 per tegel: de schaal is de schermhoogte gedeeld door 360, afgerond. De held komt uit een 3D-model in Blender (`build_wardrobe.py`): elk deel krijgt een materiaalnummer en een van vijf tinten met licht van linksboven, `to_wardrobe.py` maakt daar harde pixels van met naden en een omlijning, en `make_wardrobe2.py` schrijft de 33 bladen van `BlueMapHeroLooks` (17 lichamen, 12 kapsels, 4 hoeden; 64 bij 96 pixels per beeld, 32 per tegel). `HeroWardrobe` leest de pixels per tegel, het voetpunt en de schouders uit de index; `PlayerWorld` zet daarmee het zwaard of de boog in de hand.

Nog niet goed: alleen de held is in stijl 2; de rest van de nieuwe look is twee keer zo fijn getekend en staat nu op het grovere raster; het zwaard en de boog zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase64-preview-da36c9b9), versie 0.60.0-phase64. ZIP `BlueMapUnityPreview-phase-64-da36c9b9-Windows-x64.zip`: 79,709,471 bytes, SHA256 `8f103ff199d9fc5a6731a9e06764e8f7ea4f94f4af6b26d1b505ff4ede8990d3`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.61: het dorp in stijl 2

Het dorp is opnieuw getekend in stijl 2, met Python-code in `pixel-art/style2` naast de repo: `style2.py` geeft 26 materialen met elk vijf tinten en licht van linksboven, `ground/make_ground.py` maakt gras, pad, water, bloemen en plukjes, `objects/make_objects2.py` de bomen, struiken, stenen, hekken, put, kisten, bruggen, daken, muren, ramen en deuren, `landmarks/` de gebouwen langs het plein en `smallloose/` de lantaarn, het bord, de fontein en de bewaarsteen. Alles is getekend op 32 pixels per tegel en wordt door `apply_village.py` twee keer zo groot op de plaats van de oude tekening gezet, zodat namen, maten en de index gelijk blijven. `PixelTerrain` beslist de randen tussen grondsoorten nu per getekende pixel (blokjes van 2 bij 2) in de kleuren van stijl 2.

Nog niet goed: de dorpelingen, dieren, schietschijven, bijenkorf, vaten, grondstoffen en de waterval zijn nog oud; gras, pad, water en bomen zijn ook in andere gebieden nieuw, naast tekeningen in de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase65-preview-0bca8203), versie 0.61.0-phase65. ZIP `BlueMapUnityPreview-phase-65-0bca8203-Windows-x64.zip`: 79,647,380 bytes, SHA256 `6a56b72b33c1a1c78675e97b4912aac7eed9a92e5854cc87a05d71596f6abc64`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.62: de bewoners in stijl 2

Alle 35 bewoners zijn gebouwd met het 3D-model van de held: `pixel-art/style2/people/build_people.py` (naast de repo) draait `build_wardrobe.py` met 4 beelden staan en 8 lopen en voegt baarden, een kap, een schort, een veer en dingen in de hand toe (staf, speer, lantaarn, boek, schep; ze volgen de hand maar blijven rechtop). Elk deel wordt een laag met materiaal en tint; `make_people2.py` legt per bewoner lichaam, haar, baard, schort, hoed of kap, veer en ding op elkaar (een hoed die het hoofd bedekt verbergt het haar boven de rand) en kleurt ze met vijf tinten per materiaal, naar het uiterlijk van de bewoner in het origineel. `people.bytes` houdt zijn indeling (64 bij 96 per beeld), nu op 32 pixels per tegel zoals de held; `FigureOutline` geeft het blad geen extra omlijning.

Nog niet goed: dieren, vijanden en het arena-publiek zijn nog oud.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase66-preview-e35bdfed), versie 0.62.0-phase66. ZIP `BlueMapUnityPreview-phase-66-e35bdfed-Windows-x64.zip`: 79,511,844 bytes, SHA256 `51ce727c7eec4e6d603755ec533062f4d4dffd5419d077603d5d7694773bd270`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.63: dieren en vijanden in stijl 2

Alle 35 wezens zijn gemaakt met de Blender-bouwdoos `pixel-art/style2/creatures/ckit.py` (naast de repo): elk wezen heeft een eigen script `c_<naam>.py` dat het model uit bollen, cilinders, kegels en vlakken bouwt en per beeld poseert; een render bewaart materiaal en tint, `ctopix.py` maakt er harde pixels van met naden, omlijning en ogen en kleurt met vijf tinten per materiaal, naar de kleuren van de originele tekeningen. Elk wezen is gemaakt op zijn originele celmaat (32, 48, 64 of 96 pixels) en `apply_foes.py` zet het twee keer zo groot op de plaats van de oude tekening in `foes.bytes`, zodat namen, maten, beeldnummers en de index gelijk blijven.

Nog niet goed: de gebieden zelf zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase67-preview-c260bf45), versie 0.63.0-phase67. ZIP `BlueMapUnityPreview-phase-67-c260bf45-Windows-x64.zip`: 79,493,275 bytes, SHA256 `1d250f0539c3a0950be0c99ce44f73f148d69e1db1d0bbed10d755f13e1439af`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.64: het bos in stijl 2

Alle 27 losse tekeningen van het bos en de bosrand (planten, struiken, bessen, paddenstoelen, takken, stenen, erts, stronk, kist, poorten, schietschijf, vlag, sporen, waterval) en de ruïnemuur, ruïnetrap en grotingang zijn opnieuw getekend met de stijl-2-bouwdoos `pixel-art/style2/style2.py` en, voor ronde dingen, de Blender-bouwdoos `creatures/ckit.py` (naast de repo; scripts in `pixel-art/style2/forest/`). Elke tekening heeft precies de maat van de oude opname; `apply_forest.py` zet ze twee keer zo groot op hun plaats in `loose-forest.bytes` en `objects.png`, zodat namen, maten en de index gelijk blijven. `area_preview.py` tekent een heel gebied zoals de game het neerlegt.

Nog niet goed: de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase68-preview-c4f6f776), versie 0.64.0-phase68. ZIP `BlueMapUnityPreview-phase-68-c4f6f776-Windows-x64.zip`: 79,476,264 bytes, SHA256 `a6d440e0e66cdb42afc2578d6a646d0cd1d134a4a5ccbd9d6edfec2aee64b9b7`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.65: de kust in stijl 2

De vijf kustgronden (zee, ondiep water, strand, duin, klif) en de vlonder zijn opnieuw getekend als naadloze tegels van 128 bij 128 op 1x, en alle 47 losse tekeningen van de kustkaarten (vuurtorens, havenhuis, netschuur, steigers met bootjes, getijdenposten, planten, drijfhout, schelpen, borden) met de stijl-2-bouwdoos (scripts in `pixel-art/style2/coast/`, naast de repo). `apply_coast.py` zet ze twee keer zo groot in `coast.bytes` en `loose-coast.bytes` en zet de randkleuren van de kust in `PixelTerrain.cs`: de klif heeft een eigen rand (CliffDark, CliffLit), het strand een eigen schaduw, en de naad tussen diepe en ondiepe zee is een zachte stap. `area_preview.py` tekent nu ook de kustkaarten.

Nog niet goed: de strooitekentjes van de kustkaarten (golfboogjes, grasspikkels, sporen) zijn nog origineel; de andere gebieden volgen.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase69-preview-8b1ac5d9), versie 0.65.0-phase69. ZIP `BlueMapUnityPreview-phase-69-8b1ac5d9-Windows-x64.zip`: 79,388,764 bytes, SHA256 `e3b1a11999b9c766248ef9116f6dea0771839db374bea46f63dc50b979a078b7`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.66: de grot in stijl 2

De grotvloer en de rots (naadloze tegels van 128 bij 128 op 1x), de kristallen en stalagmieten en alle 15 losse tekeningen van de grot en de prismamijn (lichtstraalpuzzel, kristalsokkels, echokristallen, kist, fakkel, erts) zijn opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/cave/`, naast de repo). `apply_cave.py` zet ze twee keer zo groot in `cave.bytes` en `loose-cave.bytes` en zet de randkleuren van de rots (RockDark, RockDeep, RockMid) in `PixelTerrain.cs`. `area_preview.py` tekent nu ook de grot en de prismamijn.

Nog niet goed: de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase70-preview-9e21026e), versie 0.66.0-phase70. ZIP `BlueMapUnityPreview-phase-70-9e21026e-Windows-x64.zip`: 79,361,982 bytes, SHA256 `79de8527996feebdb9edc59d3143b9ad756d07d2805a984feeaee1d75d7b21c2`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.67: de sneeuw in stijl 2

De sneeuw en het ijs (naadloze tegels van 128 bij 128 op 1x), de sneeuwsprieten, de dennen, de besneeuwde struiken en keien, de rotswanden en trappen van de stoompiek en alle 33 losse tekeningen van het ijsdal, de bergpas en de stoompiek zijn opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/snow/`, naast de repo). `apply_snow.py` zet ze twee keer zo groot in `snow.bytes`, `peak.bytes` en `loose-snow.bytes` en zet de randkleuren van sneeuw en ijs (SnowShade, SnowEdge, IceShade, IceDeep) in `PixelTerrain.cs`. `area_preview.py` tekent nu ook de sneeuwkaarten met hun terraswanden.

Nog niet goed: de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase71-preview-25db47bf), versie 0.67.0-phase71. ZIP `BlueMapUnityPreview-phase-71-25db47bf-Windows-x64.zip`: 79,331,608 bytes, SHA256 `61a4aea29e2f5293566fe51e4f98d33799e32097ce7decf72c1befe5a72c64a0`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.68: de woestijn in stijl 2

Het woestijnzand en de zandsteen (naadloze tegels van 128 bij 128 op 1x, in de kleuren van de Godot-tegels), de sprieten, de cactussen en alle 9 losse tekeningen van de Dorstvallei en de Zonnebron zijn opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/desert/`, naast de repo). `apply_desert.py` zet ze twee keer zo groot in `desert.bytes` en `loose-desert.bytes` en geeft in `PixelTerrain.cs` de zandsteen eigen randkleuren (SandstoneDark, SandstoneLit, SandstoneDeep, SandstoneMid) en het woestijnzand een eigen schaduw (DesertShade, DesertShadeMid).

Nog niet goed: de grote overkappingen van de Zonnebron en de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase72-preview-e8de96d3), versie 0.68.0-phase72. ZIP `BlueMapUnityPreview-phase-72-e8de96d3-Windows-x64.zip`: 79,299,670 bytes, SHA256 `88b0c0851630765ed77ee1fd97373c6abc0da8b2211891edb6df5d76d77697ca`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.69: het moeras in stijl 2

Het moeraswater en de modder (naadloze tegels van 128 bij 128 op 1x, in de kleuren van de Godot-tegels), de sprieten, het riet, de treurwilgen en alle 12 losse tekeningen van het Kruipmoeras zijn opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/marsh/`, naast de repo). `apply_marsh.py` zet ze twee keer zo groot in `marsh.bytes` en `loose-marsh.bytes`, geeft in `PixelTerrain.cs` de oever, het eendenkroos en de modder eigen kleuren (BogLeaf, BogMoss, BogBank, BogBankDeep, MudShade) en zet een kei, kist, put of dode boom zonder gras ernaast op de grond eromheen.

Nog niet goed: het moerasgras gebruikt nog het dorpsgras; de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase73-preview-3e106d3d), versie 0.69.0-phase73. ZIP `BlueMapUnityPreview-phase-73-3e106d3d-Windows-x64.zip`: 79,242,301 bytes, SHA256 `8b9b1466389a6bc235738e3124e858f60f5f518f60d8c40690f6fed141b2b595`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.70: de kluis en de ruïnes in stijl 2

De vloer (vier naadloze tegels van 128 bij 128 op 1x: zonder schaduw, met de schaduw van de muur erboven, ernaast en allebei, in de kleuren van de Godot-tegels), de muur van boven en van voren, de scheuren, de zuilen en alle 9 losse tekeningen van De Vergeten Ruïne en de kluis onder het moeras zijn opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/vault/`, naast de repo). `apply_vault.py` zet ze twee keer zo groot in `vault.bytes` en `loose-vault.bytes`.

Nog niet goed: de andere gebieden zijn nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase74-preview-47ee80a9), versie 0.70.0-phase74. ZIP `BlueMapUnityPreview-phase-74-47ee80a9-Windows-x64.zip`: 79,203,602 bytes, SHA256 `ae6cd79d04e598c82478b64440e6fc406e3e4eb004fd983689c98afff65e224f`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.71: de rest van de wereld in stijl 2

In één grote stap, door een zwerm tekenaars tegelijk (per groep tekenen, laten keuren en verbeteren), zijn alle overige gebieden (tempel, arena, dieptes, getijdenholte, kamers en huizen, meer), alle overige losse tekeningen, de projectielen, de zwaarden en de boog in de hand en alle iconen van voorwerpen opnieuw getekend met de stijl-2-bouwdoos (scripts in `pixel-art/style2/<gebied>/`, naast de repo). `apply_all.py` zet ze twee keer zo groot in de bestaande bladen; ids, maten en ankerpunten blijven gelijk.

Nog niet goed: de UI is nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase75-preview-4eb51324), versie 0.71.0-phase75. ZIP `BlueMapUnityPreview-phase-75-4eb51324-Windows-x64.zip`: 78,725,492 bytes, SHA256 `a5d0c2ef2dd431fc08c81064d61ccba521a613d38a267dc3c740d6a864414511`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.72: stijl 2 is de game

De nieuwe pixel-art look is geen schakelaar meer. `GameSettings.PixelArt` is altijd waar, `pixel_art` is geen instelling meer (wordt niet gelezen of geschreven; opgeslagen instellingen van spelers blijven onaangeroerd) en de rij Nieuwe look is uit het instellingenscherm (13 rijen). De controle in de game kijkt nu of het pixelbeeld er meteen is zodra de stijl aan staat.

Nog niet goed: de UI is nog de oude look.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase76-preview-9f76a6ae), versie 0.72.0-phase76. ZIP `BlueMapUnityPreview-phase-76-9f76a6ae-Windows-x64.zip`: 78,725,871 bytes, SHA256 `545758fb19d6bc28511f2c83d757d3e220d2e7083f5fc5bcc0401aa8c9782cf8`. De echte Windows-speler slaagt voor 817 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.73: de UI in stijl 2

De hele UI is opnieuw getekend in variant B, hout en perkament: vensters, knoppen, tabs, vakjes, balken, de HUD, dialogen, menu en kaart, met een eigen pixellettertype (`PixelUi`, `PixelText`, `UiTones` in BlueMapCompletion/Runtime/Style; 11 nieuwe ui-vellen). Alles staat op het pixelraster van de wereld; de controles in de game kijken naar het raster, de lettertekens en of er geen standaard-Unity-knoppen meer getekend worden.

Nog niet goed: op 960x540 kunnen een paar labels krap zijn.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase77-preview-d942bde8), versie 0.73.0-phase77. ZIP `BlueMapUnityPreview-phase-77-d942bde8-Windows-x64.zip`: 78,841,144 bytes, SHA256 `cd9a0acb10d6799d7f8866ea47d799a4069ea65a8c89726db76f73bfd4684fb5`. De echte Windows-speler slaagt voor 842 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.74: sneller en met laadschermen

Opstarten, Nieuw spel, Doorgaan en reizen lopen nu via een gefaseerde lader met een laadscherm in stijl 2 en een voortgangsbalk (`LoadingScreen`, `LoadingContract`). Tekeningen worden bij het opstarten klaargezet, kaartdata wordt in een cache bewaard en buren worden vooraf voorbereid, grote gebieden worden in stukjes opgebouwd, opslaan gebeurt op de achtergrond, en de wereldkaart en HUD rekenen niet meer elk beeld alles opnieuw uit. Een nieuwe meting (`--probe-perf`) legt de tijden vast.

Nog niet goed: heel grote gebieden kunnen bij binnenkomst nog één korte hapering geven.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase78-preview-13f731ca), versie 0.74.0-phase78. ZIP `BlueMapUnityPreview-phase-78-13f731ca-Windows-x64.zip`: 78,912,842 bytes, SHA256 `76b122b7d6217153080c3941acaf214cfd3bb3a63e6293116d27a6e1c36357c9`. De echte Windows-speler slaagt voor 842 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Versie 0.75: alles in stijl 2

De laatste stap van het bouwplan: de laatste originele tekeningen (dorpsgrond en water, huizen en kamers met meubels, tuin en gewassen, erf met paden en hekken, bewoners met gereedschap, avondeten, kust en waterval) zijn opnieuw getekend in stijl 2. De warme look en de figuuromlijning staan altijd aan; alleen hun schakelaars zijn weg. Ook de automatische tests draaien nu in stijl 2, en de 49 bladen die dubbel groot waren opgeslagen staan nu op hun echte formaat.

Nog niet goed: reizen duurt nog ongeveer een halve seconde, en sommige gebieden geven bij binnenkomst nog één korte hapering.

[Windows-download](https://github.com/sjorswakka-sketch/bluemap/releases/tag/unity-phase79-preview-992125a7), versie 0.75.0-phase79. ZIP `BlueMapUnityPreview-phase-79-992125a7-Windows-x64.zip`: 78,911,323 bytes, SHA256 `2d149d7f3aa9b7ab53a9f7b205252fb239c787231fdc0eed1138c900e77381e8`. De echte Windows-speler slaagt voor 842 controles en alle 839 Python-tests zijn groen. Hoe de nieuwe look er op volledig scherm en in beweging uitziet heeft nog geen mens beoordeeld.

## Terug naar Godot blijft mogelijk

- De tag `godot-baseline-0.34.0` wijst naar de laatste Godot-commit `a8a988be27835dec979d2523a3a85a34385eac54`.
- Het [herstelpunt](https://github.com/sjorswakka-sketch/bluemap/releases/tag/godot-baseline-0.34.0) bevat de speelbare Godot-game, de bron en de volledige Git-geschiedenis; zie de [herstelinstructies](../RECOVERY.md).
- Je Unity-voortgang kan terug naar Godot met **Kopie voor Godot** in het profielscherm ([fase 22](../phase-22/README.md)).
- De hoofdbranch terugzetten kan met één nieuwe commit of door de branch weer naar de tag te laten wijzen; dat is een bewuste handeling en gebeurt niet vanzelf.

## Eerlijk over wat "hoofdversie" nu betekent

Unity is de versie waarop verder wordt gebouwd. De Unity-game is nog niet in alles gelijk aan de Godot-game: het kaartbeeld in de epiloog, de waterval en de oefenpoppen in Rafs werkplaats ontbreken nog, en fases 20 en 21 zijn zonder Godot-opname overgezet. De volledige lijst staat bij [fase 22](../phase-22/README.md). GitHub bouwt de Unity-speler niet zelf: de Windows-versie wordt lokaal gebouwd en getest, en GitHub controleert bron en download. Een fysieke controller is niet handmatig getest. Wie de complete oorspronkelijke game wil spelen, gebruikt tot die punten zijn afgewerkt de Godot-download.

De standaardbranch van de repository op GitHub is niet gewijzigd; beide branches wijzen na deze fase naar dezelfde commit. De branch `main` is niet aangeraakt.
