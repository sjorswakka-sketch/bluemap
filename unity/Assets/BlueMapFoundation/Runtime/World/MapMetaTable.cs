using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using UnityEngine;

namespace BlueMapMigration.Foundation
{
    /// <summary>One savepoint (rest altar) of a map: its source origin and the optional name/spawn fields of its spec.</summary>
    public sealed class FoundationMapAltar
    {
        public Vector2 Origin { get; }
        /// <summary>The spec's "name" value, or null when the spec has none (callers fall back to the map title).</summary>
        public FoundationValue Name { get; }
        /// <summary>The spec's "spawn" value, or null when the spec has none (the source default is "altar").</summary>
        public FoundationValue Spawn { get; }
        internal FoundationMapAltar(Vector2 origin, FoundationValue name, FoundationValue spawn) { Origin = origin; Name = name; Spawn = spawn; }
    }

    /// <summary>The small fresh_baseline facts that menus, travel checks and boats need, without a snapshot parse.</summary>
    public sealed class FoundationMapMeta
    {
        public string MapId { get; }
        /// <summary>mapData.name as stored in the source, or null when the map has no name.</summary>
        public FoundationValue Name { get; }
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<FoundationArrival> Arrivals { get; }
        /// <summary>False when mapData has no "spawns" table (the source would fail its Require).</summary>
        public bool HasSpawnTable { get; }
        public IReadOnlyList<string> SpawnNames { get; }
        public IReadOnlyList<FoundationMapAltar> Altars { get; }
        /// <summary>True when the facts came from the baked table; false when they were read from the snapshot.</summary>
        public bool Baked { get; }
        readonly HashSet<string> spawns;
        internal FoundationMapMeta(string mapId, FoundationValue name, int width, int height, IList<FoundationArrival> arrivals, IList<string> spawnNames, IList<FoundationMapAltar> altars, bool baked)
        {
            MapId = mapId; Name = name; Width = width; Height = height; Baked = baked;
            Arrivals = new ReadOnlyCollection<FoundationArrival>(new List<FoundationArrival>(arrivals));
            HasSpawnTable = spawnNames != null; SpawnNames = new ReadOnlyCollection<string>(spawnNames == null ? new List<string>() : new List<string>(spawnNames));
            spawns = new HashSet<string>(SpawnNames, StringComparer.Ordinal);
            Altars = new ReadOnlyCollection<FoundationMapAltar>(new List<FoundationMapAltar>(altars));
        }
        /// <summary>mapData.name, or the fallback when the map has none (as MapTitle does).</summary>
        public string NameOr(string fallback) => Name == null ? fallback : Name.AsString();
        /// <summary>mapData.Require("name").AsString(), with the same exception when the name is missing.</summary>
        public string RequireName() => Name == null ? throw new FormatException("Missing foundation field: name") : Name.AsString();
        public FoundationArrival Arrival(string name) { foreach (var arrival in Arrivals) if (arrival.Name == name) return arrival; return null; }
        public bool HasArrival(string name) => Arrival(name) != null;
        /// <summary>The "start" arrival, else the first one (the source's default arrival choice).</summary>
        public FoundationArrival StartArrival => Arrival("start") ?? (Arrivals.Count > 0 ? Arrivals[0] : null);
        /// <summary>mapData.Require("spawns").TryGet(spawn): same answer and same exception when the table is missing.</summary>
        public bool HasSpawn(string spawn) => HasSpawnTable ? spawn != null && spawns.Contains(spawn) : throw new FormatException("Missing foundation field: spawns");
    }

    /// <summary>
    /// Static per-map metadata (name, size, arrivals, spawn names, altars) for the 37 fresh_baseline maps, built once per
    /// package from the baked BlueMapMapMeta resource (tools: unity-migration/phase-78/tools/bake_map_meta.py). Every baked
    /// entry carries its snapshot's sha256 and is only used when that still equals the package manifest; any other map is
    /// read once from its snapshot. Values are immutable and decoded with the same constructors as a full snapshot.
    /// First use per package must be on the main thread (Resources); lookups after that are pure.
    /// </summary>
    public static class MapMetaTable
    {
        public const string ResourcePath = "BlueMapMapMeta";
        sealed class Table { public readonly Dictionary<string, FoundationMapMeta> Maps = new Dictionary<string, FoundationMapMeta>(StringComparer.Ordinal); public int BakedCount; }
        static readonly object gate = new object();
        // Weak keys: a private (hand-built) repository is its own identity and must not be kept alive by this table.
        static System.Runtime.CompilerServices.ConditionalWeakTable<object, Table> tables = new System.Runtime.CompilerServices.ConditionalWeakTable<object, Table>();
        static FoundationValue baked; static bool bakedLoaded;
        /// <summary>Snapshot reads made because a baked entry was missing or stale (0 when the bake is current).</summary>
        public static int FallbackReads { get; private set; }
        public static void Clear() { lock (gate) { tables = new System.Runtime.CompilerServices.ConditionalWeakTable<object, Table>(); baked = null; bakedLoaded = false; FallbackReads = 0; } }
        /// <summary>Metadata of a fresh_baseline map, or null when the repository does not know the map.</summary>
        public static FoundationMapMeta Get(FoundationWorldRepository repository, string mapId)
        {
            if (repository == null) throw new ArgumentNullException(nameof(repository));
            if (mapId == null || !repository.MapIds.Contains(mapId)) return null;
            var table = TableFor(repository);
            lock (gate) if (table.Maps.TryGetValue(mapId, out var known)) return known;
            var meta = FromSnapshot(repository.Fetch(mapId, "fresh_baseline"));
            lock (gate) { FallbackReads++; if (!table.Maps.ContainsKey(mapId)) table.Maps.Add(mapId, meta); return table.Maps[mapId]; }
        }
        public static bool TryGet(FoundationWorldRepository repository, string mapId, out FoundationMapMeta meta) { meta = Get(repository, mapId); return meta != null; }
        /// <summary>Number of maps served from the bake for this repository's package (37 when the bake is current).</summary>
        public static int BakedCount(FoundationWorldRepository repository) { var table = TableFor(repository); lock (gate) return table.BakedCount; }
        /// <summary>Builds the table now (main thread), e.g. during a loading stage, so later lookups never touch Resources.</summary>
        public static void Warm(FoundationWorldRepository repository) => TableFor(repository);

        static Table TableFor(FoundationWorldRepository repository)
        {
            object identity = repository.CacheIdentity;
            lock (gate) if (tables.TryGetValue(identity, out var existing)) return existing;
            var table = new Table(); var source = Baked();
            if (source != null)
            {
                var expected = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var row in repository.Index.Require("snapshots").Items)
                    if (row.Require("scenarioId").AsString() == "fresh_baseline") expected[row.Require("mapId").AsString()] = row.Require("sha256").AsString();
                foreach (var row in source.Require("maps").Items)
                {
                    try
                    {
                        string map = row.Require("mapId").AsString();
                        if (!expected.TryGetValue(map, out var sha) || sha != row.Require("sha256").AsString() || table.Maps.ContainsKey(map)) continue;
                        table.Maps.Add(map, FromBaked(map, row)); table.BakedCount++;
                    }
                    catch (Exception error) when (error is FormatException || error is OverflowException) { }
                }
            }
            lock (gate) { if (!tables.TryGetValue(identity, out var raced)) { tables.Add(identity, table); raced = table; } return raced; }
        }
        static FoundationValue Baked()
        {
            lock (gate) if (bakedLoaded) return baked;
            FoundationValue parsed = null;
            try
            {
                var asset = Resources.Load<TextAsset>(ResourcePath);
                if (asset != null)
                {
                    parsed = FoundationJson.Parse(asset.text);
                    if (parsed.Require("schema").AsString() != "bluemap.migration.map-meta.v1" || parsed.Require("scenarioId").AsString() != "fresh_baseline") parsed = null;
                }
            }
            catch (Exception error) when (error is FormatException || error is OverflowException) { parsed = null; }
            lock (gate) { baked = parsed; bakedLoaded = true; return baked; }
        }
        static FoundationValue Optional(FoundationValue value, string key) => value.TryGet(key, out var found) ? found : null;
        static FoundationMapMeta FromBaked(string map, FoundationValue row)
        {
            var arrivals = new List<FoundationArrival>(); var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var arrival in row.Require("arrivals").Items) { var result = new FoundationArrival(arrival); if (!names.Add(result.Name)) throw new FormatException("Duplicate world arrival."); arrivals.Add(result); }
            List<string> spawns = null;
            if (row.TryGet("spawns", out var spawnRows)) { spawns = new List<string>(); foreach (var spawn in spawnRows.Items) spawns.Add(spawn.AsString()); }
            var altars = new List<FoundationMapAltar>();
            foreach (var altar in row.Require("altars").Items) altars.Add(new FoundationMapAltar(FoundationCoordinates.Vector(altar.Require("origin")), Optional(altar, "name"), Optional(altar, "spawn")));
            return new FoundationMapMeta(map, Optional(row, "name"), checked((int)row.Require("width").AsInt64()), checked((int)row.Require("height").AsInt64()), arrivals, spawns, altars, true);
        }
        /// <summary>The same facts read from a full snapshot (fallback and probe comparison).</summary>
        public static FoundationMapMeta FromSnapshot(FoundationWorldSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var data = snapshot.MapData; List<string> spawns = null;
            if (data.TryGet("spawns", out var table)) { spawns = new List<string>(); foreach (var pair in table.Entries) if (pair.Key.Kind == "string" || pair.Key.Kind == "string_name") spawns.Add(pair.Key.AsString()); }
            var altars = new List<FoundationMapAltar>();
            foreach (var node in snapshot.Root.Require("scene").Items)
            {
                if (!node.TryGet("script", out var script) || script.Kind != "string" || System.IO.Path.GetFileNameWithoutExtension(script.AsString()) != "savepoint" || !node.TryGet("globalTransform", out var transform) || !node.TryGet("fields", out var fields)) continue;
                var obj = fields.TryGet("obj", out var spec) ? spec : fields;
                altars.Add(new FoundationMapAltar(FoundationCoordinates.Vector(transform.Require("origin")), Optional(obj, "name"), Optional(obj, "spawn")));
            }
            return new FoundationMapMeta(snapshot.MapId, Optional(data, "name"), snapshot.Width, snapshot.Height, snapshot.Arrivals.ToList(), spawns, altars, false);
        }
        /// <summary>Probe check: every baked entry equals the facts read from its real snapshot.</summary>
        public static bool MatchesSnapshots(FoundationWorldRepository repository, out string diagnostic)
        {
            foreach (string map in repository.MapIds)
            {
                var meta = Get(repository, map); var real = FromSnapshot(repository.Fetch(map, "fresh_baseline"));
                bool same = meta.Width == real.Width && meta.Height == real.Height && meta.HasSpawnTable == real.HasSpawnTable && meta.SpawnNames.SequenceEqual(real.SpawnNames)
                    && (meta.Name == null ? real.Name == null : real.Name != null && meta.Name.CanonicalJson == real.Name.CanonicalJson)
                    && meta.Arrivals.Count == real.Arrivals.Count && meta.Arrivals.Zip(real.Arrivals, (a, b) => a.Name == b.Name && a.Nominal == b.Nominal && a.Resolved == b.Resolved && a.Fits == b.Fits).All(v => v)
                    && meta.Altars.Count == real.Altars.Count && meta.Altars.Zip(real.Altars, (a, b) => a.Origin == b.Origin && Same(a.Name, b.Name) && Same(a.Spawn, b.Spawn)).All(v => v);
                if (!same) { diagnostic = "Map metadata differs from its snapshot: " + map; return false; }
            }
            diagnostic = ""; return true;
        }
        static bool Same(FoundationValue a, FoundationValue b) => a == null ? b == null : b != null && a.CanonicalJson == b.CanonicalJson;
    }
}
