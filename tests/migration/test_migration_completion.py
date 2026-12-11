"""Phase 22 guards: the ending, New Game+ and the way back to Godot stay bound to the sources and the return oracle."""
from __future__ import annotations

import copy
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))

import build_migration_completion as completion  # noqa: E402
import verify_unity_package as package  # noqa: E402


class CompletionContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.contract = completion.check(ROOT)
        cls.oracle = completion.oracle(ROOT)

    def test_current_sources_match_the_contract(self) -> None:
        self.assertEqual(self.contract['phase'], 22)
        self.assertFalse(self.contract['personalSavesUsed'])
        self.assertTrue(self.contract['recordedOracle'])
        self.assertEqual(self.contract['coverage']['sources'], len(completion.SOURCE_PATHS))

    def test_package_contract_names_the_native_checks(self) -> None:
        self.assertEqual(package.PREVIEW_VERSIONS[22], '0.18.0-phase22')
        self.assertEqual(set(self.contract['coverage']['nativeChecks']), package.COMPLETION_DETAIL_CHECKS | package.FINISH_DETAIL_CHECKS | package.EXPANSION_DETAIL_CHECKS | package.FEEL_DETAIL_CHECKS | package.LIVING_DETAIL_CHECKS | package.SETTINGS_DETAIL_CHECKS | package.STORY_LAYER_DETAIL_CHECKS | package.STYLE_DETAIL_CHECKS | package.PIXEL_DETAIL_CHECKS | package.TERRAIN_DETAIL_CHECKS | package.OBJECT_DETAIL_CHECKS | package.LOOSE_DETAIL_CHECKS | package.HERO_DETAIL_CHECKS | package.PEOPLE_DETAIL_CHECKS | package.FOES_DETAIL_CHECKS)
        self.assertEqual(len(package.COMPLETION_DETAIL_CHECKS), 62)
        self.assertEqual(package.PREVIEW_VERSIONS[23], '0.19.0-phase23')
        self.assertEqual(package.PREVIEW_VERSIONS[24], '0.20.0-phase24')
        self.assertEqual(package.PREVIEW_VERSIONS[25], '0.21.0-phase25')
        self.assertEqual(package.PREVIEW_VERSIONS[26], '0.22.0-phase26')
        self.assertEqual(package.PREVIEW_VERSIONS[27], '0.23.0-phase27')
        self.assertEqual(package.PREVIEW_VERSIONS[28], '0.24.0-phase28')
        self.assertEqual(package.PREVIEW_VERSIONS[29], '0.25.0-phase29')
        self.assertEqual(package.PREVIEW_VERSIONS[30], '0.26.0-phase30')
        self.assertEqual(package.PREVIEW_VERSIONS[31], '0.27.0-phase31')
        self.assertEqual(package.PREVIEW_VERSIONS[32], '0.28.0-phase32')
        self.assertEqual(package.PREVIEW_VERSIONS[33], '0.29.0-phase33')
        self.assertEqual(package.PREVIEW_VERSIONS[34], '0.30.0-phase34')
        self.assertEqual(package.PREVIEW_VERSIONS[35], '0.31.0-phase35')
        self.assertEqual(package.PREVIEW_VERSIONS[36], '0.32.0-phase36')
        self.assertEqual(package.PREVIEW_VERSIONS[37], '0.33.0-phase37')
        self.assertEqual(package.PREVIEW_VERSIONS[38], '0.34.0-phase38')
        self.assertEqual(package.PREVIEW_VERSIONS[39], '0.35.0-phase39')
        self.assertEqual(package.PREVIEW_VERSIONS[40], '0.36.0-phase40')
        self.assertEqual(package.PREVIEW_VERSIONS[41], '0.37.0-phase41')
        self.assertEqual(package.PREVIEW_VERSIONS[42], '0.38.0-phase42')
        self.assertEqual(package.PREVIEW_VERSIONS[43], '0.39.0-phase43')
        self.assertEqual(package.PREVIEW_VERSIONS[44], '0.40.0-phase44')
        self.assertEqual(package.PREVIEW_VERSIONS[45], '0.41.0-phase45')
        self.assertEqual(package.PREVIEW_VERSIONS[46], '0.42.0-phase46')
        self.assertEqual(package.PREVIEW_VERSIONS[47], '0.43.0-phase47')
        self.assertEqual(package.PREVIEW_VERSIONS[48], '0.44.0-phase48')
        self.assertEqual(package.PREVIEW_VERSIONS[49], '0.45.0-phase49')
        self.assertEqual(package.PREVIEW_VERSIONS[50], '0.46.0-phase50')
        self.assertEqual(package.PREVIEW_VERSIONS[51], '0.47.0-phase51')
        self.assertEqual(package.PREVIEW_VERSIONS[52], '0.48.0-phase52')
        self.assertEqual(package.PREVIEW_VERSIONS[53], '0.49.0-phase53')
        self.assertEqual(package.PREVIEW_VERSIONS[54], '0.50.0-phase54')
        self.assertEqual(package.PREVIEW_VERSIONS[55], '0.51.0-phase55')
        self.assertEqual(package.PREVIEW_VERSIONS[56], '0.52.0-phase56')
        self.assertEqual(package.PREVIEW_VERSIONS[57], '0.53.0-phase57')
        self.assertEqual(package.PREVIEW_VERSIONS[58], '0.54.0-phase58')
        self.assertEqual(package.PREVIEW_VERSIONS[59], '0.55.0-phase59')
        self.assertEqual(package.PREVIEW_VERSIONS[60], '0.56.0-phase60')
        self.assertEqual(package.PREVIEW_VERSIONS[61], '0.57.0-phase61')
        self.assertEqual(package.PREVIEW_VERSIONS[62], '0.58.0-phase62')
        self.assertEqual(package.PREVIEW_VERSIONS[63], '0.59.0-phase63')
        self.assertEqual(package.PREVIEW_VERSIONS[64], '0.60.0-phase64')
        self.assertEqual(package.PREVIEW_VERSIONS[65], '0.61.0-phase65')
        self.assertEqual(package.PREVIEW_VERSIONS[66], '0.62.0-phase66')
        self.assertEqual(package.PREVIEW_VERSIONS[67], '0.63.0-phase67')
        self.assertEqual(package.PREVIEW_VERSIONS[68], '0.64.0-phase68')
        self.assertEqual(package.PREVIEW_VERSIONS[69], '0.65.0-phase69')
        self.assertEqual(package.PREVIEW_VERSIONS[70], '0.66.0-phase70')
        self.assertEqual(package.PREVIEW_VERSIONS[71], '0.67.0-phase71')
        self.assertEqual(package.PREVIEW_VERSIONS[72], '0.68.0-phase72')
        self.assertEqual(package.PREVIEW_VERSIONS[73], '0.69.0-phase73')
        self.assertEqual(package.PREVIEW_VERSIONS[74], '0.70.0-phase74')
        self.assertEqual(package.PREVIEW_VERSIONS[75], '0.71.0-phase75')
        self.assertEqual(package.PREVIEW_VERSIONS[76], '0.72.0-phase76')
        self.assertEqual(package.PREVIEW_VERSIONS[77], '0.73.0-phase77')
        self.assertEqual(package.PREVIEW_VERSIONS[78], '0.74.0-phase78')
        self.assertEqual(package.PREVIEW_VERSIONS[79], '0.75.0-phase79')
        ground = (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelTerrain.cs').read_text(encoding='utf-8')
        # The new ground lies just above the original tiles, which stay in place with their collision.
        self.assertIn('public const int Tile=32,Period=128,GroundOrder=-19999,DetailOrder=-19998;', ground)
        # The sheets are stored at 1x since 0.75; the ragged edges keep their measure in half drawn pixels, so the ground joins as before.
        self.assertIn('const int Fine=2;', ground)
        self.assertIn('for(int py=0;py<Tile;py++)for(int px=0;px<Tile;px++)', ground)
        self.assertIn('float fx=px*Fine+.5f,fy=py*Fine+.5f;', ground)
        world = (ROOT / 'unity/Assets/BlueMapPlayer/Runtime/World/PlayerWorld.cs').read_text(encoding='utf-8')
        self.assertIn('bool wanted=PixelViewHeight>0&&terrainRoot!=null&&Snapshot!=null;', world)
        self.assertIn('var node = SpriteNode(sprite.sprite,FoundationCoordinates.TileCenter(cell.X,cell.Y),-20000,terrainRoot.transform);', world)
        settings = (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Settings/GameSettings.cs').read_text(encoding='utf-8')
        # Style 2 is the look of the game: no setting for it, nor for the warm look or the lines around figures (0.75).
        self.assertIn('static bool Default(string key)=>key!="fullscreen"||', settings)
        self.assertNotIn('public static bool PixelArt', settings)
        self.assertIn('"living_world","moving_water"});', settings)
        picture = (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelPicture.cs').read_text(encoding='utf-8')
        # Style 2 (0.60): 32 drawn pixels per tile, about 640 x 360, the nearest whole multiple.
        self.assertIn('public const int ArtPixelsPerTile=32,BaseHeight=360;', picture)
        self.assertIn('new Plan(Mathf.Max(1,Mathf.RoundToInt(screenHeight/(float)BaseHeight)),screenWidth,screenHeight)', picture)
        index = json.loads((ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt/index.json').read_text(encoding='utf-8'))
        # Step 3 added the objects of the map; the ground sheets of step 2 come first and are unchanged.
        # A new picture of a loose drawing is exactly the size of the original capture it replaces (stored at 1x since 0.75).
        captures = {n['file'][:-4]: n for n in json.loads((ROOT / 'unity/Assets/BlueMapRoute/Runtime/Presentation/Resources/BlueMapRouteArt/index.json').read_text(encoding='utf-8'))['nodes']}
        loose = index['sheets'][21:26]
        # Step 4: the hero in three drawn directions (right is left mirrored), each standing, walking, running and acting, shipped as PNG data.
        hero = {s['id']: s for s in index['sheets'] if s['id'].startswith('hero:')}
        self.assertEqual(sorted(hero), sorted('hero:' + view + ':' + part for view in ('down', 'up', 'left') for part in ('idle', 'walk', 'run', 'act')))
        for sheet in hero.values():
            self.assertEqual((sheet['file'], sheet['width'], sheet['height'], sheet['pivotX'], sheet['pivotY'], sheet['pixelsPerUnit']), ('hero', 64, 96, 0.5, 0.0625, 32))
            self.assertEqual(sheet['frames'], {'idle': 6, 'walk': 8, 'run': 8, 'act': 6}[sheet['id'].rsplit(':', 1)[1]])
        self.assertEqual((len(index['sheets']), sum(s['frames'] for s in index['sheets'])), (893, 4222))
        # Every sheet is stored at 1x, 32 pixels per tile (0.75, restore_1x.py of phase 79): the art of the 2x sheets of 0.74 at half the size,
        # as large in the world. The ui sheets go with it: their rects are 1x ui px times sheetScale 1.
        self.assertEqual(index['pixelsPerUnit'], 32)
        self.assertEqual({s['pixelsPerUnit'] for s in index['sheets']}, {32})
        ui_art = ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt'
        self.assertEqual([json.loads((ui_art / n).read_text(encoding='utf-8'))['sheetScale'] for n in ('ui-pieces.json', 'ui-font.json')], [1, 1])
        self.assertIn('public const int SheetScale=1;', (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelUi.cs').read_text(encoding='utf-8'))
        self.assertIn('frames[i].pixelsPerUnit*2,0,SpriteMeshType.FullRect', (ROOT / 'unity/Assets/BlueMapCombat/Runtime/Encounter/EncounterPresentation.cs').read_text(encoding='utf-8'))
        self.assertIn('PixelArtLibrary.Holds(sprite.texture)', (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/FigureOutline.cs').read_text(encoding='utf-8'))
        # The style-2 UI (0.73): eleven sheets appended after the icons (frames, buttons, widgets, HUD, the two font tiers, title, loading layers).
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][689:700]], [('ui:' + n, 4 if n == 'loading_anim' else 1) for n in ('frames', 'buttons', 'widgets', 'hud', 'font_body', 'font_small', 'title', 'loading_bg', 'loading_card', 'loading_bar', 'loading_anim')])
        # The first creatures: one sheet each, as many frames as the original sheet, on cells as large as the original.
        foes = index['sheets'][247:285]
        self.assertEqual([s['id'] for s in foes], ['foe:' + n for n in ('slime', 'slime_red', 'slime_blue', 'bat', 'trail_hare', 'trail_moth', 'trail_gull', 'trail_fox', 'npc_muis',
                                                                         'zandhaas', 'woestijnvos', 'moerasvors', 'waterslang', 'slime_spitter', 'mage', 'prism_moth', 'skeleton', 'skeleton:1', 'skeleton:2', 'skeleton:3',
                                                                         'rf_listener', 'rf_bramble', 'lw_stalker', 'lw_warden', 'lw_singer', 'snow_macaque', 'crystal_beetle', 'hb_moth', 'hb_root', 'cv_slinger', 'cv_ram',
                                                                         'ad_crab', 'ad_wisp', 'ad_keeper', 'golem', 'golem_void', 'king', 'guardian')])
        # Every creature of the game is drawn: each sheet named in the original enemy data, plus the cat.
        self.assertEqual(len({s['id'].split(':')[1] for s in foes}), 35)
        rows, down = {}, 0
        for sheet in foes:
            rows[sheet['id'].split(':')[1]] = rows.get(sheet['id'].split(':')[1], 0) + 1
        for sheet in foes:
            original = (ROOT / 'assets' / ('pixel_' + sheet['id'].split(':')[1] + '.png')).read_bytes()
            # A new cell is as large as the original one (the original height divided by its rows), shown at twice the density.
            cell = int.from_bytes(original[20:24], 'big') // rows[sheet['id'].split(':')[1]]
            self.assertEqual((sheet['file'], sheet['x'], sheet['y'], sheet['width'], sheet['height'], sheet['pivotY']), ('foes', 0, down, cell, cell, 0.5))
            self.assertEqual(sheet['frames'] * cell, int.from_bytes(original[16:20], 'big'))
            down += cell
        self.assertTrue((ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt/foes.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertEqual((index['sheets'][36]['id'], index['sheets'][36]['width'], index['sheets'][36]['height']), ('loose:node-a22370caba090f95bc1a', 68, 74))
        # The villagers: every original resident sheet except the cat, and the two village workers, has six sheets (three directions, standing 4 and walking 8), one row each in one picture.
        people = index['sheets'][37:247]
        drawn = sorted({s['id'].split(':')[1] for s in people})
        self.assertEqual(drawn, sorted(p.name[6:-4] for p in (ROOT / 'assets').glob('pixel_npc_*.png') if p.name != 'pixel_npc_muis.png') + ['op_courier', 'op_gardener'])
        self.assertEqual(len(drawn), 35)
        for sheet in people:
            _, name, view, part = sheet['id'].split(':')
            self.assertEqual((sheet['file'], sheet['width'], sheet['height'], sheet['frames'], sheet['pivotY']), ('people', 64, 96, {'idle': 4, 'walk': 8}[part], 0.0625))
            self.assertEqual((sheet['x'], sheet['y']), ((('down', 'up', 'left').index(view) * 12 + (0 if part == 'idle' else 4)) * 64, drawn.index(name) * 96))
        self.assertTrue((ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt/people.bytes').read_bytes().startswith(b'\x89PNG'))
        # The large landmark picture is shipped as PNG data, so the game file stays under the package limit.
        art = ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt'
        self.assertTrue((art / 'loose-landmarks.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertFalse((art / 'loose-landmarks.png').exists())
        self.assertTrue((art / 'hero.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertFalse((art / 'hero-front.png').exists())
        self.assertEqual(len(loose), 5)
        for sheet in loose:
            original = captures[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        self.assertEqual([(s['id'], s['frames'], s['width'], s['height']) for s in index['sheets'][8:21]], [
            ('objects:tree', 4, 48, 64), ('objects:dead_tree', 2, 32, 48), ('objects:bush', 4, 32, 32), ('objects:rock', 4, 32, 32), ('objects:fence', 1, 32, 32), ('objects:well', 1, 32, 32),
            ('objects:crate', 2, 32, 32), ('objects:bridge', 2, 32, 32), ('objects:roof', 9, 32, 32), ('objects:wall', 9, 32, 32), ('objects:window', 1, 32, 32), ('objects:door', 1, 32, 32),
            ('objects:stonewall', 2, 32, 32)])
        self.assertEqual([(s['id'], s['frames'], s['width'], s['height']) for s in index['sheets'][:8]], [('hero:down:idle', 6, 64, 96), ('hero:down:walk', 8, 64, 96), ('terrain:grass', 1, 128, 128), ('terrain:path', 1, 128, 128), ('terrain:water', 1, 128, 128), ('terrain:edge', 1, 128, 128),
                                                                                                        ('terrain:flowers', 8, 32, 32), ('terrain:tufts', 8, 32, 32)])
        # The forest: every loose drawing of the forest and its edge has a new picture of the same size, shipped as PNG data.
        forest = [s for s in index['sheets'] if s['file'] == 'loose-forest']
        self.assertEqual(len(forest), 27)
        for sheet in forest:
            original = captures[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        drawn_loose = {s['id'].split(':', 1)[1] for s in index['sheets'] if s['id'].startswith('loose:')}
        self.assertEqual({name for name, node in captures.items() if node['mapId'] in ('forest', 'forest_edge')} - drawn_loose, set())
        self.assertTrue((art / 'loose-forest.bytes').read_bytes().startswith(b'\x89PNG'))
        # The coast: every loose drawing on the six coast maps and in the tidal hollow, except the two harbour residents, has a new picture of the same size as the size.
        world = json.loads((ROOT / 'unity/Assets/BlueMapWorldAccess/Presentation/Resources/BlueMapWorldArt/index.json').read_text(encoding='utf-8'))['nodes']
        coast_maps = ('coast', 'gull_island', 'harbor', 'headland', 'river_mouth', 'tide_cove', 'tidal_hollow')
        coast_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in coast_maps and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in coast_nodes.items() if name not in drawn_loose}, set())
        coast_loose = [s for s in index['sheets'] if s['file'] == 'loose-coast']
        self.assertEqual(len(coast_loose), 47)
        for sheet in coast_loose:
            original = coast_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        self.assertTrue((art / 'loose-coast.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertEqual([(s['id'], s['frames'], s['width'], s['height']) for s in index['sheets'][285:288]], [('objects:ruinwall', 4, 32, 32), ('objects:ruinstairs', 1, 32, 32), ('objects:cavemouth', 1, 32, 32)])
        terrain = (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelTerrain.cs').read_text(encoding='utf-8')
        # The coast: five more kinds of ground and the boardwalk, shipped as PNG data.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][315:321]], [
            ('terrain:sea', 'coast', 1, 128, 128), ('terrain:shore', 'coast', 1, 128, 128), ('terrain:sand', 'coast', 1, 128, 128), ('terrain:dune', 'coast', 1, 128, 128),
            ('terrain:cliff', 'coast', 1, 128, 128), ('objects:boardwalk', 'coast', 2, 32, 32)])
        self.assertTrue((art / 'coast.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertIn('static readonly string[] Kinds={"sea","shore","water","bog","ice","mud","sand","path","dune","desert","grass","snow","cliff","sandstone","cave","rock"};', terrain)
        # Eight neighbours of four bits each: every kind of ground can be named in the ring.
        self.assertIn('int neighbour=(int)(ring>>bit&15);bit+=4;', terrain)
        # The cave and the mine: floor and rock as ground, crystals and stalagmites on the floor, and their loose drawings.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][368:372]], [
            ('terrain:cave', 'cave', 1, 128, 128), ('terrain:rock', 'cave', 1, 128, 128), ('objects:cavecrystal', 'cave', 2, 32, 32), ('objects:stalagmite', 'cave', 2, 32, 32)])
        cave_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('cave', 'prismamine') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in cave_nodes.items() if name not in drawn_loose}, set())
        cave_loose = [s for s in index['sheets'] if s['file'] == 'loose-cave']
        self.assertEqual(len(cave_loose), 15)
        for sheet in cave_loose:
            original = cave_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('cave', 'loose-cave'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The snow: ice and snow as ground, tufts, snowy bushes and rocks, the pine as a whole tree, and the loose drawings.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][387:393]], [
            ('terrain:snow', 'snow', 1, 128, 128), ('terrain:ice', 'snow', 1, 128, 128), ('terrain:snowtufts', 'snow', 8, 32, 32), ('objects:snowbush', 'snow', 4, 32, 32),
            ('objects:snowrock', 'snow', 4, 32, 32), ('objects:pine', 'snow', 4, 48, 64)])
        self.assertIn('bool snowy=Array.IndexOf(names,"snow")>=0;', terrain)
        self.assertIn('if(snowy)for(int i=0;i<names.Length;i++)if(OnGrass.Contains(names[i]))ranks[i]=Snow;', terrain)
        self.assertIn('else if(name=="pine")treeCrowns.Add(Tuple.Create(crown,crown.sprite,BlueMapMigration.Completion.PixelTerrain.PineVariant+(cell.AtlasY&3)));',
                      (ROOT / 'unity/Assets/BlueMapPlayer/Runtime/World/PlayerWorld.cs').read_text(encoding='utf-8'))
        snow_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('ijsdal', 'ridgepass', 'steampeak') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in snow_nodes.items() if name not in drawn_loose}, set())
        snow_loose = [s for s in index['sheets'] if s['file'] == 'loose-snow']
        self.assertEqual(len(snow_loose), 33)
        for sheet in snow_loose:
            original = snow_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('snow', 'loose-snow'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The desert: desert sand and sandstone as ground, tufts, the cactus as a standing drawing, and the loose drawings.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][426:430]], [
            ('terrain:desert', 'desert', 1, 128, 128), ('terrain:sandstone', 'desert', 1, 128, 128), ('terrain:dunetufts', 'desert', 8, 32, 32), ('objects:cactus', 'desert', 2, 32, 48)])
        self.assertIn('bool sandy=Array.IndexOf(names,"dune_sand")>=0;', terrain)
        self.assertIn('else if(name=="cactus"){Add(art.Cactus[cell.AtlasY&1],at,cell.Y*32+28);entry.Standing++;}', terrain)
        desert_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('dorstvallei', 'sunwell') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in desert_nodes.items() if name not in drawn_loose}, set())
        desert_loose = [s for s in index['sheets'] if s['file'] == 'loose-desert']
        self.assertEqual(len(desert_loose), 9)
        for sheet in desert_loose:
            original = desert_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('desert', 'loose-desert'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The marsh: bog water and mud as ground, tufts, reed as a standing drawing, the willow as a whole tree, and the loose drawings.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][439:444]], [
            ('terrain:bog', 'marsh', 1, 128, 128), ('terrain:mud', 'marsh', 1, 128, 128), ('terrain:marshtufts', 'marsh', 8, 32, 32), ('objects:reed', 'marsh', 4, 32, 48), ('objects:willow', 'marsh', 4, 48, 64)])
        self.assertIn('Rock=15,Noise=16;', terrain)
        self.assertIn('else if(name=="reed"){Add(art.Reed[cell.AtlasY&3],at,cell.Y*32+28);entry.Standing++;}', terrain)
        self.assertIn('variant>=WillowVariant?Load().Willow:variant>=PineVariant?Load().Pine:Load().Tree', terrain)
        marsh_nodes = {node['file'][:-4]: node for node in world if node['mapId'] == 'kruipmoeras' and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in marsh_nodes.items() if name not in drawn_loose}, set())
        marsh_loose = [s for s in index['sheets'] if s['file'] == 'loose-marsh']
        self.assertEqual(len(marsh_loose), 12)
        for sheet in marsh_loose:
            original = marsh_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('marsh', 'loose-marsh'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The reed vault and the ruins: whole tiles with straight edges, the pillar as a standing drawing, and the loose drawings.
        self.assertEqual([(s['id'], s['file'], s['frames'], s['width'], s['height']) for s in index['sheets'][456:464]], [
            ('objects:vaultfloor0', 'vault', 16, 32, 32), ('objects:vaultfloor1', 'vault', 16, 32, 32), ('objects:vaultfloor2', 'vault', 16, 32, 32), ('objects:vaultfloor3', 'vault', 16, 32, 32),
            ('objects:vaultwall', 'vault', 16, 32, 32), ('objects:vaultface', 'vault', 4, 32, 32), ('objects:vaultcrack', 'vault', 4, 32, 32), ('objects:vaultpillar', 'vault', 2, 32, 48)])
        self.assertIn('static bool IsVaultFloor(string name)=>name=="ruin_floor"||name=="ruin_cracked"||name=="ruin_pillar";', terrain)
        self.assertIn('whole=below=="ruin_wall"||below==""?art.VaultWall[(cell.Y&3)*4+(cell.X&3)]:art.VaultFace[cell.X&3];', terrain)
        vault_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('reedvault', 'ruins') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in vault_nodes.items() if name not in drawn_loose}, set())
        vault_loose = [s for s in index['sheets'] if s['file'] == 'loose-vault']
        self.assertEqual(len(vault_loose), 9)
        for sheet in vault_loose:
            original = vault_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('vault', 'loose-vault'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The temple hall: whole tiles again, only where the temple floor lies; the temple in the village keeps its wall.
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][473:483]], [
            ('objects:templefloor0', 16), ('objects:templefloor1', 16), ('objects:templefloor2', 16), ('objects:templefloor3', 16), ('objects:templetop', 16),
            ('objects:templeface', 4), ('objects:templerune', 4), ('objects:templecarpet', 9), ('objects:templestairs', 1), ('objects:templedoor', 1)])
        self.assertTrue(all((s['file'], s['width'], s['height']) == ('temple', 32, 32) for s in index['sheets'][473:483]))
        self.assertIn('bool hall=Array.IndexOf(names,"temple_floor")>=0;', terrain)
        self.assertIn('if(!hall)whole=art.StoneWall[(cell.X+cell.Y)&1];', terrain)
        temple_nodes = {node['file'][:-4]: node for node in world if node['mapId'] == 'temple' and not node['ground']}
        self.assertEqual([name for name in temple_nodes if name not in drawn_loose], [])
        temple_loose = [s for s in index['sheets'] if s['file'] == 'loose-temple']
        self.assertEqual(len(temple_loose), 3)
        for sheet in temple_loose:
            original = temple_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('temple', 'loose-temple'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The arena and its hall: whole tiles again, only inside; the crowd and the score board keep their captures.
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][486:500]], [
            ('objects:arenasand0', 16), ('objects:arenasand1', 16), ('objects:arenasand2', 16), ('objects:arenasand3', 16), ('objects:arenawood0', 16), ('objects:arenawood1', 16), ('objects:arenawood2', 16),
            ('objects:arenawood3', 16), ('objects:arenatop', 16), ('objects:arenaface', 4), ('objects:arenabench', 4), ('objects:arenagate', 1), ('objects:arenaarch', 1), ('objects:arenacounter', 3)])
        self.assertTrue(all((s['file'], s['width'], s['height']) == ('arena', 32, 32) for s in index['sheets'][486:500]))
        self.assertIn('bool stadium=Array.IndexOf(names,"arena_wall")>=0&&Array.IndexOf(names,"grass")<0;', terrain)
        self.assertIn('else if((hall||stadium||indoor)&&name=="carpet")', terrain)
        arena_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('arena', 'arena_hall') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in arena_nodes.items() if name not in drawn_loose}, set())
        arena_loose = [s for s in index['sheets'] if s['file'] == 'loose-arena']
        self.assertEqual(len(arena_loose), 5)
        for sheet in arena_loose:
            original = arena_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('arena', 'loose-arena'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The depths: whole tiles again, wherever the void floor lies; the crystal stands taller than its tile.
        self.assertEqual([(s['id'], s['frames'], s['height']) for s in index['sheets'][505:513]], [
            ('objects:deepfloor0', 16, 32), ('objects:deepfloor1', 16, 32), ('objects:deepfloor2', 16, 32), ('objects:deepfloor3', 16, 32),
            ('objects:deeptop', 16, 32), ('objects:deepface', 4, 32), ('objects:deeppad', 4, 32), ('objects:deepcrystal', 2, 48)])
        self.assertIn('bool deep=Array.IndexOf(names,"void_floor")>=0;', terrain)
        self.assertIn('else if((hall||deep)&&name=="void_stairs")whole=art.TempleStairs[0];', terrain)
        deep_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('depths1', 'depths2', 'resonance') and not node['ground']}
        self.assertEqual([name for name in deep_nodes if name not in drawn_loose], [])
        deep_loose = [s for s in index['sheets'] if s['file'] == 'loose-depths']
        self.assertEqual(len(deep_loose), 5)
        for sheet in deep_loose:
            original = deep_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('depths', 'loose-depths'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The tidal hollow: whole tiles again, wherever the wet stone lies; two strips lie on the sea under a floor and under a wall.
        self.assertEqual([(s['id'], s['frames'], s['height']) for s in index['sheets'][518:526]], [
            ('objects:tidalfloor0', 16, 32), ('objects:tidalfloor1', 16, 32), ('objects:tidalfloor2', 16, 32), ('objects:tidalfloor3', 16, 32),
            ('objects:tidaltop', 16, 32), ('objects:tidalface', 4, 32), ('objects:tidalquay', 4, 32), ('objects:tidalwash', 4, 32)])
        self.assertIn('bool tidal=Array.IndexOf(names,"ad_wetstone")>=0;', terrain)
        self.assertIn('(over=="ad_wetstone"?art.TidalQuay:art.TidalWash)[cell.X&3]', terrain)
        self.assertTrue((art / 'tidal.bytes').read_bytes().startswith(b'\x89PNG'))
        # The rooms: whole tiles again, wherever the timber wall stands; the plank floor is that of the arena hall.
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][526:537]], [
            ('objects:indoorparquet0', 16), ('objects:indoorparquet1', 16), ('objects:indoorparquet2', 16), ('objects:indoorparquet3', 16), ('objects:indoortop', 16), ('objects:indoorface', 4),
            ('objects:indoorshelf', 4), ('objects:indoorrug', 9), ('objects:indoormat', 2), ('objects:indoorbed', 2), ('objects:indoorcounter', 3)])
        self.assertIn('bool indoor=Array.IndexOf(names,"wood_wall")>=0,study=Array.IndexOf(names,"meer_bibvloer")>=0;', terrain)
        self.assertIn('whole=(study?art.IndoorParquet:art.ArenaWood)[shade*16+(cell.Y&3)*4+(cell.X&3)];', terrain)
        indoor_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('smithy', 'player_home', 'library', 'inn', 'coast_workshop', 'shop', 'fisher_hut') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in indoor_nodes.items() if name not in drawn_loose}, set())
        indoor_loose = [s for s in index['sheets'] if s['file'] == 'loose-indoor']
        self.assertEqual(len(indoor_loose), 24)
        for sheet in indoor_loose:
            original = indoor_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('indoor', 'loose-indoor'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The dew wood, the mist garden, the watch yard and the lake: the lake's beach is the sand of the coast; reeds, posts and lilies stand in its water.
        self.assertEqual([(s['id'], s['frames'], s['height']) for s in index['sheets'][561:563]], [('objects:lakepost', 2, 48), ('objects:lakelily', 4, 32)])
        self.assertIn('name=="ce_sand"||name=="meer_sand"?Sand:', terrain)
        self.assertIn('name=="water"||name=="meer_reeds"||name=="meer_paal"||name=="meer_lelie"?Water:', terrain)
        dew_nodes = {node['file'][:-4]: node for node in world if node['mapId'] in ('dauwbos', 'mistgarden', 'watchyard', 'lake') and not node['ground']}
        self.assertEqual({node['script'].split('/')[-1] for name, node in dew_nodes.items() if name not in drawn_loose}, set())
        dew_loose = [s for s in index['sheets'] if s['file'] == 'loose-dew']
        self.assertEqual(len(dew_loose), 23)
        for sheet in dew_loose:
            original = dew_nodes[sheet['id'].split(':', 1)[1]]
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotX'], sheet['pivotY']), (original['width'], original['height'], 1, 0.0, 1.0))
        for name in ('lake', 'loose-dew'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The leftovers: 41 loose drawings. A figure is taller than its original; its pivot marks where the corner of the original lies.
        rest_loose = [s for s in index['sheets'] if s['file'] == 'loose-rest']
        self.assertEqual((len(rest_loose), index['sheets'].index(rest_loose[0])), (41, 586))
        rest_nodes = {node['file'][:-4]: node for node in world}
        figures = 0
        for sheet in rest_loose:
            original = rest_nodes[sheet['id'].split(':', 1)[1]]
            if sheet['pivotX'] == 0:
                self.assertEqual((sheet['width'], sheet['height'], sheet['frames'], sheet['pivotY']), (original['width'], original['height'], 1, 1.0))
                continue
            figures += 1
            self.assertIn(original['script'].split('/')[-1], ('memory_actor.gd', 'supper_actor.gd', 'coast_resident.gd'))
            self.assertEqual((sheet['height'], sheet['frames']), (original['height'] + 14, 1))
            self.assertGreaterEqual(sheet['width'], original['width'] + 4)
            self.assertAlmostEqual(sheet['pivotX'] * sheet['width'], 4)
            self.assertAlmostEqual((1 - sheet['pivotY']) * sheet['height'], 14)
        self.assertEqual(figures, 16)
        # What is still old among the standing things: only the crowd and the board of the arena (the two village workers walk as new figures).
        self.assertEqual({node['script'].split('/')[-1] for name, node in rest_nodes.items() if not node['ground'] and name not in drawn_loose}, {'village_actor.gd'})
        # The last leftovers: the crowd of the arena is one tall picture of new figures; fifteen others are the original brought to the palette.
        last_loose = [s for s in index['sheets'] if s['file'] == 'loose-last']
        self.assertEqual((len(last_loose), index['sheets'].index(last_loose[0])), (16, 627))
        crowds = [s for s in last_loose if s['pivotX'] != 0]
        self.assertEqual([rest_nodes[s['id'].split(':', 1)[1]]['script'].split('/')[-1] for s in crowds], ['arena_crowd.gd'])
        for sheet in last_loose:
            original = rest_nodes[sheet['id'].split(':', 1)[1]]
            extra = (8, 14) if sheet in crowds else (0, 0)
            self.assertEqual((sheet['width'], sheet['height'], sheet['frames']), (original['width'] + extra[0], original['height'] + extra[1], 1))
        # Nothing captured is still old (0.75): the water marks are empty pictures (the water moves in code), the tide cove, the ridge pass,
        # the reed vault and the yard marks are redrawn, the steam peak's springs are cut out, and the coast overlays became animated stamps.
        self.assertEqual({node['script'].split('/')[-1] for name, node in rest_nodes.items() if node['ground'] and name not in drawn_loose}, set())
        # The art of 0.75 is appended after the UI: new picture files of 1x art at 32 per tile, PNG data with a .meta each.
        clean = index['sheets'][700:]
        clean_files = ('grass-region', 'objects-clean', 'loose-clean', 'home', 'garden', 'yard', 'people-memory', 'supper', 'coast-stamps')
        self.assertEqual((len(clean), sum(s['frames'] for s in clean)), (193, 1023))
        self.assertEqual(sorted({s['file'] for s in clean}), sorted(clean_files))
        self.assertTrue(all(s['pixelsPerUnit'] == 32 for s in clean))
        self.assertEqual(sum(1 for s in index['sheets'] if s['file'] in clean_files), len(clean))
        for name in clean_files:
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
            self.assertIn('guid: ', (art / (name + '.bytes.meta')).read_text(encoding='utf-8'))
        clean_ids = {s['id']: s for s in clean}
        roles = ('miner', 'gardener', 'hearth', 'lamplighter', 'carrier', 'caravan', 'reader', 'courier')
        self.assertEqual(sorted(i for i in clean_ids if i.startswith('people:wm_')), sorted(['people:wm_%s:%s:%s' % (r, v, p) for r in roles for v in ('down', 'up', 'left') for p in ('idle', 'walk', 'tool')] + ['people:wm_gardener:%s:tool_rest' % v for v in ('down', 'up', 'left')]))
        self.assertTrue(all((s['width'], s['height'], s['pivotY']) == (64, 96, 0.0625) for i, s in clean_ids.items() if i.startswith('people:wm_')))
        self.assertEqual([clean_ids[i]['frames'] for i in ('objects:waterfall', 'foe:depths_pillar', 'yard:path', 'yard:fence', 'garden:channel_dry', 'garden:apple_crown', 'supper:stove', 'coast:wave_side', 'objects:ra_pennant')], [8, 2, 48, 6, 16, 5, 2, 8, 9])
        self.assertEqual({s['file'] for i, s in clean_ids.items() if i.startswith('terrain:')}, {'grass-region'})
        coast_captures = {name for name, node in rest_nodes.items() if node['script'].split('/')[-1] in ('coast_scenery.gd', 'coastal_region_scenery.gd')}
        self.assertEqual(len(coast_captures), 10)
        self.assertTrue(all((clean_ids['loose:' + name]['width'], clean_ids['loose:' + name]['height']) == (1, 1) for name in coast_captures))
        # A redrawn capture at 1x is exactly as large as the capture, or cut out of it (the steam peak's springs).
        for i, s in clean_ids.items():
            if i.startswith('loose:node-') and s['width'] > 1:
                original = rest_nodes[i[6:]]
                self.assertLessEqual((s['width'], s['height']), (original['width'], original['height']))
                self.assertEqual(s['frames'], 1)
        self.assertTrue((art / 'icons.bytes').read_bytes().startswith(b'\x89PNG'))
        # The steam peak and the sun cleft: new tiles lay under one large old picture. The peak's makes way for nothing, the cleft's for its awnings, cut out.
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][643:645]], [('objects:peakface', 8), ('objects:peakstairs', 2)])
        peak_loose = [s for s in index['sheets'] if s['file'] == 'loose-peak']
        self.assertEqual(sorted((rest_nodes[s['id'].split(':', 1)[1]]['mapId'], s['width'] == 1, s['pivotX'] < 0) for s in peak_loose), [('steampeak', True, False), ('sunwell', False, True), ('sunwell', False, True)])
        self.assertEqual({name for name, node in rest_nodes.items() if node['ground'] and node['mapId'] in ('steampeak', 'sunwell') and name not in drawn_loose and not node['script'].endswith('/water_scenery.gd')}, set())
        self.assertIn('if(snowy&&name=="cave_wall")', terrain)
        self.assertIn('art.PeakStairs[cell.Y&1]', terrain)
        for name in ('peak', 'loose-peak'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # What the hero holds: a sword sheet per weapon (the swing and the combo) and the bow, each in 24 directions.
        self.assertEqual([(s['id'], s['frames']) for s in index['sheets'][648:659]], [('hand:sword:%s:%s' % (w, c), 24) for w in ('wood', 'iron', 'crystal', 'star') for c in ('false', 'true')] + [('hand:bow:' + s, 24) for s in ('back', 'rest', 'forward')])
        combat_art = (ROOT / 'unity/Assets/BlueMapCombat/Runtime/Presentation/PlayerCombatPresentation.cs').read_text(encoding='utf-8')
        self.assertIn('renderer.transform.localRotation=Quaternion.identity', combat_art)
        self.assertIn('if(p.AttackTimer>0&&PixelSword=="")Draw(sword,', combat_art)
        # The arm aims: a picture of the sword or the bow holds the arm from its middle on, and the game lays that middle on the shoulder of the hero's acting frame.
        self.assertIn('if(PixelGrip.HasValue)renderer.transform.localPosition=new Vector3(Mathf.Round(PixelGrip.Value.x*32)/32,Mathf.Round(PixelGrip.Value.y*32)/32,0);', combat_art)
        hero_world = (ROOT / 'unity/Assets/BlueMapPlayer/Runtime/World/PlayerWorld.cs').read_text(encoding='utf-8')
        # Style 2: the shoulder, the density and the feet come from the wardrobe index.
        self.assertIn('if(heroWardrobe.TryShoulder(HeroViews[view],out var shoulder)){x=shoulder.x;y=shoulder.y;density=heroWardrobe.PixelsPerUnit;', hero_world)
        self.assertIn('if(view<2&&aim.x<0)actor.flipX=true;', hero_world)
        self.assertEqual([s['width'] for s in index['sheets'][648:659]], [91, 91, 99, 99, 111, 111, 119, 119, 56, 56, 56])
        for name in ('hand-wood', 'hand-iron', 'hand-crystal', 'hand-star', 'hand-bow'):
            self.assertTrue((art / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        # The icons: a row of 16-pixel icons per original sheet (1x, as large as the original); menus and pickups show them while the new look is on.
        icon_rows = index['sheets'][667:689]
        self.assertEqual((len(icon_rows), sum(s['frames'] for s in icon_rows), {s['file'] for s in icon_rows}, {s['width'] for s in icon_rows}), (22, 227, {'icons'}, {16}))
        self.assertEqual([s['frames'] for s in icon_rows if s['id'] in ('icon:items', 'icon:items_beroepen', 'icon:items_equipment', 'icon:heart')], [1, 14, 65, 10])
        self.assertTrue((art / 'icons.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertIn('PixelIcons.Draw(model.ItemSheet(id), model.ItemIcon(id), rect)', (ROOT / 'unity/Assets/BlueMapInventory/Runtime/UI/InventoryPanel.cs').read_text(encoding='utf-8'))
        self.assertIn('PixelIcons.Draw(model.Inventory.ItemSheet(id),model.Inventory.ItemIcon(id),rect)', (ROOT / 'unity/Assets/BlueMapProgression/Runtime/UI/ProgressionPanel.cs').read_text(encoding='utf-8'))
        # Style-2 UI (0.73): the whole-number enlargement is now taken on the ui-px grid of the screen.
        self.assertIn('int times=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(px.width/(w*u),px.height/(h*u))+.001f));', (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelIcons.cs').read_text(encoding='utf-8'))
        # What flies: one sheet of 32-pixel frames; what has a direction in 24 directions, never turned.
        self.assertEqual([(s['id'], s['frames'], s['file'], s['width']) for s in index['sheets'][659:667]], [(n, f, 'shots', 32) for n, f in (('shot:arrow', 24), ('shot:bolt', 24), ('shot:shard', 24), ('shot:shard:lit', 24), ('shot:thorn', 24), ('shot:rock', 8), ('shot:slime', 4), ('shot:orb', 4))])
        self.assertTrue((art / 'shots.bytes').read_bytes().startswith(b'\x89PNG'))
        shot_art = (ROOT / 'unity/Assets/BlueMapCombat/Runtime/Encounter/EncounterPresentation.cs').read_text(encoding='utf-8')
        self.assertIn('if(!Shot(p,angle,alpha))Image(p.Id,Sheet(sheet,frame,0)', shot_art)
        self.assertIn('if(!Shot(p,heading,1))Image(p.Id,Thorn()', shot_art)
        self.assertIn('node.localRotation=Quaternion.identity;', shot_art)
        # The effects: lines painted on the pixel grid in colours of the palette; sparks on the grid.
        pixel_lines = (ROOT / 'unity/Assets/BlueMapCompletion/Runtime/Style/PixelLines.cs').read_text(encoding='utf-8')
        self.assertEqual(len(set(__import__('re').findall(r'"([0-9a-f]{6})"', pixel_lines))), 69)
        self.assertIn('if(stroke.Faint&&((x+left+y+bottom)&1)!=0)continue;', pixel_lines)
        encounter_art = (ROOT / 'unity/Assets/BlueMapCombat/Runtime/Encounter/EncounterPresentation.cs').read_text(encoding='utf-8')
        self.assertIn('pixelLines.Add(points,color,width/32,order<0);if(warning)WarningCount++;return;', encounter_art)
        self.assertIn('pixelLines.Add(points,color,width/32,false);return;', combat_art)
        self.assertIn('if(PixelPictureActive){if(colour.a<.2f)return;colour=PixelLines.Snap(colour);', (ROOT / 'unity/Assets/BlueMapRoute/Runtime/Session/FeelRouteController.cs').read_text(encoding='utf-8'))
        # The hero's wardrobe: sheets without colour, laid together in the game (body, hair, hat) and painted with what the player wears.
        looks = art.parent / 'BlueMapHeroLooks'
        wardrobe = json.loads((looks / 'index.json').read_text(encoding='utf-8'))
        self.assertEqual((len(wardrobe['sheets']), wardrobe['slots'], len(wardrobe['palette']), wardrobe['tones']), (33, ['tuniek', 'broek', 'haar', 'mantel', 'sjaal', 'hoed'], 114, 30))
        # Style 2: made in Blender, 32 pixels per tile, the shoulder of the arm that strikes per direction.
        self.assertEqual((wardrobe['style'], wardrobe['pixelsPerUnit'], wardrobe['pivotY'], sorted(wardrobe['shoulders'])), (2, 32, 0.0625, ['down', 'left', 'up']))
        self.assertEqual((len(wardrobe['shapes']), set(wardrobe['styles'].values()) == set(wardrobe['shapes']), wardrobe['styles']['zijvlecht'], wardrobe['styles']['afro'], wardrobe['covers']), (13, True, 'vlecht', 'krullen', 157))
        hair_ids = set()
        for catalog in ('hair_m', 'hair_v'):
            hair_ids |= {i[2:] for i in __import__('re').findall(r'"value": "id"\s*\},\s*\{\s*"kind": "string",\s*"value": "([^"]+)"', (ROOT / 'migration/portable/catalogs' / (catalog + '.json')).read_text(encoding='utf-8'))}
        self.assertEqual(hair_ids, set(wardrobe['styles']))
        self.assertEqual(sorted(p.name[:-6] for p in looks.glob('*.bytes')), sorted(wardrobe['sheets']))
        for name in ('body-own', 'body-23', 'hair-vlecht', 'hat-4'):
            self.assertTrue((looks / (name + '.bytes')).read_bytes().startswith(b'\x89PNG'))
        wardrobe_code = (ROOT / 'unity/Assets/BlueMapRoute/Runtime/Presentation/HeroWardrobe.cs').read_text(encoding='utf-8')
        self.assertIn('pixel.g*ramp.Length/tones', wardrobe_code)
        self.assertIn('if(cover!=null&&cover[i].a!=0)pixels[i]=cover[i];else if(locks!=null&&locks[i].a!=0)pixels[i]=locks[i];', wardrobe_code)
        self.assertIn('if(count<=covers)continue;', wardrobe_code)
        self.assertIn('heroWardrobe.Show(routeAppearance.Wears(Session.State))', (ROOT / 'unity/Assets/BlueMapPlayer/Runtime/World/PlayerWorld.cs').read_text(encoding='utf-8'))
        self.assertTrue((art / 'loose-last.bytes').read_bytes().startswith(b'\x89PNG'))
        presentation = (ROOT / 'unity/Assets/BlueMapRoute/Runtime/Presentation/RouteSourcePresentation.cs').read_text(encoding='utf-8')
        self.assertNotIn('New picture is', presentation)
        # 0.75: the last originals in play are style 2 too (chests, waterfall, coast stamps, memory residents), and villagers face the way they walk.
        for pin in ('body.flipX=direction==2;', 'private const string WaterfallFrames="objects:waterfall";', 'private const string StockChestOpenLoose="loose:stock_chest_open";',
                    'if(CoastScript(art.Script))CoastStamp(art);', 'private static readonly string[] MemoryRoles={"miner","gardener","hearth","lamplighter","carrier","caravan","reader","courier"};',
                    'public int PixelLoose=>capturedLoose+MovingLoose();', 'Debug.Log("Route gate drawn by AddGate: map="'):
            self.assertIn(pin, presentation)
        self.assertIn('public const string PillarArt="depths_pillar";', shot_art)
        self.assertIn('public const int PixelsPerUnit=32,Largest=2048,', pixel_lines)
        self.assertTrue((art / 'loose-rest.bytes').read_bytes().startswith(b'\x89PNG'))
        self.assertIn('else if(name=="stone")whole=art.RuinWall[', terrain)
        # A cave mouth stands on the ground beside it: grass in the open, the cave floor inside a cave.
        self.assertIn('if(Beside(Grass))ranks[i]=Grass;else if(Beside(Cave))ranks[i]=Cave;', terrain)
        style = (ROOT / 'unity/Assets/BlueMapRoute/Runtime/Session/StyleRouteController.cs').read_text(encoding='utf-8')
        # Style 2 with the warm look and the lines is always on, also in automated runs.
        self.assertIn('public bool StyleEnabled=>true;', style)
        probe = (ROOT / 'unity/Assets/BlueMapProbe/Runtime/Phase2Probe.cs').read_text(encoding='utf-8')
        # A test never reads or changes the settings the player chose.
        self.assertIn('GameSettings.MemoryOnly = true;', probe.split('private void Awake()')[1].split('private IEnumerator Start()')[0])
        combat = (ROOT / 'unity/Assets/BlueMapRoute/Runtime/Session/CombatRouteController.cs').read_text(encoding='utf-8')
        # The effects hang on the real combat events, not only on the calls the proof makes itself.
        self.assertIn('Encounter.HitApplied+=FeelHit;Encounter.EnemyDied+=FeelEnemyDied;Combat.PlayerDamaged+=FeelPlayerDamaged;', combat)
        self.assertEqual((package.player_name({'phase': 23}), package.player_name({'phase': 24})), ('BlueMapUnityProbe', 'BlueMapQuest'))

    def test_godot_loaded_every_save_unity_wrote(self) -> None:
        source = json.loads((ROOT / completion.SAVE_ORACLE).read_text(encoding='utf-8'))
        self.assertEqual([row['id'] for row in self.oracle['cases']], [case['id'] for case in source['cases']])
        for row in self.oracle['cases']:
            self.assertTrue(row['godotAccepted'] and row['godotStateEqualsOriginal'], row['id'])
            self.assertEqual(len(row['sha256']), 64)
        self.assertEqual((ROOT / completion.ORACLE_RESOURCE).read_bytes().replace(b'\r\n', b'\n'),
                         (ROOT / completion.ORACLE).read_bytes().replace(b'\r\n', b'\n'))

    def test_a_refused_return_fails_closed(self) -> None:
        changed = copy.deepcopy(self.oracle)
        changed['cases'][3]['godotStateEqualsOriginal'] = False
        target = ROOT / completion.ORACLE
        original = target.read_bytes()
        try:
            target.write_bytes(json.dumps(changed).encode('utf-8'))
            with self.assertRaises(completion.CompletionDataError):
                completion.oracle(ROOT)
        finally:
            target.write_bytes(original)
        self.assertEqual(completion.check(ROOT), self.contract)

    def test_the_exporter_never_writes_into_a_godot_folder(self) -> None:
        exporter = (ROOT / completion.ASSETS / 'Runtime/Export/LegacyProfileExporter.cs').read_text(encoding='utf-8')
        self.assertIn('PersistencePaths.Disjoint(PersistencePaths.LegacyDefault, target)', exporter)
        self.assertIn('FileMode.CreateNew', exporter)
        self.assertNotIn('FileMode.Create,', exporter)
        self.assertNotIn('File.WriteAllBytes', exporter)
        save = (ROOT / completion.ASSETS / 'Runtime/Export/LegacySaveExporter.cs').read_text(encoding='utf-8')
        self.assertNotIn('System.IO', save)  # builds bytes in memory only

    def test_new_game_plus_keeps_the_original_numbers(self) -> None:
        completion.validate_rules(ROOT)
        combat = (ROOT / 'unity/Assets/BlueMapCombat/Runtime/Model/CombatModel.cs').read_text(encoding='utf-8')
        self.assertIn('Math.Ceiling(hp*(1+.5*State.Get("ng_plus").AsInt64()))', combat)

    def test_all_86_suites_have_a_place(self) -> None:
        rows = completion.suites(ROOT)
        self.assertEqual(len(rows), 86)
        self.assertEqual(len({row['suite'] for row in rows}), 86)
        guide = (ROOT / completion.COVERAGE).read_text(encoding='utf-8')
        for row in rows:
            self.assertIn('`' + row['suite'] + '`', guide)
        self.assertIn('leeswijzer', guide)

    def test_frame_budget_and_session_are_enforced(self) -> None:
        identity = {'phase': 22}
        names = sorted(package.COMPLETION_DETAIL_CHECKS)
        good = {'schemaVersion': 1, 'identity': identity, 'success': True, 'gameSaveAccessed': False,
                'checks': [{'name': name, 'passed': True} for name in names],
                'frameMaps': ['a', 'b', 'c', 'd', 'e'], 'frameAverageMs': [5.0] * 5, 'frameSlowestMs': [9.0] * 5,
                'sessionMaps': 37, 'sessionSimulatedMinutes': 12.3, 'sessionErrors': 0, 'sessionMemoryGrowthMb': 4.0}
        package.validate_completion(good, identity)
        with self.assertRaises(package.PackageError):
            package.validate_completion(dict(good, identity={'phase': 23}), {'phase': 23})
        finished = dict(good, identity={'phase': 23}, checks=good['checks'] + [{'name': name, 'passed': True} for name in sorted(package.FINISH_DETAIL_CHECKS)])
        package.validate_completion(finished, {'phase': 23})
        for key, value in (('frameAverageMs', [5.0, 5.0, 5.0, 5.0, 40.0]), ('sessionMaps', 36), ('sessionErrors', 1),
                           ('sessionSimulatedMinutes', 2.0), ('sessionMemoryGrowthMb', 500.0)):
            bad = dict(good, **{key: value})
            with self.assertRaises(package.PackageError, msg=key):
                package.validate_completion(bad, identity)


if __name__ == '__main__':
    unittest.main()
