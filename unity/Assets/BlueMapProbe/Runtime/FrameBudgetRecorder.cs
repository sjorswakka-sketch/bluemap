using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Route;
using Unity.Profiling;
using UnityEngine;

namespace BlueMapMigration.Probe
{
    /// <summary>
    /// Records every frame's real duration, main-thread GC allocation and gen-0 collections, tagged with the current phase
    /// (boot, begin, travel:&lt;map&gt;, idle, map-panel ...). Runs first in the frame, so a sample is the frame that just ended,
    /// attributed to the phase that was current when it ended. Also keeps named timings (per travel, per begin, per save)
    /// and named counters other systems register (for example repository parses or picture decodes).
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class FrameBudgetRecorder : MonoBehaviour
    {
        public struct Sample {public float Milliseconds;public long AllocatedBytes;public int Collections;public int Phase;}
        [Serializable] public sealed class PhaseStats
        {
            public string phase="";
            public int frames,framesOver50Ms,framesOver100Ms,framesOver250Ms,gcCollections;
            public float worstMs,averageMs,p50Ms,p95Ms,p99Ms;
            public long allocatedBytes;
            public float allocatedBytesPerFrame;
        }
        [Serializable] public sealed class Timing {public string name="",phase="";public float milliseconds;}
        [Serializable] public sealed class CounterValue {public string name="";public long value;}

        public const int MaxSamples=200000;
        public static FrameBudgetRecorder Instance {get;private set;}
        /// <summary>The phase new frames are tagged with.</summary>
        public static string Phase {get=>Instance==null?"":Instance.phases[Instance.phase];set{if(Instance!=null)Instance.phase=Instance.PhaseIndex(value);}}
        /// <summary>Which counter feeds AllocatedBytes: GC.GetAllocatedBytesForCurrentThread, ProfilerRecorder or none.</summary>
        public static string AllocationSource {get;private set;}="none";
        private static readonly Dictionary<string,Func<long>> counters=new Dictionary<string,Func<long>>(StringComparer.Ordinal);

        private readonly List<string> phases=new List<string>{"boot"};
        private readonly Dictionary<string,int> phaseIndex=new Dictionary<string,int>(StringComparer.Ordinal){{"boot",0}};
        private readonly List<Sample> samples=new List<Sample>(4096);
        private readonly List<Timing> timings=new List<Timing>();
        private int phase;
        private double last=-1;
        private long lastAllocated;
        private int lastCollections;
        private bool threadCounter;
        private ProfilerRecorder gcInFrame,mainThread;
        public IReadOnlyList<Sample> Samples=>samples;
        public IReadOnlyList<Timing> Timings=>timings;
        public IReadOnlyList<string> Phases=>phases;
        public int Count=>samples.Count;
        /// <summary>Main Thread time of the last frame in ms from the profiler counter, or -1 when the player does not offer it.</summary>
        public float LastMainThreadMs=>mainThread.Valid&&mainThread.Count>0?mainThread.LastValue/1e6f:-1;

        /// <summary>Creates (or returns) the single recorder; it survives scene changes and is removed by Stop.</summary>
        public static FrameBudgetRecorder Begin(string phase="boot")
        {
            if(Instance==null){var go=new GameObject("BlueMap frame budget recorder");DontDestroyOnLoad(go);Instance=go.AddComponent<FrameBudgetRecorder>();}
            Phase=phase;return Instance;
        }
        public static void Stop(){if(Instance!=null)Destroy(Instance.gameObject);Instance=null;}
        /// <summary>Registers a counter read before and after measured sections (deltas are reported). Re-registering replaces it.</summary>
        public static void RegisterCounter(string name,Func<long> read){if(string.IsNullOrEmpty(name)||read==null)return;lock(counters)counters[name]=read;}
        public static void UnregisterCounter(string name){if(name!=null)lock(counters)counters.Remove(name);}
        /// <summary>Forgets every registered counter (between probe cases, so no closure keeps an old world alive).</summary>
        public static void ClearCounters(){lock(counters)counters.Clear();}
        /// <summary>Current values of every registered counter (a failing counter reads -1).</summary>
        public static CounterValue[] ReadCounters()
        {
            KeyValuePair<string,Func<long>>[] all;lock(counters)all=counters.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray();
            return all.Select(p=>{long v;try{v=p.Value();}catch(Exception){v=-1;}return new CounterValue{name=p.Key,value=v};}).ToArray();
        }
        public static CounterValue[] CounterDelta(CounterValue[] before,CounterValue[] after)
            =>after.Select(a=>{var b=before.FirstOrDefault(x=>x.name==a.name);return new CounterValue{name=a.name,value=b==null||b.value<0||a.value<0?-1:a.value-b.value};}).ToArray();
        /// <summary>Adds a named wall-clock timing (per travel, per begin, per save).</summary>
        public static void Record(string name,double milliseconds){if(Instance!=null)Instance.timings.Add(new Timing{name=name??"",phase=Phase,milliseconds=(float)milliseconds});}
        /// <summary>Sample index to measure a window from (use with Stats(from, to)).</summary>
        public static int Mark=>Instance==null?0:Instance.samples.Count;

        private int PhaseIndex(string name)
        {
            name=string.IsNullOrEmpty(name)?"idle":name;
            if(!phaseIndex.TryGetValue(name,out int index)){index=phases.Count;phases.Add(name);phaseIndex[name]=index;}
            return index;
        }
        private void Awake()
        {
            if(Instance!=null&&Instance!=this){Destroy(gameObject);return;}
            Instance=this;
            // Trust the thread counter only when it really moves (some runtimes return a constant), else fall back to the profiler.
            try{long before=GC.GetAllocatedBytesForCurrentThread();var test=new byte[4096];GC.KeepAlive(test);threadCounter=GC.GetAllocatedBytesForCurrentThread()>before;}catch(Exception){threadCounter=false;}
            AllocationSource=threadCounter?"GC.GetAllocatedBytesForCurrentThread":"none";
            try{gcInFrame=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");}catch(Exception){}
            try{mainThread=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread",15);}catch(Exception){}
            if(!threadCounter&&gcInFrame.Valid)AllocationSource="ProfilerRecorder GC Allocated In Frame";
            lastAllocated=threadCounter?GC.GetAllocatedBytesForCurrentThread():0;lastCollections=GC.CollectionCount(0);
            LoadingRun.StageTimed+=OnStage;
        }
        private void OnStage(LoadingKind kind,string stage,double ms)=>timings.Add(new Timing{name="stage:"+kind+":"+stage,phase=phases[phase],milliseconds=(float)ms});
        private void Update()
        {
            double now=LoadingRun.Now;
            long allocated=threadCounter?GC.GetAllocatedBytesForCurrentThread():0;int collections=GC.CollectionCount(0);
            if(last>=0&&samples.Count<MaxSamples)
            {
                long bytes=threadCounter?Math.Max(0,allocated-lastAllocated):gcInFrame.Valid?gcInFrame.LastValue:-1;
                samples.Add(new Sample{Milliseconds=(float)((now-last)*1000),AllocatedBytes=bytes,Collections=collections-lastCollections,Phase=phase});
            }
            last=now;lastAllocated=allocated;lastCollections=collections;
        }
        private void OnDestroy()
        {
            LoadingRun.StageTimed-=OnStage;
            if(gcInFrame.Valid)gcInFrame.Dispose();if(mainThread.Valid)mainThread.Dispose();
            if(Instance==this)Instance=null;
        }

        /// <summary>Statistics over the samples from index from (inclusive) to to (exclusive), optionally only one phase.</summary>
        public PhaseStats Stats(int from,int to,string onlyPhase=null,string label=null)
        {
            from=Mathf.Clamp(from,0,samples.Count);to=Mathf.Clamp(to,from,samples.Count);
            int wanted=onlyPhase==null?-1:phaseIndex.TryGetValue(onlyPhase,out int found)?found:-2;
            var picked=new List<Sample>(to-from);
            for(int i=from;i<to;i++)if(wanted==-1||samples[i].Phase==wanted)picked.Add(samples[i]);
            return Summarise(picked,label??onlyPhase??"window");
        }
        /// <summary>Statistics per phase over everything recorded.</summary>
        public PhaseStats[] AllPhases()=>phases.Select((name,index)=>Summarise(samples.Where(s=>s.Phase==index).ToList(),name)).Where(s=>s.frames>0).ToArray();
        public static PhaseStats Summarise(List<Sample> picked,string label)
        {
            var stats=new PhaseStats{phase=label??"",frames=picked.Count};
            if(picked.Count==0)return stats;
            var ms=picked.Select(s=>s.Milliseconds).OrderBy(v=>v).ToArray();
            stats.worstMs=ms[ms.Length-1];stats.averageMs=ms.Average();
            stats.p50Ms=Percentile(ms,.50f);stats.p95Ms=Percentile(ms,.95f);stats.p99Ms=Percentile(ms,.99f);
            stats.framesOver50Ms=ms.Count(v=>v>50);stats.framesOver100Ms=ms.Count(v=>v>100);stats.framesOver250Ms=ms.Count(v=>v>250);
            bool known=picked.All(s=>s.AllocatedBytes>=0);
            stats.allocatedBytes=known?picked.Sum(s=>s.AllocatedBytes):-1;
            stats.allocatedBytesPerFrame=known?(float)stats.allocatedBytes/picked.Count:-1;
            stats.gcCollections=picked.Sum(s=>s.Collections);
            return stats;
        }
        /// <summary>Nearest-rank percentile of sorted values.</summary>
        public static float Percentile(float[] sorted,float fraction)
        {
            if(sorted==null||sorted.Length==0)return 0;
            int rank=Mathf.Clamp(Mathf.CeilToInt(fraction*sorted.Length)-1,0,sorted.Length-1);
            return sorted[rank];
        }
    }
}
