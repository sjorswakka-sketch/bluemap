using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace BlueMapMigration.Foundation
{
    // Namespace components and identity are separate; labels never become save IDs.
    public sealed class FoundationStableId
    {
        public IReadOnlyList<string> Namespace { get; }
        public string Id { get; }
        public FoundationStableId(IEnumerable<string> scope, string id)
        {
            Namespace = new ReadOnlyCollection<string>(new List<string>(scope)); Id = id ?? throw new ArgumentNullException(nameof(id));
        }
        public override string ToString() => FoundationValue.Object(new Dictionary<string, FoundationValue>
        { { "namespace", FoundationValue.Array(NamespaceValues()) }, { "id", FoundationValue.StringValue(Id) } }).CanonicalJson;
        private IEnumerable<FoundationValue> NamespaceValues() { foreach (string component in Namespace) yield return FoundationValue.StringValue(component); }
    }
    public sealed class FoundationObjectSlot
    {
        public int Index { get; }
        public string Type { get; }
        public bool Enabled { get; }
        public bool ConditionsPassed { get; }
        public string LegacySlotKey { get; }
        public int? RegistryIndex { get; }
        public int? AppendOrder { get; }
        public FoundationStableId StableId { get; }
        public FoundationValue Source { get; }
        internal FoundationObjectSlot(string mapId, FoundationValue source)
        {
            Source = source; Index = checked((int)source.Require("index").AsInt64()); Type = source.Require("type").AsString();
            Enabled = source.Require("enabled").AsBool(); ConditionsPassed = source.Require("conditionsPassed").AsBool();
            LegacySlotKey = source.Require("legacySlotKey").AsString();
            var registry = source.Require("registryIndex"); RegistryIndex = registry.Kind == "nil" ? (int?)null : checked((int)registry.AsInt64());
            var append = source.Require("appendOrder"); AppendOrder = append.Kind == "nil" ? (int?)null : checked((int)append.AsInt64());
            // The slot identity is structural. Actual custom resource/altar save IDs stay in Raw/runtime-identities.
            StableId = new FoundationStableId(new[] { "map_object_slot", mapId }, Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (LegacySlotKey != Type + ":" + mapId + ":" + Index.ToString(System.Globalization.CultureInfo.InvariantCulture)) throw new FormatException("World slot legacy key changed.");
        }
    }
    public sealed class FoundationTerrainCell
    {
        public int X { get; }
        public int Y { get; }
        public int SourceId { get; }
        public int AtlasX { get; }
        public int AtlasY { get; }
        public int Alternative { get; }
        internal FoundationTerrainCell(FoundationValue value)
        {
            if (value.Items.Count != 6) throw new FormatException("World terrain cell shape changed.");
            X = checked((int)value.Items[0].AsInt64()); Y = checked((int)value.Items[1].AsInt64()); SourceId = checked((int)value.Items[2].AsInt64());
            AtlasX = checked((int)value.Items[3].AsInt64()); AtlasY = checked((int)value.Items[4].AsInt64()); Alternative = checked((int)value.Items[5].AsInt64());
        }
    }
    public sealed class FoundationArrival
    {
        public string Name { get; }
        public Vector2 Nominal { get; }
        public Vector2 Resolved { get; }
        public bool Fits { get; }
        public FoundationValue Source { get; }
        internal FoundationArrival(FoundationValue source)
        {
            Source = source; Name = source.Require("name").AsString(); Nominal = FoundationCoordinates.Vector(source.Require("nominal"));
            Resolved = FoundationCoordinates.Vector(source.Require("resolved")); Fits = source.Require("fits").AsBool();
        }
    }
    public sealed class FoundationWorldSnapshot
    {
        public string MapId { get; }
        public string ScenarioId { get; }
        public FoundationValue Root { get; }
        public FoundationValue MapData => Root.Require("mapData");
        public FoundationValue StateAfter => Root.Require("stateAfter");
        public IReadOnlyList<FoundationObjectSlot> Slots { get; }
        public IReadOnlyList<FoundationTerrainCell> TerrainCells { get; }
        public IReadOnlyList<FoundationArrival> Arrivals { get; }
        public int Width => MapData.Require("rows").Items.Count == 0 ? 0 : MapData.Require("rows").Items[0].AsString().Length;
        public int Height => MapData.Require("rows").Items.Count;
        internal FoundationWorldSnapshot(FoundationValue source, string expectedMap, string expectedScenario)
        {
            Root = source; MapId = source.Require("mapId").AsString(); ScenarioId = source.Require("scenarioId").AsString();
            if (source.Require("schema").AsString() != "bluemap.migration.world-snapshot.v1" || MapId != expectedMap || ScenarioId != expectedScenario || source.Require("stage").AsString() != "loaded_projection") throw new FormatException("World snapshot identity/schema mismatch.");
            if (source.Require("units").Require("tilePixels").AsInt64() != 32 || source.Require("units").Require("yAxis").AsString() != "down") throw new FormatException("World snapshot coordinate contract changed.");
            var slots = new List<FoundationObjectSlot>(); var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in source.Require("slots").Items)
            {
                var result = new FoundationObjectSlot(MapId, slot);
                if (result.Index != slots.Count || !identities.Add(result.StableId.ToString())) throw new FormatException("World object slots were reordered or duplicated."); slots.Add(result);
            }
            Slots = new ReadOnlyCollection<FoundationObjectSlot>(slots);
            var cells = new List<FoundationTerrainCell>(); var coordinates = new HashSet<long>();
            foreach (var cell in source.Require("terrain").Require("cells").Items)
            {
                var result = new FoundationTerrainCell(cell);
                if (result.X < 0 || result.Y < 0 || result.X >= Width || result.Y >= Height || !coordinates.Add(((long)result.X << 32) | (uint)result.Y)) throw new FormatException("Invalid/duplicate terrain coordinates."); cells.Add(result);
            }
            if (cells.Count != Width * Height) throw new FormatException("World terrain does not cover its map.");
            TerrainCells = new ReadOnlyCollection<FoundationTerrainCell>(cells);
            var arrivals = new List<FoundationArrival>(); var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var arrival in source.Require("arrivals").Items)
            {
                var result = new FoundationArrival(arrival); if (!names.Add(result.Name)) throw new FormatException("Duplicate world arrival."); arrivals.Add(result);
            }
            Arrivals = new ReadOnlyCollection<FoundationArrival>(arrivals);
        }
    }

    // The validated foundation package: manifest rows, the world index and the snapshot paths. Immutable after
    // construction, so every resource-backed repository in the process shares one instance.
    internal sealed class FoundationWorldPackage
    {
        internal readonly Dictionary<string, FoundationValue> Documents = new Dictionary<string, FoundationValue>(StringComparer.Ordinal);
        internal readonly Dictionary<string, string> SnapshotPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly Func<string, byte[]> LoadBytes;
        internal readonly bool Shared;
        internal IReadOnlyList<string> MapIds, ScenarioIds, DocumentPaths;
        internal FoundationValue Index;
        internal FoundationWorldPackage(string manifestJson, Func<string, byte[]> byteProvider, bool shared)
        {
            LoadBytes = byteProvider ?? throw new ArgumentNullException(nameof(byteProvider)); Shared = shared;
            var manifest = FoundationJson.Parse(manifestJson);
            if (manifest.Require("schema").AsString() != "bluemap.foundation.package.v1" || manifest.Require("phase").AsInt64() != 7 || manifest.Require("tilePixels").AsInt64() != 32) throw new FormatException("Unknown foundation package schema.");
            foreach (var row in manifest.Require("documents").Items)
            {
                string path = row.Require("sourcePath").AsString();
                if (Documents.ContainsKey(path) || !SafePath(path)) throw new FormatException("Invalid/duplicate foundation document.");
                string resource = row.Require("resourcePath").AsString();
                if (!SafePath(resource) || !resource.StartsWith("BlueMapFoundation/", StringComparison.Ordinal)) throw new FormatException("Unsafe foundation resource path.");
                Documents.Add(path, row);
            }
            DocumentPaths = new ReadOnlyCollection<string>(new List<string>(Documents.Keys));
            Index = Read("migration/world/index.json");
            if (Index.Require("schema").AsString() != "bluemap.migration.world-index.v1" || Index.Require("valueEncoding").AsString() != "bluemap.world.variant.v2") throw new FormatException("Unknown world index schema.");
            var maps = new SortedSet<string>(StringComparer.Ordinal); var scenarios = new List<string>();
            foreach (var row in Index.Require("scenarios").Items) scenarios.Add(row.Require("id").AsString());
            foreach (var row in Index.Require("snapshots").Items)
            {
                string map = row.Require("mapId").AsString(), scenario = row.Require("scenarioId").AsString();
                string key = Key(map, scenario);
                if (SnapshotPaths.ContainsKey(key)) throw new FormatException("Duplicate world scenario/map pair.");
                SnapshotPaths.Add(key, "migration/world/" + row.Require("path").AsString()); if (scenario == "fresh_baseline") maps.Add(map);
            }
            if (maps.Count != 37 || scenarios.Count != 59 || SnapshotPaths.Count != 162) throw new FormatException("World coverage is incomplete.");
            MapIds = new ReadOnlyCollection<string>(new List<string>(maps)); ScenarioIds = new ReadOnlyCollection<string>(scenarios);
        }
        private static bool SafePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path[0] == '/' || path.Contains("\\") || path.Contains(":")) return false;
            foreach (string part in path.Split('/')) if (part == "" || part == "." || part == "..") return false; return true;
        }
        internal static string Key(string map, string scenario) => scenario + "\0" + map;
        internal FoundationValue Row(string sourcePath) => Documents.TryGetValue(sourcePath, out var row) ? row : throw new FormatException("Unknown foundation document: " + sourcePath);
        // Main thread only: the byte provider may use Resources.
        internal byte[] Bytes(string sourcePath) => LoadBytes(Row(sourcePath).Require("resourcePath").AsString());
        internal FoundationValue Read(string sourcePath) => Decode(sourcePath, Bytes(sourcePath));
        // Pure C#, safe on a worker thread. A shared package hashes each document once per process;
        // the exact size, gzip bound and the parse itself still run on every read.
        internal FoundationValue Decode(string sourcePath, byte[] compressed)
        {
            var row = Row(sourcePath); bool verify = !Shared || !FoundationWorldCache.Verified(sourcePath);
            if (compressed == null || compressed.LongLength != row.Require("gzipBytes").AsInt64() || (verify && FoundationWorldRepository.Hash(compressed) != row.Require("gzipSha256").AsString())) throw new FormatException("Corrupt foundation compressed resource: " + sourcePath);
            int expected = checked((int)row.Require("bytes").AsInt64());
            if (expected <= 0 || expected > 128 * 1024 * 1024) throw new FormatException("Foundation document exceeds decompression bound.");
            byte[] data = FoundationWorldRepository.Inflate(compressed, expected);
            if (verify && FoundationWorldRepository.Hash(data) != row.Require("sha256").AsString()) throw new FormatException("Foundation source SHA256 mismatch: " + sourcePath);
            var parsed = FoundationJson.ParseDocument(new UTF8Encoding(false, true).GetString(data), sourcePath);
            FoundationWorldCache.CountParse(); if (verify && Shared) FoundationWorldCache.MarkVerified(sourcePath); return parsed;
        }
        internal bool TryPath(string mapId, string scenarioId, out string path) { path = null; return mapId != null && scenarioId != null && SnapshotPaths.TryGetValue(Key(mapId, scenarioId), out path); }
        internal FoundationWorldSnapshot Build(string mapId, string scenarioId, byte[] compressed) => new FoundationWorldSnapshot(Decode(SnapshotPaths[Key(mapId, scenarioId)], compressed), mapId, scenarioId);
    }

    /// <summary>
    /// Process-wide world data caches for the resource-backed repositories: the shared package, an LRU of parsed
    /// immutable snapshots keyed by (map, scenario), the per-document verified-hash set and the parse counter.
    /// Snapshots and FoundationValues are immutable, so handing out the same instance is safe. Probes call
    /// <see cref="ClearAll"/> between cases.
    /// </summary>
    public static class FoundationWorldCache
    {
        public const int SnapshotCapacity = 6;
        public const long SnapshotByteBudget = 12L * 1024 * 1024;
        sealed class Entry { public string Key; public FoundationWorldSnapshot Snapshot; public long Bytes; }
        static readonly object gate = new object();
        static readonly LinkedList<Entry> order = new LinkedList<Entry>();
        static readonly Dictionary<string, LinkedListNode<Entry>> entries = new Dictionary<string, LinkedListNode<Entry>>(StringComparer.Ordinal);
        static readonly Dictionary<string, Task<FoundationWorldSnapshot>> pending = new Dictionary<string, Task<FoundationWorldSnapshot>>(StringComparer.Ordinal);
        static readonly HashSet<string> verified = new HashSet<string>(StringComparer.Ordinal);
        static FoundationWorldPackage package; static long parses, hits, misses, generation; static long cachedBytes;
        /// <summary>Documents decoded (inflate + parse) since start; G8 asserts deltas on it.</summary>
        public static long DocumentParses => Interlocked.Read(ref parses);
        public static long SnapshotHits => Interlocked.Read(ref hits);
        public static long SnapshotMisses => Interlocked.Read(ref misses);
        public static int CachedSnapshots { get { lock (gate) return entries.Count; } }
        internal static void CountParse() => Interlocked.Increment(ref parses);
        internal static bool Verified(string sourcePath) { lock (gate) return verified.Contains(sourcePath); }
        internal static void MarkVerified(string sourcePath) { lock (gate) verified.Add(sourcePath); }
        internal static long Generation { get { lock (gate) return generation; } }
        internal static FoundationWorldPackage SharedPackage(Func<FoundationWorldPackage> build)
        {
            lock (gate) if (package != null) return package;
            var built = build();
            lock (gate) { if (package == null) package = built; return package; }
        }
        internal static bool TryGet(string key, out FoundationWorldSnapshot snapshot)
        {
            lock (gate)
            {
                if (entries.TryGetValue(key, out var node)) { order.Remove(node); order.AddFirst(node); snapshot = node.Value.Snapshot; hits++; return true; }
                misses++; snapshot = null; return false;
            }
        }
        internal static bool Contains(string key) { lock (gate) return entries.ContainsKey(key); }
        // Uncounted lookup for advisory prefetches, so SnapshotHits/SnapshotMisses only describe real reads.
        internal static bool TryPeek(string key, out FoundationWorldSnapshot snapshot) { lock (gate) { snapshot = entries.TryGetValue(key, out var node) ? node.Value.Snapshot : null; return snapshot != null; } }
        internal static bool TryPending(string key, out Task<FoundationWorldSnapshot> task) { lock (gate) return pending.TryGetValue(key, out task); }
        internal static void Put(string key, FoundationWorldSnapshot snapshot, long bytes, long expectedGeneration)
        {
            lock (gate)
            {
                if (expectedGeneration != generation) return;
                if (entries.TryGetValue(key, out var old)) { order.Remove(old); cachedBytes -= old.Value.Bytes; entries.Remove(key); }
                var node = order.AddFirst(new Entry { Key = key, Snapshot = snapshot, Bytes = bytes }); entries.Add(key, node); cachedBytes += bytes;
                while (order.Count > 1 && (order.Count > SnapshotCapacity || cachedBytes > SnapshotByteBudget))
                { var last = order.Last; order.RemoveLast(); entries.Remove(last.Value.Key); cachedBytes -= last.Value.Bytes; }
            }
        }
        internal static Task<FoundationWorldSnapshot> AddPending(string key, Func<Task<FoundationWorldSnapshot>> start)
        {
            lock (gate) { if (pending.TryGetValue(key, out var running)) return running; var task = start(); pending[key] = task; return task; }
        }
        internal static void EndPending(string key, Task<FoundationWorldSnapshot> task) { lock (gate) if (pending.TryGetValue(key, out var current) && current == task) pending.Remove(key); }
        /// <summary>Drops the snapshot LRU, the verified-hash set and the shared package. Running prefetches finish but are not stored.</summary>
        public static void Clear()
        {
            lock (gate) { order.Clear(); entries.Clear(); pending.Clear(); verified.Clear(); package = null; cachedBytes = 0; generation++; }
        }
        /// <summary>Probe hook: clears the world caches, the map metadata table and the oracle cache.</summary>
        public static void ClearAll() { Clear(); MapMetaTable.Clear(); FoundationOracleCache.Clear(); }
    }

    public sealed class FoundationWorldRepository
    {
        public const string ManifestPath = "BlueMapFoundation/manifest";
        private readonly FoundationWorldPackage package;
        private FoundationWorldSnapshot staged;
        public IReadOnlyList<string> MapIds => package.MapIds;
        public IReadOnlyList<string> ScenarioIds => package.ScenarioIds;
        public IReadOnlyList<string> DocumentPaths => package.DocumentPaths;
        public FoundationValue Index => package.Index;
        public FoundationWorldSnapshot Current { get; private set; }
        /// <summary>True for repositories that use the process-wide package, snapshot LRU and verify-once hashes.</summary>
        public bool UsesSharedCache => package.Shared;
        /// <summary>Stable identity for caches derived from the package (equal for all resource-backed repositories).</summary>
        public object CacheIdentity => package.Shared ? (object)package : this;
        // Each repository keeps its own Current/staged slots; the immutable package and snapshots are shared.
        public static FoundationWorldRepository LoadRequired() => new FoundationWorldRepository(FoundationWorldCache.SharedPackage(() =>
        {
            TextAsset manifest = Resources.Load<TextAsset>(ManifestPath);
            if (manifest == null) throw new InvalidOperationException("BlueMap foundation manifest is missing.");
            return new FoundationWorldPackage(manifest.text, ResourceBytes, true);
        }));
        private static byte[] ResourceBytes(string path)
        {
            TextAsset file = Resources.Load<TextAsset>(path);
            if (file == null) throw new FormatException("Missing foundation resource: " + path);
            byte[] bytes = file.bytes; Resources.UnloadAsset(file); return bytes;
        }
        public FoundationWorldRepository(string manifestJson, Func<string, byte[]> byteProvider) : this(new FoundationWorldPackage(manifestJson, byteProvider, false)) { }
        private FoundationWorldRepository(FoundationWorldPackage shared) { package = shared; }
        private static string Key(string map, string scenario) => FoundationWorldPackage.Key(map, scenario);
        public FoundationValue ReadDocument(string sourcePath) => package.Read(sourcePath);
        public static byte[] Inflate(byte[] compressed, int expectedBytes)
        {
            if (compressed == null || expectedBytes <= 0 || expectedBytes > 128 * 1024 * 1024) throw new FormatException("Invalid foundation decompression bound.");
            var result = new byte[expectedBytes];
            using (var memory = new MemoryStream(compressed, false)) using (var stream = new GZipStream(memory, CompressionMode.Decompress))
            {
                int offset = 0; while (offset < result.Length) { int count = stream.Read(result, offset, result.Length - offset); if (count == 0) throw new FormatException("Truncated foundation gzip."); offset += count; }
                if (stream.ReadByte() != -1) throw new FormatException("Foundation gzip expansion exceeded its exact byte count.");
            }
            return result;
        }
        public static string Hash(byte[] data)
        {
            using (var algorithm = SHA256.Create()) { byte[] hash = algorithm.ComputeHash(data); var text = new StringBuilder(64); foreach (byte value in hash) text.Append(value.ToString("x2")); return text.ToString(); }
        }
        // Read stages a fully validated immutable value. Failed lookup/parse cannot replace Current.
        public FoundationWorldSnapshot Read(string mapId, string scenarioId = "fresh_baseline")
        {
            if (!package.TryPath(mapId, scenarioId, out _)) throw new FormatException("Unknown world map/scenario: " + mapId + "/" + scenarioId);
            if (staged != null && staged.MapId == mapId && staged.ScenarioId == scenarioId) return staged;
            if (Current != null && Current.MapId == mapId && Current.ScenarioId == scenarioId) return Current;
            var prepared = Fetch(mapId, scenarioId);
            staged = prepared; return prepared;
        }
        // Validated snapshot without touching staged/Current: the LRU, a finished prefetch, or a synchronous decode.
        internal FoundationWorldSnapshot Fetch(string mapId, string scenarioId)
        {
            if (!package.TryPath(mapId, scenarioId, out var path)) throw new FormatException("Unknown world map/scenario: " + mapId + "/" + scenarioId);
            if (!package.Shared) return package.Build(mapId, scenarioId, package.Bytes(path));
            string key = Key(mapId, scenarioId);
            if (FoundationWorldCache.TryGet(key, out var cached)) return cached;
            if (FoundationWorldCache.TryPending(key, out var running))
            {
                // A worker failure is not trusted: the synchronous decode below raises the real exception in place.
                try { var done = running.GetAwaiter().GetResult(); if (done != null) return done; } catch (Exception) { }
            }
            long generation = FoundationWorldCache.Generation;
            var snapshot = package.Build(mapId, scenarioId, package.Bytes(path));
            FoundationWorldCache.Put(key, snapshot, package.Row(path).Require("bytes").AsInt64(), generation); return snapshot;
        }
        public FoundationWorldSnapshot Load(string mapId, string scenarioId = "fresh_baseline") { var next = Read(mapId, scenarioId); Current = next; return next; }
        public bool TryLoad(string mapId, string scenarioId, out string diagnostic)
        {
            try { Load(mapId, scenarioId); diagnostic = ""; return true; }
            catch (Exception error) when (error is FormatException || error is IOException || error is OverflowException) { diagnostic = error.Message; return false; }
        }
        /// <summary>True when (map, scenario) is parsed and waiting in the LRU (no decode needed to enter it).</summary>
        public bool IsCached(string mapId, string scenarioId = "fresh_baseline")
        {
            if (!package.Shared || !package.TryPath(mapId, scenarioId, out _)) return false;
            return FoundationWorldCache.Contains(Key(mapId, scenarioId));
        }
        /// <summary>
        /// Main thread only. Loads the compressed bytes here, then inflates, verifies, parses and builds the snapshot on a
        /// worker (no Unity API there) and stores it in the LRU. Advisory: never throws, never changes staged/Current;
        /// the task yields null for unknown keys, private repositories or failures (the next Read reports the real error).
        /// </summary>
        public Task<FoundationWorldSnapshot> Prefetch(string mapId, string scenarioId = "fresh_baseline")
        {
            if (!package.Shared || !package.TryPath(mapId, scenarioId, out var path)) return Task.FromResult<FoundationWorldSnapshot>(null);
            string key = Key(mapId, scenarioId);
            if (FoundationWorldCache.TryPeek(key, out var cached)) return Task.FromResult(cached);
            if (FoundationWorldCache.TryPending(key, out var running)) return running;
            byte[] bytes; try { bytes = package.Bytes(path); } catch (Exception) { return Task.FromResult<FoundationWorldSnapshot>(null); }
            long generation = FoundationWorldCache.Generation; long size = package.Row(path).Require("bytes").AsInt64(); var owner = package;
            Task<FoundationWorldSnapshot> task = null;
            task = FoundationWorldCache.AddPending(key, () => Task.Run(() =>
            {
                try { var snapshot = owner.Build(mapId, scenarioId, bytes); FoundationWorldCache.Put(key, snapshot, size, generation); return snapshot; }
                catch (Exception) { return null; }
            }));
            task.ContinueWith(done => FoundationWorldCache.EndPending(key, done), TaskContinuationOptions.ExecuteSynchronously);
            return task;
        }
    }
}
