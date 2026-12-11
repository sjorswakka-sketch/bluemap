# BlueMap Quest launcher voor Mac

Eén klein programma dat de nieuwste Mac-versie van de game ophaalt, controleert en start. Daarna werkt het zichzelf en de game vanzelf bij. In het venster staan ook de laatste updates en waar nu aan gewerkt wordt. Het ziet er hetzelfde uit als de launcher voor Windows.

**[Download BlueMapLauncher-Mac.zip](https://github.com/sjorswakka-sketch/bluemap/releases/latest/download/BlueMapLauncher-Mac.zip)**

Voor Apple Silicon (M1 en nieuwer) en Intel, macOS 12 of nieuwer. **Nieuw: de Mac-versie is nog niet getest op een echte Mac.** Werkt iets niet, meld het dan via [Issues](https://github.com/sjorswakka-sketch/bluemap/issues), met je macOS-versie en welk soort Mac je hebt.

Speel je op Windows? Kijk dan bij [de launcher voor Windows](../launcher/LEESMIJ.md).

## Zo werkt het

1. Download `BlueMapLauncher-Mac.zip`. Meestal pakt de Mac hem vanzelf uit; anders dubbelklik je erop in Downloads.
2. Sleep `BlueMapLauncher.app` naar de map **Apps** (op oudere macOS heet die **Programma's**). Alleen daar kan de launcher zichzelf bijwerken.
3. Open hem de eerste keer met **rechtsklik > Open** en klik nog eens op **Open**. De launcher is niet bij Apple geregistreerd, daarom vraagt de Mac dit één keer.
   Op macOS 15 en nieuwer gaat dat anders: open hem gewoon, klik bij de melding op **Gereed**, ga naar **Systeeminstellingen > Privacy en beveiliging**, scroll naar beneden en klik bij BlueMapLauncher op **Open toch**.
4. De eerste keer vraagt de launcher waar de game moet staan. Kies het liefst **Hier installeren**. Met **Andere map…** kies je een andere schijf of map; de game krijgt daar een eigen map `BlueMapQuest`. Kies liever niet Documenten, Bureaublad, Downloads of iCloud Drive: daar vraagt de Mac na elke update opnieuw om toestemming. Wil je een andere plek, neem dan `/Users/Shared` of een eigen map in je thuismap.
5. De launcher haalt de game op: een download van ongeveer 90 MB, uitgepakt ongeveer 650 MB. Omdat de vorige versie bewaard blijft, heb je ongeveer 1,5 GB vrije ruimte nodig. Klik daarna op **Spelen**.

De game zelf hoef je niet apart toe te staan: wat de launcher downloadt, start meteen.

Zegt de Mac dat de app "beschadigd" is? Dat kan bij een app die niet bij Apple is geregistreerd. Open dan Terminal en typ: `xattr -dr com.apple.quarantine /Applications/BlueMapLauncher.app` Daarna opent hij gewoon.

## Waar staat alles?

- **De game:** standaard in `~/Library/Application Support/BlueMapQuest` (of in de map die je zelf koos). Daarin staat per versie een `BlueMapQuest.app`.
- **Je opslag:** los van de game in `~/Library/Application Support/BlueMapQuestUnity`. Een update raakt die niet aan.
- **Godot-opslag:** heb je de oude Godot-versie op deze Mac gespeeld, dan importeer je die in de game via **Opslag en import**.
- De map `Library` is verborgen. In Finder kom je er met **Ga > Ga naar map…** (Shift-Cmd-G) en dan `~/Library/Application Support`.

Zonder internet speel je gewoon verder met de versie die er al staat. Later verhuizen kan met **Andere map…**: de game wordt dan opnieuw opgehaald, en de oude map mag je zelf weggooien.

## Bijwerken

- Bij elke start kijkt de launcher eerst of er een nieuwere launcher is, en daarna of er een nieuwere game is.
- Hij downloadt alleen van de releases van deze repository op GitHub en controleert de grootte en de SHA256-controlesom voordat hij iets gebruikt. Klopt iets niet, dan blijft alles zoals het was.
- Een nieuwe launcher wordt pas gewisseld als hij compleet is. Start de nieuwe niet goed, dan zet hij de oude terug en probeert hij het de volgende dag opnieuw. Tot dan staat er een link naar de nieuwe launcher in het venster.
- Start je de launcher uit Downloads in plaats van uit Apps, dan kan hij zichzelf niet bijwerken. Hij zegt dan dat je hem eerst naar Apps (Programma's) moet slepen.
- Meldt de Mac dat BlueMapLauncher "geen apps mag wijzigen"? Zet dan in **Systeeminstellingen > Privacy en beveiliging > App-beheer** BlueMapLauncher aan. Tot dan staat er een link naar de nieuwe launcher in het venster.
- De versie die je speelt wordt pas gewisseld als de nieuwe compleet is. De vorige versie blijft bewaard; oudere worden opgeruimd.
- Het nieuws is hetzelfde als op Windows en is alleen tekst: het bepaalt nooit wat er wordt gedownload of gestart.

## Voor wie de launcher bouwt

Bouwen en testen: `python tools/build_mac_launcher.py`. Een release maken: zie [RELEASE-MAC.md](RELEASE-MAC.md).
