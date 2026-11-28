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
        public static readonly IReadOnlyList<string> Catalogs = Array.AsReadOnly(new[] { "items" });
        static FoundationValue document; static bool loaded;
        static readonly Dictionary<string, KeyValuePair<FoundationValue, FoundationValue>> merged = new Dictionary<string, KeyValuePair<FoundationValue, FoundationValue>>(StringComparer.Ordinal);
        /// <summary>Changes whenever other extensions are put in place, so callers can drop what they remembered.</summary>
        public static int Version { get; private set; }

        public static FoundationValue Document
        {
            get
            {
                if (loaded) return document;
                loaded = true; var asset = Resources.Load<TextAsset>(Resource);
                document = asset == null ? null : Parse(asset.text); return document;
            }
        }
        static bool Dictionary(FoundationValue value) => value != null && (value.Kind == "object" || value.Kind == "dictionary");
        public static FoundationValue Parse(string json)
        {
            var parsed = FoundationJson.ParsePlain(json);
            if (!Dictionary(parsed) || parsed.Require("schema").AsString() != Schema) throw new FormatException("Unknown extension file.");
            foreach (var entry in parsed.Entries)
            {
                string key = entry.Key.AsString(); if (key == "schema" || key == "note") continue;
                if (key != "translations" && !Catalogs.Contains(key)) throw new FormatException("This kind of content cannot be extended yet: " + key);
                if (!Dictionary(entry.Value)) throw new FormatException("Extension section must be a dictionary: " + key);
            }
            if (parsed.TryGet("items", out var items))
                foreach (var item in items.Entries)
                {
                    string id = item.Key.AsString();
                    if (id.Length == 0 || !id.All(c => c < 128 && (char.IsLower(c) || char.IsDigit(c) || c == '_'))) throw new FormatException("Extension item id must be lower case letters, digits and underscores: " + id);
                    if (!Dictionary(item.Value) || !item.Value.TryGet("name", out var name) || name.Kind != "string" || name.AsString().Length == 0) throw new FormatException("Extension item needs a name: " + id);
                    if (!item.Value.TryGet("icon", out var icon) || icon.Kind != "int" || icon.AsInt64() < 0) throw new FormatException("Extension item needs an icon number: " + id);
                }
            if (parsed.TryGet("translations", out var translations))
                foreach (var row in translations.Entries) if (row.Value.Kind != "string" || row.Value.AsString().Length == 0) throw new FormatException("Extension translation is empty: " + row.Key.AsString());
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
        /// <summary>The English text of an extension's Dutch text; null when the extensions do not know it or Dutch is asked.</summary>
        public static string Translate(string source, string locale)
        {
            if (locale != "en" || string.IsNullOrEmpty(source)) return null;
            var current = Document; return current != null && current.TryGet("translations", out var table) && table.TryGet(source, out var text) ? text.AsString() : null;
        }
    }
}
