# BlueMap Quest launcher

Eén klein programma dat de nieuwste versie van de game ophaalt en start. Spelers hoeven daarna niets meer zelf te downloaden: bij elke start kijkt de launcher of er een nieuwere versie is. In het venster staan ook de laatste updates en waar nu aan gewerkt wordt.

**Heb je de launcher van vóór 5 december 2026 (1.0 of 1.1)? Download hem dan één keer opnieuw** en zet hem over de oude heen. Je game en je opslag blijven staan.

**[Download BlueMapLauncher.exe](https://github.com/sjorswakka-sketch/bluemap/releases/latest/download/BlueMapLauncher.exe)**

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
- De launcher werkt zichzelf niet bij. Komt er een nieuwe launcher, dan zegt hij dat vanaf versie 1.2 zelf in het venster en download je die opnieuw via de link hierboven.
- Alleen Windows. Hij gebruikt .NET Framework 4, dat bij Windows 10 en 11 hoort; er hoeft niets geïnstalleerd te worden.

## Bouwen en testen

`python tools/build_launcher.py --output <map>` bouwt de launcher met de C#-compiler die bij Windows hoort en bewijst de regels hierboven op nagemaakte pakketten in een eigen tijdelijke map. Daarbij wordt niets gedownload en de game wordt niet gestart.

Voor een proef zonder venster: `BlueMapLauncher.exe --headless --no-start --root <eigen map>`.
