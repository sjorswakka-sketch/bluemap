# BlueMap Quest launcher voor Windows

Eén klein programma dat de nieuwste versie van de game ophaalt en start. Spelers hoeven daarna niets meer zelf te downloaden: bij elke start kijkt de launcher of er een nieuwere versie is. In het venster staan ook de laatste updates en waar nu aan gewerkt wordt.

**Vanaf versie 2.0 werkt de launcher zichzelf bij.** Heb je nog een launcher 1.x (1.0, 1.1 of 1.2)? **Download hem dan nog één keer opnieuw** en zet hem over de oude heen. Daarna hoeft dat nooit meer. Je game en je opslag blijven staan.

**[Download BlueMapLauncher.exe](https://github.com/sjorswakka-sketch/bluemap/releases/latest/download/BlueMapLauncher.exe)**

## Op een Mac

Voor de Mac is er een eigen launcher: **[BlueMapLauncher-Mac.zip](https://github.com/sjorswakka-sketch/bluemap/releases/latest/download/BlueMapLauncher-Mac.zip)** (nieuw, voor Apple Silicon en Intel). Pak hem uit, zet `BlueMapLauncher.app` in de map Apps en open hem de eerste keer met rechtsklik > Open. Hij ziet er hetzelfde uit en werkt net zo. Alles over de Mac staat in [de Mac-uitleg](../launcher-mac/LEESMIJ.md).

## Zo werkt het voor een speler

1. Download `BlueMapLauncher.exe` en zet het ergens neer, bijvoorbeeld op het bureaublad.
2. Start het. Windows toont de eerste keer "onbekende uitgever", omdat het programma niet is ondertekend: kies **Meer informatie** en dan **Toch uitvoeren**.
3. De eerste keer vraagt de launcher waar de game moet staan. Kies **Andere map…** om een andere schijf of map te kiezen; de game krijgt daar een eigen map `BlueMapQuest`. Kies je niets, dan komt hij in `%LOCALAPPDATA%\BlueMapQuest`.
4. Klik op **Hier installeren**. De launcher haalt de game op (ongeveer 77 MB).
5. Klik op **Spelen**.

Later verhuizen kan met dezelfde knop **Andere map…**: de game wordt dan opnieuw opgehaald in de nieuwe map en de oude kopie mag je zelf weggooien.

Zonder internet kun je gewoon verder spelen met de versie die er al staat. Je opslag staat los van de game in `%LOCALAPPDATA%\BlueMapQuestUnity` en wordt door een update niet aangeraakt.

## Wat de launcher doet en niet doet

- Hij leest de versielijst uit deze repository (`migration/preview.json` op de hoofdbranch) en downloadt alleen van de releases van deze repository op GitHub.
- Hij controleert de grootte en de SHA256-controlesom van de download voordat hij iets uitpakt. Klopt die niet, dan wordt de download weggegooid en blijft de oude versie staan.
- De versie die je speelt wordt pas gewisseld als de nieuwe compleet is. De vorige versie blijft bewaard; oudere worden opgeruimd.
- Elke update is de hele download opnieuw; alleen de wijzigingen ophalen kan hij niet.
- Hij toont het nieuws uit `migration/news.json` op de hoofdbranch, alleen als tekst: het nieuws bepaalt nooit wat er wordt gedownload of gestart. Zonder internet zie je het nieuws van de vorige keer.
- Vanaf 2.0 werkt de launcher zichzelf bij, nog vóór hij naar de game kijkt. Hij leest `migration/launcher.json` op de hoofdbranch, haalt een nieuwere launcher alleen van de releases van deze repository, zet hem naast zichzelf neer en controleert grootte, SHA256-controlesom en versie. Het adres moet precies de release `launcher-v<versie>` zijn; een ander adres wordt geweigerd. Pas dan wisselt hij: de oude heet even `BlueMapLauncher.exe.old`, de nieuwe start meteen en meldt "Launcher bijgewerkt naar …". Sluit je het venster tijdens het wisselen, dan maakt hij het wisselen eerst af.
- Gaat er iets mis (geen internet, foute download, de nieuwe launcher start niet of loopt meteen vast), dan zet hij alles terug en speel je gewoon verder met de launcher die je had. Die update probeert hij dan pas de volgende dag opnieuw; tot dan staat er een link "Nieuwe launcher …: klik om hem te downloaden." Staat de launcher in een map waarin hij niet mag schrijven (zoals `Program Files`), dan toont hij dezelfde link.
- Staat er ooit alleen nog `BlueMapLauncher.exe.old` in de map, hernoem die dan naar `BlueMapLauncher.exe`, of download de launcher opnieuw met de link bovenaan.
- Deze launcher is voor Windows; voor de Mac is er de Mac-launcher hierboven. Hij gebruikt .NET Framework 4, dat bij Windows 10 en 11 hoort; er hoeft niets geïnstalleerd te worden.

## Bouwen en testen

`python tools/build_launcher.py --output <map>` bouwt de launcher met de C#-compiler die bij Windows hoort en bewijst de regels hierboven op nagemaakte pakketten in een eigen tijdelijke map. Daarbij wordt niets gedownload en de game wordt niet gestart.

Het venster heeft vanaf 2.0 de stijl van de game (hout en perkament, het eigen pixellettertype, een eigen icoontje). Alles komt uit de bestanden in deze map (`ui.png`, `ui.json`, `font-*.png`, `font.json`, `banner.png`, `icon.ico`) en zit in het programma ingebouwd. Een plaatje van het venster met verzonnen gegevens, zonder iets te installeren of te starten: `BlueMapLauncher.exe --screenshot <bestand.png> --root <eigen map>`.

Voor een proef zonder venster: `BlueMapLauncher.exe --headless --no-start --root <eigen map>`. Met een eigen map werkt de launcher zichzelf nooit bij en vraagt hij internet niet om een nieuwere launcher.

Bij een launcher-release maakt `python tools/write_launcher_manifest.py --exe <gebouwde exe> --version <versie>` het bestand `migration/launcher.json` (met de controlesom van precies die exe) en zet dezelfde versie in `migration/news.json`. Het weigert een exe die zelf een andere versie is. Upload die exe als `BlueMapLauncher.exe` bij de release `launcher-v<versie>` en push pas daarna `launcher.json` en `news.json`, zodat geen launcher naar een bestand wordt gestuurd dat er nog niet is. Zet daarna ook de Mac-launcher bij die nieuwe release (`python tools/publish_mac_launcher.py --zip <BlueMapLauncher-Mac.zip> --attach-only --publish --output <rapport>`), anders werkt de vaste Mac-downloadlink niet meer; zie [launcher-mac/RELEASE-MAC.md](../launcher-mac/RELEASE-MAC.md).
