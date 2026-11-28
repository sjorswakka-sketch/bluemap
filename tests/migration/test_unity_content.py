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


class UnityContentTests(unittest.TestCase):
    def test_shipped_file_is_sound(self) -> None:
        summary = content.check(ROOT)
        self.assertEqual(summary['originalItems'], 226)

    def test_a_new_item_with_english_text_is_accepted(self) -> None:
        summary = content.check(ROOT, document(items={'ext_proefmunt': {'name': 'Proefmunt', 'desc': 'Alleen een test.', 'icon': 2}},
                                               translations={'Proefmunt': 'Test token', 'Alleen een test.': 'Only a test.'}))
        self.assertEqual((summary['items'], summary['translations']), (1, 2))

    def test_original_content_cannot_be_replaced(self) -> None:
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(items={'potion': {'name': 'Nep', 'icon': 1}}, translations={'Nep': 'Fake'}))

    def test_text_without_english_is_refused(self) -> None:
        with self.assertRaises(content.ContentError):
            content.check(ROOT, document(items={'ext_iets': {'name': 'Iets zonder vertaling', 'icon': 1}}))

    def test_unknown_sections_fields_and_ids_are_refused(self) -> None:
        for bad in (document(quests={}), {'schema': 'other'}, document(items={'Ext Item': {'name': 'Dag', 'icon': 1}}),
                    document(items={'ext_a': {'name': 'Dag', 'icon': 1, 'damage': 99}}), document(items={'ext_a': {'name': 'Dag'}}),
                    document(translations={'Dag': ''})):
            with self.assertRaises(content.ContentError):
                content.check(ROOT, bad)

    def test_the_game_reads_the_same_rules(self) -> None:
        source = (ROOT / 'unity/Assets/BlueMapExtensions/Runtime/ContentExtensions.cs').read_text(encoding='utf-8')
        self.assertIn('"' + content.SCHEMA + '"', source)
        self.assertIn('An extension may not replace original content', source)
        inventory = (ROOT / 'unity/Assets/BlueMapInventory/Runtime/Model/InventoryModel.cs').read_text(encoding='utf-8')
        self.assertIn('ContentExtensions.Merge("items"', inventory)


if __name__ == '__main__':
    unittest.main()
