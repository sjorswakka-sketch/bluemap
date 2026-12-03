#!/usr/bin/env python3
"""Check the Unity-owned content file against the original catalogs.

The catalogs taken over from Godot stay exactly as recorded. New content lives in
unity/Assets/BlueMapExtensions/Runtime/Resources/BlueMapExtensions.json and is added on top when the game reads a
catalog: items, dialogues, quests and extra talks for people who already live in the world. This check keeps that file
sound: known sections only, ids that do not collide with original content, references that exist, conditions and
actions the game knows, and an English text for every Dutch text the player will see.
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
ORIGINAL_STORY = 'unity/Assets/BlueMapStory/Runtime/Model/Resources/BlueMapStoryCatalog.json'
SCHEMA = 'bluemap.unity.extensions.v1'
CATALOGS = ('items', 'dialogues', 'quests')
NPC_RULES = 'npcRules'
ITEM_FIELDS = {'name', 'desc', 'icon', 'sheet', 'type', 'price', 'heal'}
DIALOGUE_FIELDS = {'speaker', 'lines', 'next', 'choices', 'do', 'branch'}
CHOICE_FIELDS = {'text', 'do', 'next', 'if'}


class ContentError(ValueError):
    pass


def require(condition, message):
    if not condition:
        raise ContentError(message)


def ordered(value):
    """The story catalog keeps the order of the original dictionaries; here only the content matters."""
    if isinstance(value, dict) and '$dict' in value:
        return {key: ordered(child) for key, child in value['$dict']}
    if isinstance(value, list):
        return [ordered(child) for child in value]
    return value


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
        require(key in ('translations', NPC_RULES) or key in CATALOGS, 'This kind of content cannot be extended yet: ' + key)
        require(isinstance(value, dict), 'Extension section must be a dictionary: ' + key)
        if key != 'translations':
            for name in value:
                require(re.fullmatch(r'[a-z0-9_]+', name) is not None, 'Id must be lower case letters, digits and underscores: ' + key + '/' + name)
    original_items = json.loads((root / ORIGINAL_ITEMS).read_text(encoding='utf-8'))['catalogs']['items']
    story = ordered(json.loads((root / ORIGINAL_STORY).read_text(encoding='utf-8'))['catalogsOrdered'])
    require(len(original_items) == 226 and len(story['quests']) == 33 and len(story['dialogues']) == 244 and len(story['npcs']) == 35,
            'The original catalogs changed')
    conditions, actions = set(story['conditionNames']), set(story['actionNames'])
    translations = document.get('translations', {})
    for source, text in translations.items():
        require(isinstance(text, str) and text and source, 'Extension translation is empty: ' + source)
    known = original_translations(root)

    def english(text, where):
        require(isinstance(text, str), 'Text expected in ' + where)
        require(not text or text in translations or text in known, 'No English text for ' + where)

    def tests(value, where, needed=False):
        require(isinstance(value, list) and all(isinstance(test, list) and test and test[0] in conditions for test in value),
                'Unknown condition in ' + where)
        require(value or not needed, 'A condition is needed in ' + where)

    def effects(value, where):
        require(isinstance(value, list) and all(isinstance(action, list) and action and action[0] in actions for action in value),
                'Unknown action in ' + where)

    items = document.get('items', {})
    for item_id, item in items.items():
        require(item_id not in original_items, 'An extension may not replace original content: items/' + item_id)
        require(isinstance(item, dict) and set(item) <= ITEM_FIELDS, 'Unknown item field in ' + item_id)
        require(isinstance(item.get('name'), str) and item['name'], 'Item needs a name: ' + item_id)
        require(type(item.get('icon')) is int and item['icon'] >= 0, 'Item needs an icon number: ' + item_id)
        for field in ('name', 'desc'):
            english(item.get(field, ''), item_id + '.' + field)
    dialogues, quests = document.get('dialogues', {}), document.get('quests', {})
    all_dialogues = set(story['dialogues']) | set(dialogues)
    for node_id, node in dialogues.items():
        require(node_id not in story['dialogues'], 'An extension may not replace original content: dialogues/' + node_id)
        require(isinstance(node, dict) and set(node) <= DIALOGUE_FIELDS, 'Unknown dialogue field in ' + node_id)
        lines = node.get('lines')
        require(isinstance(lines, list) and lines and all(isinstance(line, str) and line for line in lines), 'Dialogue needs lines: ' + node_id)
        english(node.get('speaker', ''), node_id + '.speaker')
        for line in lines:
            english(line, node_id + '.lines')
        if 'next' in node:
            require(node['next'] in all_dialogues, 'Dialogue continues into an unknown dialogue: ' + node_id)
        if 'do' in node:
            effects(node['do'], node_id + '.do')
        for choice in node.get('choices', []):
            require(isinstance(choice, dict) and set(choice) <= CHOICE_FIELDS and isinstance(choice.get('text'), str) and choice['text'], 'Malformed choice in ' + node_id)
            english(choice['text'], node_id + '.choices')
            if 'next' in choice:
                require(choice['next'] in all_dialogues, 'Choice continues into an unknown dialogue: ' + node_id)
            if 'do' in choice:
                effects(choice['do'], node_id + '.choices.do')
            if 'if' in choice:
                tests(choice['if'], node_id + '.choices.if')
    for quest_id, quest in quests.items():
        require(quest_id not in story['quests'], 'An extension may not replace original content: quests/' + quest_id)
        require(isinstance(quest, dict) and isinstance(quest.get('title'), str) and quest['title'], 'Quest needs a title: ' + quest_id)
        english(quest['title'], quest_id + '.title')
        steps = quest.get('steps')
        require(isinstance(steps, list) and steps, 'Quest needs steps: ' + quest_id)
        for step in steps:
            require(isinstance(step, dict) and set(step) <= {'text', 'advance_if'} and isinstance(step.get('text'), str) and step['text'], 'Malformed step in ' + quest_id)
            english(step['text'], quest_id + '.steps')
            if 'advance_if' in step:
                tests(step['advance_if'], quest_id + '.advance_if')
    rules = document.get(NPC_RULES, {})
    for npc, extra in rules.items():
        require(npc in story['npcs'], 'Extension talks name someone who does not exist: ' + npc)
        require(isinstance(extra, list) and extra, 'Extension talks must be a list: ' + npc)
        for rule in extra:
            require(isinstance(rule, dict) and set(rule) == {'if', 'talk'} and rule['talk'] in all_dialogues, 'An extension talk needs a condition and a known dialogue: ' + npc)
            # Without a condition the new talk would take the place of the original one.
            tests(rule['if'], npc + '.if', needed=True)
    return {'items': len(items), 'dialogues': len(dialogues), 'quests': len(quests), 'talks': sum(len(extra) for extra in rules.values()),
            'translations': len(translations), 'originalItems': len(original_items), 'originalDialogues': len(story['dialogues']),
            'originalQuests': len(story['quests'])}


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
    print(f"UNITY CONTENT OK: {summary['items']} own items, {summary['dialogues']} own dialogues, {summary['quests']} own quests, "
          f"{summary['talks']} own talks and {summary['translations']} own texts on top of {summary['originalItems']} items, "
          f"{summary['originalDialogues']} dialogues and {summary['originalQuests']} quests")
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
