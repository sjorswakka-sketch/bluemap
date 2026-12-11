using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
namespace BlueMapMigration.Route
{
 public sealed partial class RouteWorldController
 {
  public StoryModel Story=>Gameplay?.Story;
  public StoryDialoguePanel DialoguePanel {get;private set;}
  public StoryQuestPanel QuestPanel {get;private set;}
  public string LastStoryService {get;private set;}="";
  public event Action<FoundationValue> StoryServiceRequested;
  object lastDialogueToken;InputFrame storyInput;double storyFrameDelta=1.0/60;IDisposable storySubscription;
  bool storyEndingPending,refreshingStory;
  // The HUD tracker (a portal search and text formatting) and the dialogue view are rebuilt only when something they read changed.
  // Every state field counts except the ones the clock and walking move each frame; the day phase is tracked on its own.
  long storyStateVersion;object storyViewState,storyViewHud,storyViewPanel,storyViewDialogue,storyViewLines,storyViewChoices;string storyViewLocale;
  long storyViewVersion=-1;int storyViewPhase=-1,storyViewStitch,storyViewLine;bool storyViewArena,storyViewReady;Func<string,string> storyTranslate;
  void InitializeStory()
  {
   Story.Translator=Translate;
   DialoguePanel=new StoryDialoguePanel(Catalog,Translate,T,Gameplay.FormatDialogue,BindingLabel);
   DialoguePanel.AdvanceRequested+=AdvanceDialogue;DialoguePanel.ChoiceRequested+=ChooseDialogue;DialoguePanel.CloseRequested+=CloseModal;
   QuestPanel=new StoryQuestPanel(Catalog,Translate,T,BindingLabel);QuestPanel.ToggleFocusRequested+=ToggleStoryFocus;QuestPanel.CloseRequested+=CloseModal;
   Story.EffectRequested+=StoryEffect;Story.DialogueChanged+=SyncDialogue;Story.ExternalActionHandler=HandleStoryExternal;
   // StoryModel already forwards focus saves through Gameplay.SaveRequested.
   storySubscription=Gameplay.State.Events.Subscribe<FoundationStateChanged>(change=>
   {if(change.Field!="play_time"&&change.Field!="day_time"&&change.Field!="pos")storyStateVersion++;
    if((change.Field=="inventory"||change.Field=="flags")&&!Story.IsExecuting&&!refreshingStory){refreshingStory=true;try{Story.RefreshQuests();}finally{refreshingStory=false;}}});
   lastDialogueToken=null;storyInput=null;storyEndingPending=false;LastStoryService="";RefreshStoryViews();
  }
  void DetachStory()
  {
   storySubscription?.Dispose();storySubscription=null;
   if(Story!=null){Story.EffectRequested-=StoryEffect;Story.DialogueChanged-=SyncDialogue;Story.ExternalActionHandler=null;}
   if(DialoguePanel!=null){DialoguePanel.AdvanceRequested-=AdvanceDialogue;DialoguePanel.ChoiceRequested-=ChooseDialogue;DialoguePanel.CloseRequested-=CloseModal;DialoguePanel.SetView(null);}
   if(QuestPanel!=null){QuestPanel.ToggleFocusRequested-=ToggleStoryFocus;QuestPanel.CloseRequested-=CloseModal;QuestPanel.Close();}
   DialoguePanel=null;QuestPanel=null;lastDialogueToken=null;storyInput=null;ResetStoryObjectWork();InvalidateStoryViews();
  }
  bool InteractStoryResident(RouteTarget target)
  {
   bool opened=target.Kind=="coast_resident"?Story.TalkCoastResident(target.Id):target.Kind=="village_actor"?Story.TalkVillageActor(target.Id):Story.TalkSupperActor(target.Id,target.Fields.Require("role").AsString());
   SyncDialogue();if(opened)DialoguePanel.NotifyOpened(storyInput);return opened;
  }
  void SyncStoryDialogue()
  {
   if(DialoguePanel==null)return;var d=Gameplay.Dialogue;
   DialoguePanel.SetView(d==null?null:new StoryDialogueView{Token=d,Id=d.Id,Speaker=d.Speaker,Lines=d.Lines,Choices=d.Choices.Select(c=>c.Text).ToArray(),ChoicesReady=d.ChoicesReady,FromData=d.FromData,LineIndex=DialogueLineIndex});
  }
  public void RefreshStoryViews(bool includeJournal=true)
  {
   if(Story==null||QuestPanel==null)return;
   KeepStoryInputs();
   if(includeJournal)QuestPanel.SetEntries(Story.Journey.QuestOrder.Select(id=>new StoryQuestEntry{Id=id,Title=Story.Journey.QuestTitle(id),Status=Story.Journey.QuestStatusText(id),Detail=Story.Journey.QuestDetail(id),IsDone=Story.QuestState(id)=="done",IsMain=StoryModel.G(Story.Catalogs.Require("quests").Require(id),"main",FoundationValue.Boolean(false)).AsBool(),IsFocused=Story.FocusedQuest==id}).ToArray());
   Hud.StoryTrackerText=Story.HudTrackedText;SyncDialogue();RememberStoryViews();
  }
  /// <summary>Forget what the tracker and dialogue were built from, so the next frame rebuilds them.</summary>
  public void InvalidateStoryViews(){storyViewVersion=-1;storyViewState=null;}
  /// <summary>Drops every steady-state frame cache of the route (story views, garden tiles, water text, outlined enemy bodies); all rebuild on the next frame.</summary>
  public void InvalidateFrameCaches(){InvalidateStoryViews();InvalidateGardenWorld();outlinedBodies.Clear();}
  void KeepStoryInputs()
  {
   if(storyTranslate==null)storyTranslate=Translate;if(!ReferenceEquals(Story.Translator,storyTranslate))Story.Translator=storyTranslate;Story.ArenaActive=Access?.ArenaRunActive??false;
   Story.Journey.Stamina=World.Motor.Stamina.Stamina;Story.Journey.StaminaCapacity=World.Motor.Stamina.Capacity;
  }
  static int StoryPhase(double time){double t=time-Math.Floor(time);return t<.17||t>=.95?0:t<.52?1:t<.72?2:3;}
  void RememberStoryViews()
  {
   var state=Gameplay.State;var d=Gameplay.Dialogue;storyViewState=state;storyViewVersion=storyStateVersion;storyViewPhase=StoryPhase(state.DayTime);storyViewLocale=Locale;
   storyViewArena=Story.ArenaActive;storyViewStitch=Story.PendingSupperStitch;storyViewHud=Hud;storyViewPanel=DialoguePanel;
   storyViewDialogue=d;storyViewLine=DialogueLineIndex;storyViewReady=d!=null&&d.ChoicesReady;storyViewLines=d?.Lines;storyViewChoices=d?.Choices;
  }
  /// <summary>True when the tracker or dialogue may read differently than when they were last built.</summary>
  bool StoryViewsStale()
  {
   var state=Gameplay.State;var d=Gameplay.Dialogue;
   // A finished game measures its play time in a check, so it keeps the old every-frame rebuild.
   if(!ReferenceEquals(storyViewState,state)||storyViewVersion!=storyStateVersion||state.Flag("game_completed"))return true;
   if(storyViewPhase!=StoryPhase(state.DayTime)||!String.Equals(storyViewLocale,Locale,StringComparison.Ordinal))return true;
   if(storyViewArena!=(Access?.ArenaRunActive??false)||storyViewStitch!=Story.PendingSupperStitch||!ReferenceEquals(storyViewHud,Hud)||!ReferenceEquals(storyViewPanel,DialoguePanel))return true;
   return !ReferenceEquals(storyViewDialogue,d)||storyViewLine!=DialogueLineIndex||storyViewReady!=(d!=null&&d.ChoicesReady)||!ReferenceEquals(storyViewLines,d?.Lines)||!ReferenceEquals(storyViewChoices,d?.Choices);
  }
  void ToggleStoryFocus(string id){if(Story.ToggleFocus(id)){OnSound("select");RefreshStoryViews();}else OnSound("error");}
  void TickStory(double delta)
  {
   if(Story==null||DialoguePanel==null)return;storyFrameDelta=delta;FlushStoryObjectActions();if(Modal=="quests"||StoryViewsStale())RefreshStoryViews(Modal=="quests");else KeepStoryInputs();DialoguePanel.SetControllerActive(ControllerActive);QuestPanel.SetControllerActive(ControllerActive);DialoguePanel.Tick(delta);QuestPanel.Tick(delta);
   TickStoryObjectWork(delta);
   if(storyEndingPending&&!Story.IsExecuting){storyEndingPending=false;CloseModal();CompleteKingEnding();}
  }
  void StoryEffect(StoryEffect effect)
  {
   switch(effect.Kind)
   {
    case "full_rest":World.Motor.Stamina.Reset();UpdateInventoryContext();break;
    case "toast":string message=effect.Payload.AsString();if(!message.StartsWith("Gekregen:",StringComparison.Ordinal)&&!message.StartsWith("Obtained:",StringComparison.Ordinal)&&!message.StartsWith("Received:",StringComparison.Ordinal))ShowMessage(message);break;
    case "world_action":var a=effect.Payload.Items;switch(a[0].AsString()){case "music":World.PlayRouteMusic(a[1].AsString());break;case "boss_start":OnSound("boss");World.PlayRouteMusic("boss");Encounter?.ActivateBosses();break;}break;
    case "ending_requested":storyEndingPending=true;break;
    case "shop_requested":LastStoryService="shop:"+effect.Payload.AsString();StoryServiceRequested?.Invoke(StoryModel.A(StoryModel.S("shop"),effect.Payload));pendingShop=effect.Payload.AsString();break;
   }
  }
  bool HandleStoryExternal(FoundationValue action)
  {
   if(action.Items[0].AsString()=="rf_choose")return RememberStoryChoice(action.Items[1].AsString());
   if(HandleAreaExternal(action.Items[0].AsString(),action))return true;
   if(HandleArenaExternal(action.Items[0].AsString(),action))return true;
   if(HandleServiceExternal(action.Items[0].AsString()))return true;
   // Source contextual commands without their required live actor are no-ops; retain the complete payload for its owning later phase.
   LastStoryService=action.Items[0].AsString();StoryServiceRequested?.Invoke(action);
   ShowMessage(T("Deze activiteit wordt aangesloten in de bijbehorende migratiefase.","This activity will be connected in its corresponding migration phase."));return false;
  }
 }
}
