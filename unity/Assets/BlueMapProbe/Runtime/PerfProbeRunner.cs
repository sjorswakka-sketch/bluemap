using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Persistence;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Route;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace BlueMapMigration.Probe
{
    /// <summary>
    /// Native frame-budget probe (--probe-perf): New game ready, Continue ready, ten travels (style 2 heavy maps included),
    /// the world map open for 60 frames, idle frames and the autosave cost, with the look of the real game switched on.
    /// Writes perf-result.json next to the other results. Measurement checks decide success; budget checks are reported
    /// separately (budgets, budgetsMet) and never fail the run, so the lead can freeze them once the fixes have landed.
    /// Uses the coroutine loads when the route offers ILoadingRoutines, otherwise the synchronous APIs (the baseline).
    /// Single hook for Phase2Probe after the completion proof:
    /// var perf=PerfProbeRunner.RunIfRequested(identity,output,playerWorld,route,gallery.Catalog);while(perf.MoveNext())yield return perf.Current;
    /// </summary>
    public static class PerfProbeRunner
    {
        [Serializable] public sealed class Section
        {
            public string name="",kind="",driver="";
            public bool succeeded;
            public float readyMs,settledMs;
            public int frames,framesDuringLoad;
            public FrameBudgetRecorder.PhaseStats frameStats;
            public float[] travelPartsMs=Array.Empty<float>();
            public FrameBudgetRecorder.CounterValue[] counters=Array.Empty<FrameBudgetRecorder.CounterValue>();
        }
        [Serializable] public sealed class Result
        {
            public int schemaVersion=1;
            public BuildIdentity identity;
            public bool success,budgetsMet;
            public bool gameSaveAccessed=false;
            public string error="";
            public Phase2Probe.Check[] checks=Array.Empty<Phase2Probe.Check>();
            public Phase2Probe.Check[] budgets=Array.Empty<Phase2Probe.Check>();
            public string beginDriver="",travelDriver="",allocationSource="";
            public bool styleForced;
            public float styleOnMs,newGameReadyMs,newGameWorstFrameMs,continueReadyMs,continueWorstFrameMs;
            public string[] travelMaps=Array.Empty<string>();
            public float[] travelMs=Array.Empty<float>(),travelWorstFrameMs=Array.Empty<float>();
            public float travelMedianMs,travelWorstOfAllMs,steampeakTravelMs;
            public float worldMapP50Ms,worldMapP95Ms,worldMapP99Ms,worldMapWorstMs,worldMapAllocBytesPerFrame;
            public float idleP95Ms,idleAllocBytesPerFrame;
            public float[] autosaveMs=Array.Empty<float>();
            public float autosaveAverageMs,autosaveWorstMs;
            public Section[] sections=Array.Empty<Section>();
            public FrameBudgetRecorder.PhaseStats[] phases=Array.Empty<FrameBudgetRecorder.PhaseStats>();
            public FrameBudgetRecorder.Timing[] timings=Array.Empty<FrameBudgetRecorder.Timing>();
        }

        // Budgets for AFTER the loading fixes (G1-G7); the baseline is expected to miss several of them.
        public const float BeginReadyBudgetMs=4000,BeginWorstFrameBudgetMs=250;
        public const float TravelWorstFrameBudgetMs=250,TravelMedianBudgetMs=400,SteampeakTravelBudgetMs=900;
        public const float WorldMapFrameBudgetMs=20,IdleAllocBudgetBytes=4096,AutosaveBudgetMs=50;
        public const int WorldMapFrames=60,IdleFrames=120,Autosaves=5;
        /// <summary>The ten measured travels, from the village: style 2 heavy areas first, a revisit last.</summary>
        public static readonly string[] TravelMaps={"forest","cave","coast","ijsdal","dorstvallei","kruipmoeras","ruins","temple","steampeak","village"};
        /// <summary>Measurement checks: all must pass for success.</summary>
        public static readonly string[] RequiredChecks={"perf_recorder_sampled","perf_new_game_measured","perf_continue_measured","perf_travels_measured","perf_world_map_measured","perf_idle_measured","perf_autosave_measured","perf_no_personal_saves_used"};
        /// <summary>Budget check names the lead can freeze later; reported in budgets, never in checks.</summary>
        public static readonly string[] BudgetChecks={"perf_budget_new_game_ready","perf_budget_new_game_worst_frame","perf_budget_continue_ready","perf_budget_continue_worst_frame","perf_budget_loading_picture_updates","perf_budget_travel_worst_frame","perf_budget_travel_median_wall","perf_budget_steampeak_wall","perf_budget_world_map_frame","perf_budget_world_map_parses","perf_budget_idle_gc_alloc","perf_budget_autosave"};

        public static Result Last {get;private set;}
        /// <summary>The isolated profile the perf run plays in (kept open: the route still saves into it).</summary>
        public static PersistenceCoordinator Fixture {get;private set;}
        public static bool Requested=>LoadingRun.PerfProbeRequested;
        private static Action restore;

        /// <summary>The perf probe when --probe-perf is on the command line, otherwise nothing.</summary>
        public static IEnumerator RunIfRequested(BuildIdentity identity,string output,PlayerWorld world,RouteWorldController route,Phase6Catalog catalog)
        {
            if(!Requested)yield break;
            var run=Run(identity,output,world,route,catalog);
            while(true)
            {
                object current=null;bool more;
                try{more=run.MoveNext();if(more)current=run.Current;}
                catch(Exception error){Debug.LogError("Native perf proof failed: "+error);Abandon(output,error);more=false;}
                if(!more)break;yield return current;
            }
        }

        /// <summary>A failed run still restores the look and frame settings, removes the recorder and leaves a failing result.</summary>
        private static void Abandon(string output,Exception error)
        {
            try{restore?.Invoke();}catch(Exception failure){Debug.LogException(failure);}
            restore=null;
            try
            {
                if(Last!=null&&!string.IsNullOrEmpty(output)&&Path.IsPathFullyQualified(output)&&Directory.Exists(output))
                {
                    if(FrameBudgetRecorder.Instance!=null){Last.phases=FrameBudgetRecorder.Instance.AllPhases();Last.timings=FrameBudgetRecorder.Instance.Timings.ToArray();}
                    Last.success=false;Last.budgetsMet=false;Last.error=error.GetType().Name+": "+error.Message;
                    File.WriteAllText(Path.Combine(output,"perf-result.json"),JsonUtility.ToJson(Last,true));
                }
            }
            catch(Exception failure){Debug.LogException(failure);}
            FrameBudgetRecorder.Stop();
        }

        public static IEnumerator Run(BuildIdentity identity,string output,PlayerWorld world,RouteWorldController route,Phase6Catalog catalog)
        {
            Last=new Result{identity=identity};
            var checks=new List<Phase2Probe.Check>();var budgets=new List<Phase2Probe.Check>();
            void Check(string name,bool passed)
            {
                if(checks.Any(row=>row.name==name))throw new InvalidOperationException("Duplicate perf proof "+name);
                checks.Add(new Phase2Probe.Check{name=name,passed=passed});Last.checks=checks.ToArray();
                if(!passed)Debug.Log("Perf native check failed: "+name);
            }
            void Budget(string name,bool passed,string detail)
            {
                budgets.Add(new Phase2Probe.Check{name=name,passed=passed});Last.budgets=budgets.ToArray();
                Debug.Log("Perf budget "+name+": "+(passed?"met":"missed")+" "+detail);
            }
            if(string.IsNullOrEmpty(output)||!Path.IsPathFullyQualified(output))throw new IOException("Perf proof needs an absolute output directory.");
            var repository=FoundationWorldRepository.LoadRequired();
            string root=PersistencePaths.Checked(Path.Combine(output,"perf-profiles"));
            if(Directory.Exists(root))throw new IOException("Fresh perf profile required");
            // The proof starts cold, as a fresh player process would: the world, oracle, terrain and picture caches and the
            // loading-screen predictions that earlier probe cases filled are dropped (the decoded drawings stay, as after a boot).
            FoundationWorldCache.ClearAll();BlueMapMigration.Completion.PixelTerrain.Clear();RouteSourcePresentation.ClearPreloaded();LoadingDirector.ClearPredictions();
            FrameBudgetRecorder.ClearCounters();
            FrameBudgetRecorder.RegisterCounter("world_document_parses",()=>FoundationWorldCache.DocumentParses);
            FrameBudgetRecorder.RegisterCounter("world_snapshot_hits",()=>FoundationWorldCache.SnapshotHits);
            FrameBudgetRecorder.RegisterCounter("world_snapshot_misses",()=>FoundationWorldCache.SnapshotMisses);
            FrameBudgetRecorder.RegisterCounter("oracle_parses",()=>FoundationOracleCache.Parses);
            FrameBudgetRecorder.RegisterCounter("terrain_cache_hits",()=>BlueMapMigration.Completion.PixelTerrain.CacheHits);
            FrameBudgetRecorder.RegisterCounter("terrain_cache_misses",()=>BlueMapMigration.Completion.PixelTerrain.CacheMisses);
            FrameBudgetRecorder.RegisterCounter("pixel_sheets_decoded",()=>BlueMapMigration.Completion.PixelArtLibrary.Warm?BlueMapMigration.Completion.PixelArtLibrary.Shared.Packed:0);
            FrameBudgetRecorder.RegisterCounter("loading_panels_shown",()=>route.Loader!=null?route.Loader.PanelsShown:0);
            var recorder=FrameBudgetRecorder.Begin("perf-start");
            Last.allocationSource=FrameBudgetRecorder.AllocationSource;
            var routines=route as object as ILoadingRoutines;
            Last.beginDriver=Last.travelDriver=routines!=null?"routine":"sync";
            var sections=new List<Section>();
            int oldVsync=QualitySettings.vSyncCount,oldTarget=Application.targetFrameRate;
            bool oldAtmosphere=route.AtmosphereEnabled,oldLiving=route.LivingWorldEnabled,oldWater=route.WaterEffectsEnabled;
            PersistenceCoordinator fixture=null;
            restore=()=>
            {
                QualitySettings.vSyncCount=oldVsync;Application.targetFrameRate=oldTarget;
                route.CloseModal();
                route.AtmosphereEnabled=oldAtmosphere;route.LivingWorldEnabled=oldLiving;route.WaterEffectsEnabled=oldWater;
                FrameBudgetRecorder.ClearCounters();
            };
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            void Tick()=>route.Tick(Math.Min(.05,Time.unscaledDeltaTime));
            // Frames after a load until three frames in a row are under 50 ms (deferred builds and decodes land here).
            IEnumerator Settle(int minimum,int maximum)
            {
                int calm=0;
                for(int i=0;i<maximum;i++)
                {
                    if(route.Running)Tick();
                    yield return null;
                    calm=Time.unscaledDeltaTime*1000<50?calm+1:0;
                    if(i+1>=minimum&&calm>=3)yield break;
                }
            }
            IEnumerator Load(Section section,Func<bool> sync,Func<IEnumerator> routine)
            {
                int mark=FrameBudgetRecorder.Mark;var before=FrameBudgetRecorder.ReadCounters();
                var parts=(double[])RouteWorldController.TravelSeconds.Clone();
                FrameBudgetRecorder.Phase=section.name;
                var clock=Stopwatch.StartNew();int startFrame=Time.frameCount;
                if(routine!=null)
                {
                    section.driver="routine";
                    var stack=new Stack<IEnumerator>();stack.Push(routine());
                    while(stack.Count>0)
                    {
                        if(!stack.Peek().MoveNext()){stack.Pop();continue;}
                        if(stack.Peek().Current is IEnumerator nested){stack.Push(nested);continue;}
                        yield return stack.Peek().Current;
                    }
                    section.succeeded=routines.Loading!=null&&routines.Loading.Succeeded&&route.Running;
                }
                else{section.driver="sync";section.succeeded=sync();}
                section.readyMs=(float)clock.Elapsed.TotalMilliseconds;section.framesDuringLoad=Time.frameCount-startFrame;
                FrameBudgetRecorder.Record(section.name+":ready",section.readyMs);
                var settle=Settle(3,240);while(settle.MoveNext())yield return settle.Current;
                section.settledMs=(float)clock.Elapsed.TotalMilliseconds;FrameBudgetRecorder.Record(section.name+":settled",section.settledMs);
                FrameBudgetRecorder.Phase="idle";
                section.frameStats=recorder.Stats(mark,FrameBudgetRecorder.Mark,null,section.name);section.frames=section.frameStats.frames;
                section.counters=FrameBudgetRecorder.CounterDelta(before,FrameBudgetRecorder.ReadCounters());
                section.travelPartsMs=RouteWorldController.TravelSeconds.Select((v,i)=>(float)((v-parts[i])*1000)).ToArray();
                sections.Add(section);Last.sections=sections.ToArray();
                Debug.Log("Perf detail "+section.name+": driver="+section.driver+" ok="+section.succeeded+" readyMs="+section.readyMs.ToString("0.0")+" settledMs="+section.settledMs.ToString("0.0")+" worstFrameMs="+section.frameStats.worstMs.ToString("0.0")+" frames="+section.frames+" alloc="+section.frameStats.allocatedBytes);
            }
            // --- Warm-up: the real look on, as the player sees it (style 2 with the warm look and the lines is always on since 0.75) ---
            route.CloseModal();
            var styleClock=Stopwatch.StartNew();FrameBudgetRecorder.Phase="style-on";
            route.AtmosphereEnabled=true;route.LivingWorldEnabled=true;route.WaterEffectsEnabled=true;
            Last.styleOnMs=(float)styleClock.Elapsed.TotalMilliseconds;Last.styleForced=true; // kept for perf_run.py: style 2 is always on, nothing has to force it
            for(int i=0;i<10;i++){if(route.Running)Tick();yield return null;}
            Check("perf_recorder_sampled",recorder!=null&&recorder.Count>=5);

            // --- New game, then Continue on the same fresh profile ---
            Fixture?.Dispose();fixture=Fixture=new PersistenceCoordinator(repository,world.InputSource,root);
            var newGame=new Section{name="begin:new",kind="new_game"};
            var begin=Load(newGame,()=>route.BeginNew(fixture),routines==null?null:(Func<IEnumerator>)(()=>routines.BeginRoutine(fixture,true)));
            while(begin.MoveNext())yield return begin.Current;
            Last.newGameReadyMs=newGame.readyMs;Last.newGameWorstFrameMs=newGame.frameStats.worstMs;
            Check("perf_new_game_measured",newGame.succeeded&&route.Running&&newGame.frames>0);
            var resume=new Section{name="begin:continue",kind="continue"};
            var resumed=Load(resume,()=>route.BeginContinue(fixture),routines==null?null:(Func<IEnumerator>)(()=>routines.BeginRoutine(fixture,false)));
            while(resumed.MoveNext())yield return resumed.Current;
            Last.continueReadyMs=resume.readyMs;Last.continueWorstFrameMs=resume.frameStats.worstMs;
            Check("perf_continue_measured",resume.succeeded&&route.Running&&resume.frames>0);
            route.CombatSimulationEnabled=false;

            // --- Ten travels ---
            var travelled=new List<Section>();
            foreach(string map in TravelMaps)
            {
                route.CloseModal();
                if(route.Combat!=null)route.Combat.ResetTransient();
                var source=repository.Read(map);
                string spawn=source.Arrivals.FirstOrDefault(row=>row.Name=="start")?.Name??source.Arrivals[0].Name;
                var travel=new Section{name="travel:"+map,kind="travel"};
                var go=Load(travel,()=>route.TryTravel(map,spawn),routines==null?null:(Func<IEnumerator>)(()=>routines.TravelRoutine(map,spawn,false)));
                while(go.MoveNext())yield return go.Current;
                travel.succeeded&=route.Gameplay!=null&&route.Gameplay.State.MapId==map;
                travelled.Add(travel);
            }
            Last.travelMaps=travelled.Select(t=>t.name.Substring(7)).ToArray();
            Last.travelMs=travelled.Select(t=>t.readyMs).ToArray();Last.travelWorstFrameMs=travelled.Select(t=>t.frameStats.worstMs).ToArray();
            var sortedTravel=Last.travelMs.OrderBy(v=>v).ToArray();
            Last.travelMedianMs=sortedTravel.Length==0?0:sortedTravel[sortedTravel.Length/2];
            Last.travelWorstOfAllMs=Last.travelWorstFrameMs.DefaultIfEmpty(0).Max();
            Last.steampeakTravelMs=travelled.Where(t=>t.name=="travel:steampeak").Select(t=>t.readyMs).DefaultIfEmpty(0).First();
            Check("perf_travels_measured",travelled.Count==TravelMaps.Length&&travelled.All(t=>t.succeeded&&t.frames>0));

            // --- World map open for 60 frames (village) ---
            route.CloseModal();
            bool opened=route.OpenWorldMap();
            int mapMark=FrameBudgetRecorder.Mark;var mapBefore=FrameBudgetRecorder.ReadCounters();
            FrameBudgetRecorder.Phase="map-panel";
            for(int i=0;i<WorldMapFrames+1;i++){Tick();yield return null;}
            FrameBudgetRecorder.Phase="idle";
            // The first sample still holds the frame in which the panel opened; the steady panel cost is the rest.
            var mapStats=recorder.Stats(mapMark+1,FrameBudgetRecorder.Mark,"map-panel","map-panel");
            sections.Add(new Section{name="map-panel",kind="panel",driver="ongui",succeeded=opened&&route.Modal=="world_map",frames=mapStats.frames,frameStats=mapStats,
                counters=FrameBudgetRecorder.CounterDelta(mapBefore,FrameBudgetRecorder.ReadCounters())});
            Last.sections=sections.ToArray();
            Last.worldMapP50Ms=mapStats.p50Ms;Last.worldMapP95Ms=mapStats.p95Ms;Last.worldMapP99Ms=mapStats.p99Ms;Last.worldMapWorstMs=mapStats.worstMs;Last.worldMapAllocBytesPerFrame=mapStats.allocatedBytesPerFrame;
            Check("perf_world_map_measured",opened&&mapStats.frames>=WorldMapFrames-2);
            route.CloseModal();

            // --- Idle in the village ---
            for(int i=0;i<10;i++){Tick();yield return null;}
            int idleMark=FrameBudgetRecorder.Mark;FrameBudgetRecorder.Phase="idle-steady";
            for(int i=0;i<IdleFrames+1;i++){Tick();yield return null;}
            FrameBudgetRecorder.Phase="idle";
            var idle=recorder.Stats(idleMark+1,FrameBudgetRecorder.Mark,"idle-steady","idle-steady");
            Last.idleP95Ms=idle.p95Ms;Last.idleAllocBytesPerFrame=idle.allocatedBytesPerFrame;
            sections.Add(new Section{name="idle",kind="idle",driver="tick",succeeded=true,frames=idle.frames,frameStats=idle});Last.sections=sections.ToArray();
            Check("perf_idle_measured",idle.frames>=IdleFrames-2);

            // --- Autosave cost (saving stays synchronous in automated runs) ---
            var saves=new List<float>();bool allSaved=true;
            FrameBudgetRecorder.Phase="save";
            for(int i=0;i<Autosaves;i++)
            {
                route.Gameplay.State.PlayTime+=1;
                var saveClock=Stopwatch.StartNew();bool saved=route.Save();float ms=(float)saveClock.Elapsed.TotalMilliseconds;
                allSaved&=saved;saves.Add(ms);FrameBudgetRecorder.Record("save",ms);
                yield return null;
            }
            FrameBudgetRecorder.Phase="idle";
            Last.autosaveMs=saves.ToArray();Last.autosaveAverageMs=saves.Average();Last.autosaveWorstMs=saves.Max();
            Check("perf_autosave_measured",allSaved&&saves.Count==Autosaves&&!route.SaveFailed);
            Check("perf_no_personal_saves_used",PersistencePaths.Within(PersistencePaths.Checked(output),root)
                &&!PersistencePaths.Within(PersistencePaths.UnityDefault,root)&&!PersistencePaths.Within(PersistencePaths.LegacyDefault,root)
                &&fixture.Current.Snapshot.CopyOriginals().Count==0);

            // --- Budgets (detail only, never part of success) ---
            Budget("perf_budget_new_game_ready",newGame.succeeded&&newGame.readyMs<=BeginReadyBudgetMs,"readyMs="+newGame.readyMs.ToString("0.0")+" budget="+BeginReadyBudgetMs);
            Budget("perf_budget_new_game_worst_frame",newGame.succeeded&&newGame.frameStats.worstMs<=BeginWorstFrameBudgetMs,"worstFrameMs="+newGame.frameStats.worstMs.ToString("0.0")+" budget="+BeginWorstFrameBudgetMs);
            Budget("perf_budget_continue_ready",resume.succeeded&&resume.readyMs<=BeginReadyBudgetMs,"readyMs="+resume.readyMs.ToString("0.0")+" budget="+BeginReadyBudgetMs);
            Budget("perf_budget_continue_worst_frame",resume.succeeded&&resume.frameStats.worstMs<=BeginWorstFrameBudgetMs,"worstFrameMs="+resume.frameStats.worstMs.ToString("0.0")+" budget="+BeginWorstFrameBudgetMs);
            var loads=new[]{newGame,resume}.Concat(travelled).ToArray();
            Budget("perf_budget_loading_picture_updates",loads.All(s=>s.driver=="routine"&&s.framesDuringLoad>=2),"drivers="+String.Join(",",loads.Select(s=>s.driver).Distinct())+" minFramesDuringLoad="+loads.Select(s=>s.framesDuringLoad).DefaultIfEmpty(0).Min());
            Budget("perf_budget_travel_worst_frame",travelled.Count>0&&Last.travelWorstOfAllMs<=TravelWorstFrameBudgetMs,"worstFrameMs="+Last.travelWorstOfAllMs.ToString("0.0")+" budget="+TravelWorstFrameBudgetMs);
            Budget("perf_budget_travel_median_wall",travelled.Count>0&&Last.travelMedianMs<=TravelMedianBudgetMs,"medianMs="+Last.travelMedianMs.ToString("0.0")+" budget="+TravelMedianBudgetMs);
            Budget("perf_budget_steampeak_wall",Last.steampeakTravelMs>0&&Last.steampeakTravelMs<=SteampeakTravelBudgetMs,"steampeakMs="+Last.steampeakTravelMs.ToString("0.0")+" budget="+SteampeakTravelBudgetMs);
            Budget("perf_budget_world_map_frame",mapStats.frames>0&&mapStats.p99Ms<WorldMapFrameBudgetMs,"p99Ms="+mapStats.p99Ms.ToString("0.00")+" worstMs="+mapStats.worstMs.ToString("0.00")+" budget="+WorldMapFrameBudgetMs);
            long mapParses=sections.Where(row=>row.name=="map-panel").SelectMany(row=>row.counters).Where(row=>row.name=="world_document_parses").Select(row=>row.value).DefaultIfEmpty(-1).First();
            Budget("perf_budget_world_map_parses",mapParses==0,"documentParses="+mapParses+" budget=0");
            Budget("perf_budget_idle_gc_alloc",idle.allocatedBytesPerFrame>=0&&idle.allocatedBytesPerFrame<=IdleAllocBudgetBytes,"bytesPerFrame="+idle.allocatedBytesPerFrame.ToString("0")+" source="+Last.allocationSource+" budget="+IdleAllocBudgetBytes);
            Budget("perf_budget_autosave",Last.autosaveWorstMs<=AutosaveBudgetMs,"worstMs="+Last.autosaveWorstMs.ToString("0.0")+" averageMs="+Last.autosaveAverageMs.ToString("0.0")+" budget="+AutosaveBudgetMs);

            // --- Restore and write ---
            restore();restore=null;
            Last.phases=recorder.AllPhases();Last.timings=recorder.Timings.ToArray();
            Last.budgetsMet=budgets.Count==BudgetChecks.Length&&budgets.All(row=>row.passed);
            Last.success=RequiredChecks.All(name=>checks.Any(row=>row.name==name&&row.passed))&&checks.All(row=>row.passed);
            Last.checks=checks.ToArray();Last.budgets=budgets.ToArray();
            File.WriteAllText(Path.Combine(output,"perf-result.json"),JsonUtility.ToJson(Last,true));
            Debug.Log("Perf native proof: "+checks.Count+" checks, "+budgets.Count(b=>b.passed)+"/"+budgets.Count+" budgets met");
            FrameBudgetRecorder.Stop();
        }
    }
}
