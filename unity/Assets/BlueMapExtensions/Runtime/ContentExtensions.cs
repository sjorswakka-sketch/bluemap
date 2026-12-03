using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BlueMapMigration.Foundation
{
    /// <summary>
    /// Content that belongs to the Unity game itself. The catalogs taken over from Godot stay exactly as recorded;
    /// new content lives in one Unity-owned file (Resources/BlueMapExtensions.json) and is added on top when the
    /// game reads a catalog. An extension can add; it can never replace or remove something original.
    /// </summary>
    public static class ContentExtensions
    {
        public const string Resource = "BlueMapExtensions", Schema = "bluemap.unity.extensions.v1";
        /// <summary>Catalogs the game merges today. Other kinds follow the same pattern when they are opened up.</summary>
        public static readonly IReadOnlyList<string> Catalogs = Array.AsReadOnly(new[] { "items", "dialogues", "quests" });
        /// <summary>Extra talks for people who already live in the world; each needs a condition, so the original talk stays the fallback.</summary>
        public const string NpcRules = "npcRules";
        static FoundationValue document; static bool loaded;
        static readonly Dictionary<string, KeyValuePair<FoundationValue, FoundationValue>> merged = new Dictionary<string, KeyValuePair<FoundationValue, FoundationValue>>(StringComparer.Ordinal);
        /// <summary>Changes whenever other extensions are put in place, so callers can drop what they remembered.</summary>
        public static int Version { get; private set; }
        /// <summary>While true every catalog is the original one. Proofs that replay recorded Godot behaviour run like this.</summary>
        public static bool Suspended { get; set; }

        public static FoundationValue Document
        {
            get
            {
                if (Suspended) return null;
                if (loaded) return document;
                loaded = true; var asset = Resources.Load<TextAsset>(Resource);
                document = asset == null ? null : Parse(asset.text); return document;
            }
        }
        static bool Dictionary(FoundationValue value) => value != null && (value.Kind == "object" || value.Kind == "dictionary");
        static bool Text(FoundationValue value) => value != null && value.Kind == "string" && value.AsString().Length > 0;
        static bool Id(string id) => id.Length > 0 && id.All(c => c < 128 && (char.IsLower(c) || char.IsDigit(c) || c == '_'));
        public static FoundationValue Parse(string json)
        {
            var parsed = FoundationJson.ParsePlain(json);
            if (!Dictionary(parsed) || parsed.Require("schema").AsString() != Schema) throw new FormatException("Unknown extension file.");
            foreach (var entry in parsed.Entries)
            {
                string key = entry.Key.AsString(); if (key == "schema" || key == "note") continue;
                if (key != "translations" && key != NpcRules && !Catalogs.Contains(key)) throw new FormatException("This kind of content cannot be extended yet: " + key);
                if (!Dictionary(entry.Value)) throw new FormatException("Extension section must be a dictionary: " + key);
                if (key != "translations") foreach (var row in entry.Value.Entries) if (!Id(row.Key.AsString())) throw new FormatException("Extension id must be lower case letters, digits and underscores: " + key + "/" + row.Key.AsString());
            }
            if (parsed.TryGet("items", out var items))
                foreach (var item in items.Entries)
                {
                    string id = item.Key.AsString();
                    if (!Dictionary(item.Value) || !item.Value.TryGet("name", out var name) || !Text(name)) throw new FormatException("Extension item needs a name: " + id);
                    if (!item.Value.TryGet("icon", out var icon) || icon.Kind != "int" || icon.AsInt64() < 0) throw new FormatException("Extension item needs an icon number: " + id);
                }
            if (parsed.TryGet("dialogues", out var dialogues))
                foreach (var node in dialogues.Entries)
                {
                    string id = node.Key.AsString();
                    if (!Dictionary(node.Value) || !node.Value.TryGet("lines", out var lines) || lines.Kind != "array" || lines.Items.Count == 0 || !lines.Items.All(Text)) throw new FormatException("Extension dialogue needs lines: " + id);
                    if (node.Value.TryGet("speaker", out var speaker) && speaker.Kind != "string") throw new FormatException("Extension dialogue has an invalid speaker: " + id);
                }
            if (parsed.TryGet("quests", out var quests))
                foreach (var quest in quests.Entries)
                {
                    string id = quest.Key.AsString();
                    if (!Dictionary(quest.Value) || !quest.Value.TryGet("title", out var title) || !Text(title)) throw new FormatException("Extension quest needs a title: " + id);
                    if (!quest.Value.TryGet("steps", out var steps) || steps.Kind != "array" || steps.Items.Count == 0 || !steps.Items.All(step => Dictionary(step) && step.TryGet("text", out var text) && Text(text))) throw new FormatException("Extension quest needs steps with text: " + id);
                }
            if (parsed.TryGet(NpcRules, out var rules))
                foreach (var npc in rules.Entries)
                {
                    if (npc.Value.Kind != "array" || npc.Value.Items.Count == 0) throw new FormatException("Extension talks must be a list: " + npc.Key.AsString());
                    foreach (var rule in npc.Value.Items)
                        if (!Dictionary(rule) || !rule.TryGet("talk", out var talk) || !Text(talk) || !rule.TryGet("if", out var tests) || tests.Kind != "array" || tests.Items.Count == 0)
                            throw new FormatException("An extension talk needs a condition and a dialogue: " + npc.Key.AsString());
                }
            if (parsed.TryGet("translations", out var translations))
                foreach (var row in translations.Entries) if (!Text(row.Value)) throw new FormatException("Extension translation is empty: " + row.Key.AsString());
            return parsed;
        }
        /// <summary>For the automated proof only: put other extensions in place, or null to return to the shipped file.</summary>
        public static void UseForTest(string json)
        {
            document = json == null ? null : Parse(json); loaded = json != null; merged.Clear(); Version++;
        }
        public static IReadOnlyList<string> Ids(string catalog)
        {
            var source = Document; return source != null && source.TryGet(catalog, out var section) ? section.Entries.Select(row => row.Key.AsString()).ToArray() : Array.Empty<string>();
        }
        /// <summary>The original catalog with the Unity-owned entries behind it. Without extensions it is the original itself.</summary>
        public static FoundationValue Merge(string catalog, FoundationValue original)
        {
            var source = Document;
            if (source == null || original == null || !source.TryGet(catalog, out var extra) || extra.Entries.Count == 0) return original;
            if (merged.TryGetValue(catalog, out var known) && ReferenceEquals(known.Key, original)) return known.Value;
            var entries = original.Entries.ToList();
            foreach (var row in extra.Entries)
            {
                if (original.TryGet(row.Key.AsString(), out _)) throw new FormatException("An extension may not replace original content: " + catalog + "/" + row.Key.AsString());
                entries.Add(row);
            }
            var result = FoundationValue.Object(entries); merged[catalog] = new KeyValuePair<FoundationValue, FoundationValue>(original, result); return result;
        }
        /// <summary>
        /// The story catalogs with Unity-owned dialogues and quests behind the original ones, and extra talks put in
        /// front of a person's original rules. Without story extensions it is the original object itself.
        /// </summary>
        public static FoundationValue MergeStory(FoundationValue original)
        {
            var source = Document; if (source == null || original == null) return original;
            bool Has(string key) => source.TryGet(key, out var section) && section.Entries.Count > 0;
            if (!Has("dialogues") && !Has("quests") && !Has(NpcRules)) return original;
            if (merged.TryGetValue("story", out var known) && ReferenceEquals(known.Key, original)) return known.Value;
            var dialogues = Merge("dialogues", original.Require("dialogues")); var quests = Merge("quests", original.Require("quests")); var npcs = original.Require("npcs");
            if (Has(NpcRules))
            {
                var extra = source.Require(NpcRules); var people = new List<KeyValuePair<FoundationValue, FoundationValue>>();
                foreach (var row in extra.Entries)
                {
                    if (!npcs.TryGet(row.Key.AsString(), out _)) throw new FormatException("Extension talks name someone who does not exist: " + row.Key.AsString());
                    foreach (var rule in row.Value.Items) if (!dialogues.TryGet(rule.Require("talk").AsString(), out _)) throw new FormatException("Extension talk opens an unknown dialogue: " + rule.Require("talk").AsString());
                }
                foreach (var person in npcs.Entries)
                {
                    if (!extra.TryGet(person.Key.AsString(), out var added)) { people.Add(person); continue; }
                    var fields = person.Value.Entries.Select(field => field.Key.AsString() != "rules" ? field
                        : new KeyValuePair<FoundationValue, FoundationValue>(field.Key, FoundationValue.Array(added.Items.Concat(field.Value.Items)))).ToList();
                    people.Add(new KeyValuePair<FoundationValue, FoundationValue>(person.Key, FoundationValue.Object(fields)));
                }
                npcs = FoundationValue.Object(people);
            }
            var result = FoundationValue.Object(original.Entries.Select(row =>
            {
                string key = row.Key.AsString();
                return key == "dialogues" ? new KeyValuePair<FoundationValue, FoundationValue>(row.Key, dialogues) : key == "quests" ? new KeyValuePair<FoundationValue, FoundationValue>(row.Key, quests)
                    : key == "npcs" ? new KeyValuePair<FoundationValue, FoundationValue>(row.Key, npcs) : row;
            }).ToList());
            merged["story"] = new KeyValuePair<FoundationValue, FoundationValue>(original, result); return result;
        }
        /// <summary>The English text of an extension's Dutch text; null when the extensions do not know it or Dutch is asked.</summary>
        public static string Translate(string source, string locale)
        {
            if (locale != "en" || string.IsNullOrEmpty(source)) return null;
            var current = Document; return current != null && current.TryGet("translations", out var table) && table.TryGet(source, out var text) ? text.AsString() : null;
        }
    }
}
