using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using BlueMapMigration.Persistence;

namespace BlueMapMigration.Route
{
    /// <summary>What is being loaded; the overlay and the frame recorder use it as a tag.</summary>
    public enum LoadingKind {Boot,NewGame,Continue,Travel,Rebuild}

    /// <summary>A Dutch/English caption pair, chosen with the game's locale like RouteWorldController.T(nl,en).</summary>
    public readonly struct LoadingCaption
    {
        public readonly string Nl,En;
        public LoadingCaption(string nl,string en){Nl=nl??"";En=en??"";}
        public string Text(bool dutch)=>dutch?Nl:En;
        public string Text(string locale)=>locale=="en"?En:Nl;
    }

    /// <summary>The step captions shared by every loader (style 2 loading screen, caption layer 6).</summary>
    public static class LoadingCaptions
    {
        public static readonly LoadingCaption Loading=new LoadingCaption("Laden…","Loading…");
        public static readonly LoadingCaption Profile=new LoadingCaption("Profiel openen…","Opening the profile…");
        public static readonly LoadingCaption World=new LoadingCaption("Wereld lezen…","Reading the world…");
        public static readonly LoadingCaption Pictures=new LoadingCaption("Tekeningen laden…","Loading pictures…");
        public static readonly LoadingCaption Ground=new LoadingCaption("Grond leggen…","Laying the ground…");
        public static readonly LoadingCaption Residents=new LoadingCaption("Bewoners plaatsen…","Placing residents…");
        public static readonly LoadingCaption Light=new LoadingCaption("Licht en weer…","Light and weather…");
        public static readonly LoadingCaption Saving=new LoadingCaption("Opslaan…","Saving…");
    }

    /// <summary>
    /// One step of a load. Body returns an IEnumerator: yield null to give the picture a frame, yield a float 0..1 to report
    /// progress inside the step, yield LoadingRun.Abort to stop the load as refused (like TryTravel returning false),
    /// or yield another IEnumerator to run it in place. The weight is the measured share of the whole load.
    /// The synchronous driver ignores every other yielded value (AsyncOperation, WaitForSeconds ...): a body must finish its
    /// work without relying on frames passing, so the probes' synchronous TryTravel/BeginNew/BeginContinue stay correct.
    /// </summary>
    public sealed class LoadingStage
    {
        public readonly string Name;
        public readonly float Weight;
        public readonly LoadingCaption Caption;
        public readonly Func<IEnumerator> Body;
        public LoadingStage(string name,float weight,LoadingCaption caption,Func<IEnumerator> body)
        {
            if(string.IsNullOrEmpty(name))throw new ArgumentException("A loading stage needs a name.",nameof(name));
            if(!(weight>0)||float.IsInfinity(weight))throw new ArgumentOutOfRangeException(nameof(weight),"A loading stage needs a positive weight.");
            Name=name;Weight=weight;Caption=caption;Body=body??throw new ArgumentNullException(nameof(body));
        }
        /// <summary>A stage made from plain synchronous work (no yields inside).</summary>
        public static LoadingStage Of(string name,float weight,LoadingCaption caption,Action work)
        {if(work==null)throw new ArgumentNullException(nameof(work));return new LoadingStage(name,weight,caption,()=>Once(work));}
        private static IEnumerator Once(Action work){work();yield break;}
    }

    /// <summary>The state the loading overlay draws: title, step caption, progress 0..1 from finished stage weights, start time.</summary>
    public sealed class LoadingState
    {
        public LoadingKind Kind {get;internal set;}
        public string Title {get;internal set;}="";
        public LoadingCaption Step {get;internal set;}=LoadingCaptions.Loading;
        public float Progress {get;internal set;}
        /// <summary>Time.realtimeSinceStartup-like seconds (Stopwatch based, also valid off the main thread).</summary>
        public double StartedAt {get;internal set;}
        public int Stage {get;internal set;}
        public int StageCount {get;internal set;}
        public string StageName {get;internal set;}="";
        public bool Active {get;internal set;}
        public bool Done {get;internal set;}
        public bool Succeeded {get;internal set;}
        public bool Aborted {get;internal set;}
        public string Error {get;internal set;}="";
        public double ElapsedSeconds=>LoadingRun.Now-StartedAt;
        public string Caption(bool dutch)=>Step.Text(dutch);
        /// <summary>A detached copy, safe to keep or hand out.</summary>
        public LoadingState Copy()=>new LoadingState{Kind=Kind,Title=Title,Step=Step,Progress=Progress,StartedAt=StartedAt,Stage=Stage,StageCount=StageCount,StageName=StageName,Active=Active,Done=Done,Succeeded=Succeeded,Aborted=Aborted,Error=Error};
        internal void Reset(LoadingKind kind,string title,int count)
        {Kind=kind;Title=title??"";Step=LoadingCaptions.Loading;Progress=0;StartedAt=LoadingRun.Now;Stage=0;StageCount=count;StageName="";Active=true;Done=false;Succeeded=false;Aborted=false;Error="";}
    }

    /// <summary>What a LoadingDirector (overlay owner) receives from the stage driver. All calls happen on the main thread.</summary>
    public interface ILoadingProgress
    {
        void Begin(LoadingState state);
        void StageStarted(LoadingState state,LoadingStage stage);
        void StageProgress(LoadingState state,float fraction);
        void StageFinished(LoadingState state,LoadingStage stage,double milliseconds);
        void End(LoadingState state);
    }

    /// <summary>Implemented by the route controller once it offers coroutine loads; the perf probe uses it when present.</summary>
    public interface ILoadingRoutines
    {
        /// <summary>The state of the load in progress or the last one (read-only view; use Copy to keep it).</summary>
        LoadingState Loading {get;}
        IEnumerator BeginRoutine(PersistenceCoordinator coordinator,bool fresh);
        IEnumerator TravelRoutine(string map,string spawn,bool preservePosition=false);
    }

    /// <summary>
    /// One stage list, two drivers: Stages(...) is the coroutine for player-driven loads (yields a frame between stages),
    /// RunToCompletion(...) runs the very same enumerator in place for probes and the synchronous APIs.
    /// </summary>
    public static class LoadingRun
    {
        /// <summary>Yield this from a stage to stop the load as refused (no exception, Succeeded=false, Aborted=true).</summary>
        public static readonly object Abort=new object();
        /// <summary>Time slice for chunked work inside a stage, in milliseconds.</summary>
        public const double SliceMilliseconds=8;
        private static readonly Stopwatch clock=Stopwatch.StartNew();
        public static double Now=>clock.Elapsed.TotalSeconds;
        /// <summary>True when the player runs the perf probe (--probe-perf); only then may the overlay draw in automated runs.</summary>
        public static bool PerfProbeRequested=>perfProbeRequested??(perfProbeRequested=Array.IndexOf(Environment.GetCommandLineArgs(),"--probe-perf")>=0).Value;
        private static bool? perfProbeRequested;
        private static double lastMark;private static int lastMarkFrame=-1;private static string lastMarkLabel="";
        /// <summary>Perf probe only: logs a step that took more than 100 ms within one frame, named by the marks around it.</summary>
        public static void Mark(string label)
        {
            if(!PerfProbeRequested)return;
            double now=Now;int frame=UnityEngine.Time.frameCount;
            if(frame==lastMarkFrame&&now-lastMark>.1)UnityEngine.Debug.Log("Perf slow step "+lastMarkLabel+" -> "+label+" ms="+((now-lastMark)*1000).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture));
            lastMark=now;lastMarkFrame=frame;lastMarkLabel=label;
        }
        /// <summary>Raised after every stage with (kind, stage name, milliseconds); the frame recorder listens.</summary>
        public static event Action<LoadingKind,string,double> StageTimed;
        /// <summary>Raised when a load starts and ends (the state is live; copy it to keep it).</summary>
        public static event Action<LoadingState> Started,Finished;

        /// <summary>Runs an enumerator and every nested enumerator in place; returns false when it yielded Abort.</summary>
        public static bool RunToCompletion(IEnumerator routine,int guard=10000000)
        {
            if(routine==null)throw new ArgumentNullException(nameof(routine));
            var stack=new Stack<IEnumerator>();stack.Push(routine);int steps=0;
            while(stack.Count>0)
            {
                if(++steps>guard)throw new InvalidOperationException("A loading routine did not finish.");
                var top=stack.Peek();
                if(!top.MoveNext()){stack.Pop();continue;}
                var current=top.Current;
                if(ReferenceEquals(current,Abort))return false;
                if(current is IEnumerator nested)stack.Push(nested);
            }
            return true;
        }

        /// <summary>
        /// Drives a declared stage list. yieldFrames=true: coroutine driver (a frame between stages, inner yields pass to Unity).
        /// yieldFrames=false: wrap in RunToCompletion for the synchronous API; exceptions then propagate unchanged.
        /// In the coroutine driver an exception ends the load with Error set and is not rethrown (the overlay shows retry);
        /// in the synchronous driver the state is closed with Error set and the exception is rethrown unchanged.
        /// </summary>
        public static IEnumerator Stages(LoadingKind kind,string title,IReadOnlyList<LoadingStage> stages,LoadingState state,ILoadingProgress progress,bool yieldFrames)
        {
            if(stages==null)throw new ArgumentNullException(nameof(stages));
            if(state==null)throw new ArgumentNullException(nameof(state));
            float total=0;foreach(var stage in stages)total+=stage.Weight;
            state.Reset(kind,title,stages.Count);Notify(()=>progress?.Begin(state));Notify(()=>Started?.Invoke(state));
            float finished=0;bool aborted=false;string error="";
            for(int index=0;index<stages.Count&&!aborted&&error.Length==0;index++)
            {
                var stage=stages[index];state.Stage=index;state.StageName=stage.Name;state.Step=stage.Caption;
                Notify(()=>progress?.StageStarted(state,stage));
                double started=Now;
                var stack=new Stack<IEnumerator>();
                IEnumerator body;
                try{body=stage.Body();}catch(Exception failure){error=Describe(failure);if(!yieldFrames){Fail(state,error,progress);throw;}UnityEngine.Debug.LogException(failure);break;}
                if(body!=null)stack.Push(body);
                while(stack.Count>0)
                {
                    bool moved;object current=null;
                    try{moved=stack.Peek().MoveNext();if(moved)current=stack.Peek().Current;}
                    catch(Exception failure){error=Describe(failure);if(!yieldFrames){Fail(state,error,progress);throw;}UnityEngine.Debug.LogException(failure);break;}
                    if(!moved){stack.Pop();continue;}
                    if(ReferenceEquals(current,Abort)){aborted=true;break;}
                    if(current is IEnumerator nested){stack.Push(nested);continue;}
                    if(current is float fraction)
                    {
                        fraction=Math.Max(0,Math.Min(1,fraction));
                        state.Progress=total>0?Math.Max(state.Progress,(finished+stage.Weight*fraction)/total):0;Notify(()=>progress?.StageProgress(state,fraction));
                        if(yieldFrames)yield return null;
                        continue;
                    }
                    if(yieldFrames)yield return current;
                }
                double ms=(Now-started)*1000;
                if(aborted||error.Length>0)break;
                finished+=stage.Weight;state.Progress=total>0?Math.Min(1,finished/total):1;
                Notify(()=>progress?.StageFinished(state,stage,ms));Notify(()=>StageTimed?.Invoke(kind,stage.Name,ms));
                // Every stage boundary gives the picture at least one frame.
                if(yieldFrames&&index+1<stages.Count)yield return null;
            }
            state.Active=false;state.Done=true;state.Aborted=aborted;state.Error=error;state.Succeeded=!aborted&&error.Length==0;
            if(state.Succeeded)state.Progress=1;
            Notify(()=>progress?.End(state));Notify(()=>Finished?.Invoke(state));
            if(!yieldFrames&&aborted)yield return Abort;
        }

        /// <summary>Synchronous driver over the same stage list; true when every stage finished, exceptions propagate.</summary>
        public static bool RunStages(LoadingKind kind,string title,IReadOnlyList<LoadingStage> stages,LoadingState state,ILoadingProgress progress=null)
        {RunToCompletion(Stages(kind,title,stages,state,progress,false));return state.Succeeded;}

        /// <summary>Helper for chunked work: Due turns true once the current frame slice is used up; call Restart after yielding.</summary>
        public sealed class Slice
        {
            private readonly Stopwatch watch=Stopwatch.StartNew();private readonly double limit;
            public Slice(double milliseconds=SliceMilliseconds){limit=milliseconds;}
            public bool Due=>watch.Elapsed.TotalMilliseconds>=limit;
            public void Restart()=>watch.Restart();
        }

        private static void Fail(LoadingState state,string error,ILoadingProgress progress)
        {state.Active=false;state.Done=true;state.Succeeded=false;state.Aborted=false;state.Error=error;Notify(()=>progress?.End(state));Notify(()=>Finished?.Invoke(state));}
        /// <summary>A failing overlay or listener is logged, never allowed to break off a half-built load or leave the state Active.</summary>
        private static void Notify(Action call){try{call();}catch(Exception failure){UnityEngine.Debug.LogException(failure);}}
        private static string Describe(Exception failure)=>failure is System.Reflection.TargetInvocationException wrapped&&wrapped.InnerException!=null?wrapped.InnerException.Message:failure.Message;
    }
}
