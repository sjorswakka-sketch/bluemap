# BlueMap Quest in Unity uitbreiden

Deze gids zegt waar de dingen staan, wat je veilig kunt veranderen en wat eerst een opknapbeurt nodig heeft. Hij beschrijft de stand van versie 0.75.

## Hoe de game in elkaar zit

Het Unity-project staat in `unity/` (Unity 6000.3.26f1, Windows x64, Mono, ingebouwde renderer, 32 pixels per tegel, tekenvlak 1152×648). Alle code zit in één assembly; de mappen onder `unity/Assets` volgen de onderwerpen van de game.

| Map | Wat erin zit |
|---|---|
| `BlueMapFoundation` | De speltoestand (dezelfde 34 velden als de Godot-save), gebeurtenissen, kaarten en gegevens laden |
| `BlueMapContent` | De oorspronkelijke beelden, geluiden, kaarten en catalogi als Unity-resources |
| `BlueMapPhase6` | Catalogus van beelden en geluid, lettertype en vertalingen |
| `BlueMapPlayer` | Lopen, rennen, rollen, invoer en camera |
| `BlueMapWorldAccess` | Doorgangen, sloten, poorten en veilig aankomen |
| `BlueMapInventory`, `BlueMapProgression` | Voorwerpen, opslag, ervaring, uitrusting en uiterlijk |
| `BlueMapCombat` | Gevechten, vijanden, bazen en projectielen |
| `BlueMapStory` | Gesprekken, opdrachten, voorwaarden en acties |
| `BlueMapResidents` | Bewoners met dagroutines en herinneringen |
| `BlueMapProfessions`, `BlueMapHome`, `BlueMapFarm` | Beroepen en winkels, huis en erf, tuin en productie |
| `BlueMapAreas`, `BlueMapAtmosphere`, `BlueMapCompletion` | Bijzondere gebieden, dag en nacht en kaart, einde, Nieuw spel+ en titelscherm |
| `BlueMapExtensions` | Eigen Unity-inhoud bovenop de oorspronkelijke catalogi |
| `BlueMapPersistence` | Unity-profielen, import van Godot-saves en de kopie terug naar Godot |
| `BlueMapRoute` | De spelregie: één `RouteWorldController` (in delen per onderwerp) en het HUD |
| `BlueMapProbe` | De opstart, de automatische eindtest en de build |

Elk onderwerp heeft dezelfde opbouw: een **model** met de spelregels (geen Unity-scène nodig), een **paneel** voor het menu en een **`…RouteController.cs`** in `BlueMapRoute/Runtime/Session` die het model aan de wereld en de toetsen koppelt.

## Inhoud toevoegen

Er zijn twee soorten inhoud:

- **Oorspronkelijke inhoud** komt uit de Godot-bron en blijft precies zoals hij is opgenomen. Kaarten, voorwerpen, vijanden, gesprekken, opdrachten, recepten en vertalingen zijn met de hulpmiddelen in `tools/` geëxporteerd, en een contractbestand per fase (`migration/phase-NN/source-contracts.json`) bewaakt met hashes dat Unity nog dezelfde gegevens gebruikt. Daar verander je niets aan.
- **Eigen Unity-inhoud** staat in één bestand dat van Unity zelf is: `unity/Assets/BlueMapExtensions/Runtime/Resources/BlueMapExtensions.json`. De game legt die inhoud bovenop de oorspronkelijke catalogus zodra hij die leest. Een uitbreiding kan **toevoegen**, maar nooit iets oorspronkelijks vervangen of weghalen: de game en de controle weigeren dat.

Zo voeg je een voorwerp toe:

```json
{
  "schema": "bluemap.unity.extensions.v1",
  "items": {
    "ext_zilveren_fluit": {"name": "Zilveren fluit", "desc": "Klinkt helder over het meer.", "icon": 3, "sheet": "items", "type": "material"}
  },
  "translations": {
    "Zilveren fluit": "Silver flute",
    "Klinkt helder over het meer.": "Rings clear across the lake."
  }
}
```

`python tools/unity_content.py --check` controleert het bestand: alleen bekende onderdelen, ids die niet botsen met oorspronkelijke inhoud en een Engelse tekst bij elke Nederlandse. Die controle draait ook op GitHub. Een eigen voorwerp verschijnt in je tas, wordt opgeslagen en geladen, en gaat mee in een kopie voor Godot; de Godot-game kent het voorwerp zelf niet en toont het dus zonder naam.

**Gesprekken, opdrachten en praatjes (sinds versie 0.24).** In hetzelfde bestand staan ook `dialogues`, `quests` en `npcRules`. Een gesprek heeft dezelfde vorm als in de oorspronkelijke game: `speaker`, `lines`, en naar keuze `next`, `choices` (met `text`, `do`, `next`, `if`) en `do`. Een opdracht heeft een `title` en `steps` met `text` en naar keuze `advance_if`. Met `npcRules` geef je een bestaande bewoner een extra praatje: `{"bram": [{"if": [["quest", "main", "done"]], "talk": "ext_mijn_gesprek"}]}`. De voorwaarde is verplicht; zonder voorwaarde zou het nieuwe praatje het oorspronkelijke vervangen. Voorwaarden en acties zijn die van de oorspronkelijke game (bijvoorbeeld `flag`, `quest`, `has`; `start_quest`, `set_flag`, `give`, `coins`).

**Wat de laag nu kan en wat nog niet.** Op dit moment kun je voorwerpen, gesprekken, opdrachten, praatjes en teksten toevoegen. Het bestand is leeg uitgeleverd: er is geen nieuwe spelinhoud verzonnen. Kaarten, vijanden, recepten en winkels kunnen nog niet via deze laag worden uitgebreid; hun catalogi zitten verspreid over de opnamebestanden van de fases. Ze openstellen gaat per soort op dezelfde manier: de plek waar de game de catalogus leest laat je door `ContentExtensions.Merge("<soort>", ...)` lopen, je voegt de soort toe aan `ContentExtensions.Catalogs` en aan `tools/unity_content.py`, en je schrijft een controle in de eindtest. De vergelijking met Godot blijft daarbij geldig voor alles wat oorspronkelijk is; voor nieuwe inhoud bestaat geen Godot-vergelijking.

## Regels en systemen aanpassen

- Een spelregel staat in het model van zijn onderwerp, bijvoorbeeld `FarmModel.cs` of `CombatModel.cs`. Voor fases 4 tot en met 19 speelt een `…ModelChecks.cs` opgenomen Godot-gedrag na; verander je daar een regel, dan faalt die vergelijking met opzet. Pas je bewust een regel aan, dan hoort die opname erbij te worden bijgewerkt of uitgezonderd.
- Een nieuw systeem krijgt een eigen map met model, paneel en een eigen `…RouteController.cs` (een `partial` van `RouteWorldController`), met `Initialize…`, `Detach…` en `Tick…` zoals de bestaande delen.
- Tekst die de speler ziet gaat door `Translate(...)` (staat in `translations/en.po`) of `T("Nederlands","English")`.
- De toestand is onveranderlijk per waarde (`FoundationValue`); wijzigen gaat met `State.Set`, `State.SetFlag` en `InventoryModel.Replace`.

## Graphics en engine upgraden

Dit kan, maar de game is nu gebouwd om de Godot-versie exact te volgen, niet om mooi te groeien. Wat je moet weten:

- **Instellingen van de computer** (volledig scherm en de schakelaars van de versieringen) staan in `GameSettings.cs` en het scherm in `SettingsPanel.cs`. Een nieuwe schakelaar voeg je toe aan `GameSettings.Keys` en als rij in het paneel.
- **Menu's zijn getekend met IMGUI** (Unity's eenvoudige tekensysteem) op een vast vlak van 1152×648. Voor animaties, schaalbare schermen en controllerfocus is een overstap naar UI Toolkit of uGUI nodig. De panelen hebben een model los van het tekenen, dus dat kan paneel voor paneel.
- **De stijl** (sinds versie 0.25) is een bewerking van het camerabeeld in `BlueMapCompletion/Runtime/Style` en een lijn om figuren. De sterkte en kleuren staan in `BlueMapWarmStory.shader`; welke figuren een lijn krijgen bepaalt `StyleRouteController.cs`.
- **Alle bladen op 1x** (sinds versie 0.75): elk blad in `BlueMapPixelArt` staat op 1x, 32 pixels per tegel (`pixelsPerUnit` 32 in `index.json`), ook de ui-bladen (`sheetScale` 1). Waar hieronder 64 pixels per tegel of "tweemaal de maat" staat, geldt nu: de maat van het origineel op 32 per tegel. `unity-migration/phase-79/checks/restore_1x.py` zette de oude 2x-bladen om.
- **De nieuwe pixel-art look** (in opbouw sinds versie 0.26) staat achter de instelling `pixel_art`. Nieuwe tekeningen zijn PNG-bladen van 64 pixels per tegel in `BlueMapCompletion/Runtime/Resources/BlueMapPixelArt`, beschreven in `index.json` en geladen door `PixelArtLibrary.cs`. Verander nooit de oorspronkelijke tekeningen.
- **De grond van de nieuwe look** (sinds versie 0.27) komt uit `terrain.png` en wordt door `PixelTerrain.cs` net boven de oorspronkelijke tegels gelegd. Een nieuwe ondergrond voeg je toe als vlak in dat blad, als regel in `index.json` en als soort in `PixelTerrain.Rank`. De oorspronkelijke tegels en botsvlakken blijven altijd staan.
- **De voorwerpen van de nieuwe look** (sinds versie 0.28) komen uit `objects.png`. Een voorwerp dat een tegel van de kaart is voeg je toe als beelden in dat blad, als regel in `index.json` en als geval in `PixelTerrain.Build`. Bomen zijn de bestaande kruinen in `PlayerWorld.cs` met een andere tekening.
- **Losse tekeningen in de nieuwe look** (sinds versie 0.29): zet een PNG van precies tweemaal de maat van de oorspronkelijke opname in `BlueMapPixelArt` en voeg in `index.json` een regel `loose:<bestandsnaam van de opname zonder .png>` toe met draaipunt 0, 1. Meer is niet nodig.
- **De held in de nieuwe look** (sinds versie 0.30): `hero.bytes` in `BlueMapPixelArt` is een PNG-blad met per rij een richting (voor, achter, links) en per rij 6 + 8 + 8 + 6 beelden van 64 bij 96 (stilstaan, lopen, rennen, handeling). Vervang het blad om de held te veranderen; een extra beweging vraagt een regel in `index.json` en een keuze in `PlayerWorld.ShowPixelHero`. Grote bladen lever je als PNG-gegevens (`.bytes`): het grootste spelbestand zit dicht tegen de grens van 512 MB.
- **Bewoners in de nieuwe look** (sinds versie 0.31): `people.bytes` in `BlueMapPixelArt` is een PNG-blad met een rij per bewoner; per rij voor, achter en links, elk 4 beelden stilstaan en 8 lopen van 64 bij 96. Een bewoner krijgt de nieuwe tekening zodra `index.json` de zes bladen `people:<bladnaam>:<richting>:<idle|walk>` voor zijn oorspronkelijke bladnaam bevat; ontbreken ze, dan blijft de oude tekening staan.
- **Dieren en vijanden in de nieuwe look** (sinds versie 0.32): `foes.bytes` in `BlueMapPixelArt` is een PNG-blad met een rij per dier. Een dier krijgt de nieuwe tekening zodra `index.json` een blad `foe:<bladnaam>` bevat met evenveel beelden als de eerste rij van het oorspronkelijke blad, op vakken van twee keer het oorspronkelijke vak; ontbreekt het, dan blijft de oude tekening staan. Sinds versie 0.33 kan een blad met meer rijen ook: geef elke volgende rij een eigen blad `foe:<bladnaam>:1`, `:2`, enzovoort (het skelet heeft er vier: voor, achter, rechts, links).
- **De renderer is de ingebouwde pipeline** met eigen eenvoudige shaders voor dag/nacht en licht. Voor 2D-licht, schaduwen en nabewerking is de Universal Render Pipeline (URP 2D) de gebruikelijke stap; de sprites en tegels blijven dan bruikbaar, de twee eigen shaders worden vervangen.
- **De wereld wordt uit data opgebouwd**, niet uit Unity-scènes. Dat is goed voor grote werelden, maar een ontwerper kan nu geen kaart in de Unity-editor bewerken. Een kaarteditor of import uit Tiled is een logische uitbreiding.
- **De code is compact geschreven** (lange regels, weinig tussenstappen) om dicht bij de bron te blijven. Vóór een grote verbouwing loont het om de onderdelen die je aanpakt eerst leesbaar te maken en in eigen assemblies te zetten, zodat compileren sneller gaat en afhankelijkheden zichtbaar worden.
- **Het programma heet `BlueMapQuest.exe`** (sinds versie 0.20; eerdere downloads heten nog `BlueMapUnityProbe.exe` en blijven controleerbaar). De hulpmiddelen en de C#-klassen dragen nog namen als `build_unity_probe.py` en `Phase2Probe`; dat is alleen een naam. De opslag staat in `%LOCALAPPDATA%\BlueMapQuestUnity`.
- **Bouwen gebeurt lokaal.** `python tools/build_unity_probe.py --editor <Unity.exe> --output <nieuwe map>` bouwt de Windows-speler en draait de volledige eindtest (ongeveer een kwartier). GitHub controleert de bron en de gepubliceerde download, maar bouwt Unity niet zelf.

## Wat nog niet gelijk is aan de Godot-game

Het water beweegt sinds versie 0.20 (glinsteringen op het meer, stroming en rimpels, stoom en de geiser), maar de waterval ontbreekt nog en stoom bestaat uit vierkante wolkjes. De springende vis en de kleine dieren van versie 0.22 staan in `LivingRouteController.cs`. Vonken en schokgolven zijn er sinds versie 0.21 (`FeelRouteController.cs`: `Burst`, `Ring`), maar nog niet op elke plek waar Godot ze toont: nu bij klappen, vallende vijanden en oppakken. Verder: de zichtbare standen van doelwitten, spiegels, vuurkorven en het tijrad; het geschilderde kaartbeeld en de kaart in de epiloog; de oefenpoppen in Rafs werkplaats. Fases 20 en 21 zijn zonder Godot-opname overgezet. Niemand heeft de Unity-versie nog met de hand van begin tot eind uitgespeeld.

## Updates bij spelers krijgen

Spelers gebruiken de [launcher](../launcher/LEESMIJ.md). Die leest `migration/preview.json` op de hoofdbranch. Een nieuwe versie komt dus bij spelers zodra dat bestand naar een nieuwe, gepubliceerde release wijst; dat gebeurt in de laatste stap van elke publicatie. Zolang het bestand niet is bijgewerkt en gepusht, merken spelers niets van een nieuwe build.

## Controleren voordat je iets deelt

- Snel: `python -m unittest discover -s tests/migration -p "test_*.py"` en de `python tools/build_migration_*.py --check` hulpmiddelen.
- Volledig: de lokale build met eindtest hierboven. Automatische tests draaien altijd met het geluid van de test zelf uit; ze veranderen je systeemvolume en je spelinstellingen niet en raken je eigen saves niet aan.
