"""Guards for Unity-owned content: it is added on top of the original catalogs and can never replace them."""
from __future__ import annotations

from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))

import unity_content as content  # noqa: E402


def document(**sections):
    return {'schema': content.SCHEMA, **sections}


STORY = dict(
    dialogues={'ext_vraag': {'speaker': 'Oudste Bram', 'lines': ['Proefvraag.'],
                             'choices': [{'text': 'Ik doe het.', 'do': [['start_quest', 'ext_proef']], 'next': 'ext_dank'}, {'text': 'Nu niet.'}]},
               'ext_dank': {'speaker': 'Oudste Bram', 'lines': ['Proefdank.'], 'do': [['set_flag', 'ext_begonnen']], 'next': 'bram_done'}},
    quests={'ext_proef': {'title': 'Proefopdracht', 'steps': [{'text': 'Proefstap een.', 'advance_if': [['flag', 'ext_stap']]}, {'text': 'Proefstap twee.'}]}},
    npcRules={'bram': [{'if': [['quest', 'main', 'done']], 'talk': 'ext_vraag'}]},
    translations={'Proefvraag.': 'Test question.', 'Ik doe het.': 'I will.', 'Nu niet.': 'Not now.', 'Proefdank.': 'Test thanks.',
                  'Proefopdracht': 'Test quest', 'Proefstap een.': 'Step one.', 'Proefstap twee.': 'Step two.'})


class UnityContentTests(unittest.TestCase):
    def test_shipped_file_is_sound(self) -> None:
        summary = content.check(ROOT)
        self.assertEqual((summary['originalItems'], summary['originalDialogues'], summary['originalQuests']), (226, 244, 33))

    def test_a_new_item_with_english_text_is_accepted(self) -> None:
        summary = content.check(ROOT, document(items={'ext_proefmunt': {'name': 'Proefmunt', 'desc': 'Alleen een test.', 'icon': 2}},
                                               translations={'Proefmunt': 'Test token', 'Alleen een test.': 'Only a test.'}))
        self.assertEqual((summary['items'], summary['translations']), (1, 2))

    def test_a_new_talk_dialogue_and_quest_are_accepted(self) -> None:
        summary = content.check(ROOT, document(**STORY))
        self.assertEqual((summary['dialogues'], summary['quests'], summary['talks']), (2, 1, 1))

    def test_original_content_cannot_be_replaced(self) -> None:
        for bad in (document(items={'potion': {'name': 'Nep', 'icon': 1}}, translations={'Nep': 'Fake'}),
                    document(dialogues={'bram_intro': {'lines': ['Dag']}}),
                    document(quests={'main': {'title': 'Dag', 'steps': [{'text': 'Dag'}]}})):
            with self.assertRaises(content.ContentError):
                content.check(ROOT, bad)

    def test_a_talk_without_condition_would_take_over_and_is_refused(self) -> None:
        for rule in ({'talk': 'bram_done'}, {'if': [], 'talk': 'bram_done'}, {'if': [['flag', 'x']], 'talk': 'bestaat_niet'},
                     {'if': [['onbekend', 'x']], 'talk': 'bram_done'}):
            with self.assertRaises(content.ContentError):
                content.check(ROOT, document(npcRules={'bram': [rule]}))
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(npcRules={'niemand': [{'if': [['flag', 'x']], 'talk': 'bram_done'}]}))

    def test_story_references_conditions_and_actions_must_exist(self) -> None:
        def changed(**change):
            story = {key: dict(value) for key, value in STORY.items()}
            story['dialogues'] = {key: dict(value) for key, value in STORY['dialogues'].items()}
            story['dialogues']['ext_dank'].update(change)
            return document(**story)
        for bad in (changed(next='bestaat_niet'), changed(do=[['tover', 'x']]), changed(lines=[]), changed(kleur='rood')):
            with self.assertRaises(content.ContentError):
                content.check(ROOT, bad)
        story = dict(STORY, quests={'ext_proef': {'title': 'Proefopdracht', 'steps': [{'text': 'Proefstap een.', 'advance_if': [['onbekend']]}]}})
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(**story))

    def test_text_without_english_is_refused(self) -> None:
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(items={'ext_iets': {'name': 'Iets zonder vertaling', 'icon': 1}}))
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(**dict(STORY, translations={})))

    def test_unknown_sections_fields_and_ids_are_refused(self) -> None:
        for bad in (document(maps={}), {'schema': 'other'}, document(items={'Ext Item': {'name': 'Dag', 'icon': 1}}),
                    document(items={'ext_a': {'name': 'Dag', 'icon': 1, 'damage': 99}}), document(items={'ext_a': {'name': 'Dag'}}),
                    document(translations={'Dag': ''})):
            with self.assertRaises(content.ContentError):
                content.check(ROOT, bad)

    def test_the_game_reads_the_same_rules(self) -> None:
        source = (ROOT / 'unity/Assets/BlueMapExtensions/Runtime/ContentExtensions.cs').read_text(encoding='utf-8')
        self.assertIn('"' + content.SCHEMA + '"', source)
        self.assertIn('An extension may not replace original content', source)
        self.assertIn('An extension talk needs a condition and a dialogue', source)
        for name in content.CATALOGS:
            self.assertIn('"' + name + '"', source)
        inventory = (ROOT / 'unity/Assets/BlueMapInventory/Runtime/Model/InventoryModel.cs').read_text(encoding='utf-8')
        self.assertIn('ContentExtensions.Merge("items"', inventory)
        story = (ROOT / 'unity/Assets/BlueMapStory/Runtime/Model/StoryModel.cs').read_text(encoding='utf-8')
        self.assertIn('Catalogs=>ContentExtensions.MergeStory(catalogs);', story)


if __name__ == '__main__':
    unittest.main()
