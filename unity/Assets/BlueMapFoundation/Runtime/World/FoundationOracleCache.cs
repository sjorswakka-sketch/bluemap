using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace BlueMapMigration.Foundation
{
    /// <summary>
    /// One plain-JSON parse per oracle resource per process. Oracles are immutable FoundationValues, so every model
    /// shares the same instance. Resources are read on the main thread only; the parse (pure C#) may run on a worker
    /// through <see cref="Prefetch(string[])"/> or <see cref="Prefetch(string,string)"/>. Probes call <see cref="Clear"/>
    /// (or FoundationWorldCache.ClearAll) between cases; models built before a Clear keep the value they were given.
    /// </summary>
    public static class FoundationOracleCache
    {
        public const string Route = "BlueMapRouteOracle", Inventory = "BlueMapInventoryOracle", Progression = "BlueMapProgressionOracle", Combat = "BlueMapCombatOracle", WorldAccess = "BlueMapWorldAccessOracle";
        /// <summary>The oracles that New game / Continue parse before the first frame of play.</summary>
        public static readonly IReadOnlyList<string> Gameplay = Array.AsReadOnly(new[] { Route, Inventory, Progression, Combat, WorldAccess });
        sealed class Derived { public FoundationValue Source; public object Value; }
        static readonly object gate = new object();
        static readonly Dictionary<string, Task<FoundationValue>> values = new Dictionary<string, Task<FoundationValue>>(StringComparer.Ordinal);
        static readonly Dictionary<string, Derived> derived = new Dictionary<string, Derived>(StringComparer.Ordinal);
        static long parses;
        /// <summary>Oracle parses since start (each resource once unless Clear is called).</summary>
        public static long Parses => Interlocked.Read(ref parses);
        static FoundationValue Parse(string text) { var value = FoundationJson.ParsePlain(text); Interlocked.Increment(ref parses); return value; }

        /// <summary>
        /// The parsed oracle, or null when the resource does not exist (callers keep their own error message).
        /// Waits for a running prefetch instead of parsing twice. Parse errors propagate unchanged and are not cached.
        /// </summary>
        public static FoundationValue Plain(string resource)
        {
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            Task<FoundationValue> task;
            lock (gate) values.TryGetValue(resource, out task);
            if (task != null)
            {
                try { return task.GetAwaiter().GetResult(); }
                catch (Exception) { Forget(resource, task); }
            }
            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null) return null;
            var parsed = Parse(asset.text);
            lock (gate) { if (values.TryGetValue(resource, out var raced) && raced.Status == TaskStatus.RanToCompletion) return raced.Result; values[resource] = Task.FromResult(parsed); }
            return parsed;
        }
        /// <summary>True when the oracle is parsed (a later Plain call costs nothing).</summary>
        public static bool IsReady(string resource) { lock (gate) return values.TryGetValue(resource, out var task) && task.Status == TaskStatus.RanToCompletion; }
        /// <summary>
        /// Main thread: reads each resource text here and parses it on a worker. A missing resource or a failed parse
        /// is left for the synchronous <see cref="Plain"/> call to report. The returned task never faults.
        /// </summary>
        public static Task Prefetch(params string[] resources)
        {
            var tasks = new List<Task>();
            foreach (string resource in resources ?? Array.Empty<string>())
            {
                if (resource == null) continue;
                lock (gate) if (values.ContainsKey(resource)) { tasks.Add(values[resource]); continue; }
                TextAsset asset; try { asset = Resources.Load<TextAsset>(resource); } catch (Exception) { continue; }
                if (asset != null) tasks.Add(Prefetch(resource, asset.text));
            }
            return Task.WhenAll(tasks).ContinueWith(done => { }, TaskContinuationOptions.ExecuteSynchronously);
        }
        /// <summary>Worker parse of text the caller already has (for example from Resources.LoadAsync). Never faults.</summary>
        public static Task Prefetch(string resource, string text)
        {
            if (resource == null || text == null) return Task.CompletedTask;
            Task<FoundationValue> task;
            lock (gate)
            {
                if (values.TryGetValue(resource, out var running)) return running.ContinueWith(done => { }, TaskContinuationOptions.ExecuteSynchronously);
                task = Task.Run(() => Parse(text)); values[resource] = task;
            }
            return task.ContinueWith(done => { if (done.IsFaulted || done.IsCanceled) Forget(resource, done); }, TaskContinuationOptions.ExecuteSynchronously);
        }
        static void Forget(string resource, Task<FoundationValue> task) { lock (gate) if (values.TryGetValue(resource, out var current) && current == task) values.Remove(resource); }
        /// <summary>
        /// A value computed once from an oracle (for example a decoded catalog). Recomputed only when the oracle instance
        /// changes (after Clear). The build function must be pure and its result must be immutable.
        /// </summary>
        public static T DerivedFrom<T>(FoundationValue oracle, string key, Func<FoundationValue, T> build) where T : class
        {
            if (oracle == null) throw new ArgumentNullException(nameof(oracle));
            lock (gate) if (derived.TryGetValue(key, out var known) && ReferenceEquals(known.Source, oracle)) return (T)known.Value;
            var value = build(oracle);
            lock (gate) { if (derived.TryGetValue(key, out var raced) && ReferenceEquals(raced.Source, oracle)) return (T)raced.Value; derived[key] = new Derived { Source = oracle, Value = value }; }
            return value;
        }
        public static void Clear() { lock (gate) { values.Clear(); derived.Clear(); } }
    }
}
