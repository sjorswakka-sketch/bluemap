using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BlueMapMigration.Route
{
    /// <summary>
    /// The transition around a player-driven load (style 2 loading screen, plan section 3): a fade to the screen colour,
    /// the stages of LoadingRun.Stages with a frame between them, the loading panel when the load is predicted (per-map running
    /// average) or measured to take longer than ShowAfterMilliseconds, a minimum panel time against flicker, and a fade back.
    /// A stage error shows "try again" and "to the title screen" instead of hanging. The LoadingOverlay draws what this holds.
    /// Probes never come here: their synchronous APIs run the same stage lists with LoadingRun.RunStages.
    /// </summary>
    public sealed class LoadingDirector : ILoadingProgress
    {
        public const double FadeSeconds=.15,ShowAfterMilliseconds=120,MinimumShownSeconds=.3;
        /// <summary>The live state of the load in progress or the last one (the overlay reads it; copy it to keep it).</summary>
        public LoadingState State {get;}=new LoadingState();
        /// <summary>True from the first fade frame until the fade back has ended.</summary>
        public bool Busy {get;private set;}
        /// <summary>How far the screen is covered, 0..1 (fade to the screen colour and back).</summary>
        public float Cover {get;private set;}
        /// <summary>True while the loading panel (card, bar, compass, caption) is shown.</summary>
        public bool PanelShown {get;private set;}
        /// <summary>The place being loaded (already translated), drawn under the caption; empty for none.</summary>
        public string Title {get;private set;}="";
        /// <summary>Set when a stage failed and the player has to choose: try again or go to the title screen.</summary>
        public string Error {get;private set;}="";
        public bool AwaitingChoice=>Error.Length>0;
        /// <summary>The kind of the transition in progress or the last one (set before its fade starts).</summary>
        public LoadingKind Kind {get;private set;}
        /// <summary>"nl" or "en": the caption language, read every frame.</summary>
        public Func<string> Locale {get;set;}=()=>"nl";
        /// <summary>Start-up variant: progress and caption are set by the boot code, no stages.</summary>
        public bool Booting {get;private set;}
        public int Transitions {get;private set;}
        public int PanelsShown {get;private set;}
        public int StagesFinished {get;private set;}
        public double LastStageMilliseconds {get;private set;}
        public bool Visible=>Booting||Busy&&(Cover>0||PanelShown);
        public float DisplayProgress=>Booting?bootProgress:State.Progress;
        public LoadingCaption DisplayCaption=>Booting?bootCaption:State.Step;
        private float bootProgress;private LoadingCaption bootCaption=LoadingCaptions.Loading;
        private double shownAt;private int choice;

        // Running average of the work per load key (normally the map id), in milliseconds; kept in memory for this run only.
        private static readonly Dictionary<string,double> averages=new Dictionary<string,double>(StringComparer.Ordinal);
        /// <summary>The expected work for a key: the running average of earlier loads, else the seed (for example from the cell count).</summary>
        public static double Predict(string key,double seedMilliseconds)=>key!=null&&averages.TryGetValue(key,out var known)?known:seedMilliseconds;
        public static void Measure(string key,double milliseconds){if(key==null||!(milliseconds>=0)||double.IsInfinity(milliseconds))return;averages[key]=averages.TryGetValue(key,out var known)?known*.5+milliseconds*.5:milliseconds;}
        public static void ClearPredictions()=>averages.Clear();

        /// <summary>Boot screen: shows progress (never going back) and a caption until EndBoot.</summary>
        public void BootProgress(float progress,LoadingCaption caption){Booting=true;bootProgress=Math.Max(bootProgress,Mathf.Clamp01(progress));bootCaption=caption;}
        public void EndBoot(){Booting=false;bootProgress=0;}
        public void ChooseRetry(){if(AwaitingChoice)choice=1;}
        public void ChooseTitle(){if(AwaitingChoice)choice=2;}

        /// <summary>
        /// One transition. makeStages builds a fresh stage list (again for a retry). fadeOut fades the picture first; alwaysPanel
        /// shows the panel from the start (New game, Continue); otherwise it appears when predictedMilliseconds or the measured
        /// time passes ShowAfterMilliseconds. measureKey (or null) records the work for later predictions. interactive waits for
        /// the player's choice after an error; otherwise the load ends failed. finished hears the result when the stages are done,
        /// while the screen is still covered (before the fade back), so a caller can place the hero without a visible jump.
        /// </summary>
        public IEnumerator Transition(LoadingKind kind,string title,Func<IReadOnlyList<LoadingStage>> makeStages,bool fadeOut,bool alwaysPanel,double predictedMilliseconds,string measureKey,bool interactive,Action toTitle,Action<bool> finished)
        {
            if(makeStages==null)throw new ArgumentNullException(nameof(makeStages));
            if(Busy)throw new InvalidOperationException("A load is already running.");
            Busy=true;Kind=kind;Title=title??"";Error="";choice=0;Transitions++;Cover=fadeOut?0:1;PanelShown=false;
            try
            {
                if(alwaysPanel)ShowPanel();
                if(fadeOut&&!PanelShown)
                {
                    double start=LoadingRun.Now;
                    while(true){Cover=Mathf.Clamp01((float)((LoadingRun.Now-start)/FadeSeconds));if(Cover>=1)break;yield return null;}
                }
                // The covered screen (or the panel) is drawn once before any work starts.
                Cover=1;
                if(!PanelShown&&predictedMilliseconds>ShowAfterMilliseconds)ShowPanel();
                yield return null;
                while(true)
                {
                    if(!PanelShown&&predictedMilliseconds>ShowAfterMilliseconds)ShowPanel();
                    double began=LoadingRun.Now;
                    var run=LoadingRun.Stages(kind,Title,MakeStages(makeStages),State,this,true);
                    while(run.MoveNext())
                    {
                        if(!PanelShown&&(LoadingRun.Now-began)*1000>ShowAfterMilliseconds)ShowPanel();
                        yield return run.Current;
                    }
                    if(State.Succeeded)Measure(measureKey,(LoadingRun.Now-began)*1000);
                    if(State.Error.Length==0||!interactive)break;
                    ShowPanel();Error=State.Error;choice=0;
                    while(choice==0)yield return null;
                    Error="";
                    if(choice==2){Notify(toTitle);break;}
                }
                bool succeeded=State.Succeeded;
                if(finished!=null)Notify(()=>finished(succeeded));
                if(PanelShown)while(LoadingRun.Now-shownAt<MinimumShownSeconds)yield return null;
                PanelShown=false;Cover=1;
                double back=LoadingRun.Now;
                while(true){Cover=1-Mathf.Clamp01((float)((LoadingRun.Now-back)/FadeSeconds));if(Cover<=0)break;yield return null;}
            }
            finally{Busy=false;Cover=0;PanelShown=false;Error="";choice=0;}
        }
        /// <summary>The coroutine was stopped from outside (object disabled or destroyed): nothing stays covered or Active.</summary>
        public void Abandon()
        {
            Busy=false;Cover=0;PanelShown=false;Error="";choice=0;
            if(State.Active){State.Active=false;State.Done=true;State.Succeeded=false;State.Aborted=false;State.Error="The load was stopped.";}
        }
        // A stage list that cannot even be made becomes one failing stage, so the player gets "try again" instead of a lost callback.
        private static IReadOnlyList<LoadingStage> MakeStages(Func<IReadOnlyList<LoadingStage>> make)
        {
            try{return make()??Array.Empty<LoadingStage>();}
            catch(Exception failure){string reason=failure.Message;return new[]{new LoadingStage("prepare",1,LoadingCaptions.Loading,()=>throw new InvalidOperationException(reason,failure))};}
        }
        private void ShowPanel(){if(PanelShown)return;PanelShown=true;shownAt=LoadingRun.Now;PanelsShown++;}
        private static void Notify(Action call){if(call==null)return;try{call();}catch(Exception failure){Debug.LogException(failure);}}
        void ILoadingProgress.Begin(LoadingState state){}
        void ILoadingProgress.StageStarted(LoadingState state,LoadingStage stage){}
        void ILoadingProgress.StageProgress(LoadingState state,float fraction){}
        void ILoadingProgress.StageFinished(LoadingState state,LoadingStage stage,double milliseconds){StagesFinished++;LastStageMilliseconds=milliseconds;}
        void ILoadingProgress.End(LoadingState state){if(state.Error.Length>0)Debug.LogWarning("Loading "+state.Kind+" failed in stage "+state.StageName+": "+state.Error);}
    }
}
