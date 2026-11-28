#!/usr/bin/env python3
"""Check the Unity-owned content file against the original catalogs.

The catalogs taken over from Godot stay exactly as recorded. New content lives in
unity/Assets/BlueMapExtensions/Runtime/Resources/BlueMapExtensions.json and is added on top when the game reads a
catalog. This check keeps that file sound: known sections only, ids that do not collide with original content, and an
English text for every Dutch text the player will see.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
EXTENSIONS = 'unity/Assets/BlueMapExtensions/Runtime/Resources/BlueMapExtensions.json'
ORIGINAL_ITEMS = 'unity/Assets/BlueMapInventory/Runtime/Model/Resources/BlueMapInventoryOracle.json'
SCHEMA = 'bluemap.unity.extensions.v1'
CATALOGS = ('items',)
ITEM_FIELDS = {'name', 'desc', 'icon', 'sheet', 'type', 'price', 'heal'}


class ContentError(ValueError):
    pass


def require(condition, message):
    if not condition:
        raise ContentError(message)


def original_translations(root: Path) -> set[str]:
    text = (root / 'translations/en.po').read_text(encoding='utf-8')
    return {match.encode('utf-8').decode('unicode_escape').encode('latin-1').decode('utf-8') if '\\' in match else match
            for match in re.findall(r'^msgid "((?:[^"\\]|\\.)*)"', text, re.M)}


def check(root: Path = ROOT, document: dict | None = None) -> dict:
    if document is None:
        document = json.loads((root / EXTENSIONS).read_text(encoding='utf-8'))
    require(isinstance(document, dict) and document.get('schema') == SCHEMA, 'Unknown extension file')
    for key, value in document.items():
        if key in ('schema', 'note'):
            continue
        require(key == 'translations' or key in CATALOGS, 'This kind of content cannot be extended yet: ' + key)
        require(isinstance(value, dict), 'Extension section must be a dictionary: ' + key)
    originals = json.loads((root / ORIGINAL_ITEMS).read_text(encoding='utf-8'))['catalogs']['items']
    require(len(originals) == 226, 'The original item catalog changed')
    translations = document.get('translations', {})
    for source, text in translations.items():
        require(isinstance(text, str) and text and source, 'Extension translation is empty: ' + source)
    known = original_translations(root)
    items = document.get('items', {})
    for item_id, item in items.items():
        require(re.fullmatch(r'[a-z0-9_]+', item_id) is not None, 'Item id must be lower case letters, digits and underscores: ' + item_id)
        require(item_id not in originals, 'An extension may not replace original content: items/' + item_id)
        require(isinstance(item, dict) and set(item) <= ITEM_FIELDS, 'Unknown item field in ' + item_id)
        require(isinstance(item.get('name'), str) and item['name'], 'Item needs a name: ' + item_id)
        require(type(item.get('icon')) is int and item['icon'] >= 0, 'Item needs an icon number: ' + item_id)
        for field in ('name', 'desc'):
            text = item.get(field, '')
            require(not text or text in translations or text in known, 'No English text for ' + item_id + '.' + field)
    return {'items': len(items), 'translations': len(translations), 'originalItems': len(originals)}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', required=True)
    parser.add_argument('--report', type=Path)
    args = parser.parse_args()
    try:
        summary = check()
    except (ContentError, OSError, KeyError, ValueError) as error:
        print('UNITY CONTENT FAILED:', error, file=sys.stderr)
        return 1
    if args.report:
        args.report.write_bytes((json.dumps({'schema': 1, 'success': True, **summary}, indent=1, sort_keys=True) + '\n').encode('utf-8'))
    print(f"UNITY CONTENT OK: {summary['items']} own items and {summary['translations']} own texts on top of {summary['originalItems']} original items")
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
