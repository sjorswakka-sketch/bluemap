using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Farm
{
 /// <summary>The seed book: every crop with its four growth stages (style-2 garden pictures), its yield, and seeds to buy at the garden guide.</summary>
 public sealed class SeedBookPanel
 {
  readonly FarmModel model;readonly Func<string,string,string> bilingual;readonly Func<string,string> binding;
  InputFrame lastHandled,openingFrame;bool controller;int crop,action,pressedList=-1,pressedAction=-1,openedFrame=-1;bool onActions;
  public static readonly Rect PanelRect=new Rect(126,44,900,560),CardRect=new Rect(444,140,558,128),InfoRect=new Rect(444,274,558,46),DescriptionRect=new Rect(444,324,558,150),StatusRect=new Rect(150,484,852,40),CoinsRect=new Rect(150,412,270,24);
  public const int StarterIndex=8;
  public static readonly string[] ActionIds={"plant","buy1","buy5","harvest","close"};
  public bool IsOpen {get;private set;} public int Draws {get;private set;} public bool DescriptionFits {get;private set;}=true;public int StagesDrawn {get;private set;}
  /// <summary>Every list and action label fits its plate in the bitmap font, and the title, info and status lines fit (last draw).</summary>
  public bool LabelsFit {get;private set;}=true;
  /// <summary>All text of the last draw, for the glyph-coverage check.</summary>
  public string ShownText {get;private set;}="";
  public IReadOnlyList<string> CropIds=>FarmModel.SeedBook;public string CropId=>crop<CropIds.Count?CropIds[crop]:CropIds[0];
  public int ListIndex=>crop;public bool OnActions=>onActions;public string ActionId=>ActionIds[action];public Rect RenderedSelectedBounds {get;private set;}=Rect.zero;
  public event Action CloseRequested;public event Action<string> ModeChosen;public event Action<string> SoundRequested;
  public static Rect ListRect(int index)=>index==StarterIndex?new Rect(150,440,270,36):new Rect(150,104+index*38,270,34);
  public static Rect ActionRect(int index)=>new Rect(150+index*172,532,164,38);
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&new[]{CardRect,InfoRect,DescriptionRect,StatusRect,CoinsRect}.All(r=>StoryUi.Contains(PanelRect,r))&&Enumerable.Range(0,9).All(i=>StoryUi.Contains(PanelRect,ListRect(i)))
   &&Enumerable.Range(0,5).All(i=>StoryUi.Contains(PanelRect,ActionRect(i)))&&ListRect(7).yMax<=CoinsRect.y&&CoinsRect.yMax<=ListRect(StarterIndex).y&&ListRect(StarterIndex).yMax<=StatusRect.y&&StatusRect.yMax<=ActionRect(0).y&&DescriptionRect.yMax<=StatusRect.y;
  public SeedBookPanel(Phase6Catalog sourceCatalog,FarmModel sourceModel,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {model=sourceModel??throw new ArgumentNullException(nameof(sourceModel));bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  string Tr(string source)=>model.Tr(source);
  public bool Open()
  {
   var state=model.State;if(state.Ended||state.Transitioning||(state.MapId!="village"&&state.MapId!="player_home"))return false;
   IsOpen=true;crop=0;action=0;onActions=false;pressedList=pressedAction=-1;openedFrame=Time.frameCount;return true;
  }
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;pressedList=pressedAction=-1;}
  public void SetControllerActive(bool active){controller=active;if(active)pressedList=pressedAction=-1;}
  public string CropTitle{get{string group=model.GroupName(CropId);return model.CropName(CropId)+(group!=""?" · "+group:"");}}
  public string Info
  {
   get
   {
    if(CropId=="flower")return Tr("Blijvende bloemen · 60 s groei · voedsel voor bijen");var data=FarmModel.Crop(CropId);double seconds=data.Require("seconds").AsDouble(),repeat=data.TryGet("regrow",out var regrow)?regrow.AsDouble():seconds;
    long yield=data.Require("yield").AsInt64(),bonus=data.TryGet("bonus",out var extra)?extra.AsInt64():0;
    return model.Format("Eerste groei %.0f s · daarna %.0f s · bij je: %d",seconds,repeat,model.State.Count(FarmModel.SeedOf(CropId)))+"\n"+model.Format("Oogst %d · bemest %d · waterbereik %d tegel(s)",yield,yield+bonus,CropId=="apple"?2:1);
   }
  }
  public string Description
  {
   get
   {
    string text=model.Note(CropId);if(!FarmModel.Named(CropId))return text;
    text+="\n"+model.Format("Product: %s",model.Inventory.ItemName(FarmModel.OutputOf(CropId)));
    if(CropId=="carrot"||CropId=="pumpkin")text+=" · "+Tr("Tuinstoofpot in de herberg");else if(CropId=="mint")text+=" · "+Tr("Muntthee in de herberg");else if(CropId=="rosemary")text+=" · "+Tr("Balsem in de bibliotheek");
    return text;
   }
  }
  public string Status{get{string reason=model.SupplyReason();return reason!=""?reason:Tr("Koop bij de tuingids. Groenten geven zaad terug; kruiden en fruit blijven staan.");}}
  public bool CanPlant=>model.State.MapId=="village"&&model.State.Count("hs_hoe")>0&&model.State.Count(FarmModel.SeedOf(CropId))>0;
  public bool CanHarvestMode=>model.State.MapId=="village"&&model.State.Count("hs_hoe")>0;
  public bool StarterReady=>!model.HasOrchardStarter&&model.SupplyReason()==""&&model.OrchardStarterFits;
  public bool ActionEnabled(int index)
  {
   switch(ActionIds[index]){case "plant":return CanPlant;case "buy1":return model.BuyReason(CropId,1)=="";case "buy5":return model.BuyReason(CropId,5)=="";case "harvest":return CanHarvestMode;}
   return true;
  }
  public string ActionLabel(int index)
  {
   switch(ActionIds[index])
   {
    case "plant":return Tr("Kies plantstand");case "buy1":return model.Format("Koop 1 · %d munten",model.Price(CropId));case "buy5":return model.Format("Koop 5 · %d munten",model.Price(CropId)*5);
    case "harvest":return Tr("Oogststand");
   }
   return Tr("Sluiten");
  }
  public void SelectCrop(int index){if(!IsOpen)return;crop=Mathf.Clamp(index,0,StarterIndex);onActions=false;}
  public bool SelectAction(string id){int index=Array.IndexOf(ActionIds,id);if(!IsOpen||index<0||!ActionEnabled(index))return false;action=index;onActions=true;return true;}
  void MoveAction(int direction){int next=action;for(int i=0;i<ActionIds.Length;i++){next+=direction;if(next<0||next>=ActionIds.Length)return;if(ActionEnabled(next)){action=next;return;}}}
  void FocusActions(){onActions=true;if(crop==StarterIndex)crop=0;if(!ActionEnabled(action)){action=0;while(action<ActionIds.Length-1&&!ActionEnabled(action))action++;}}
  public bool Activate()
  {
   if(!IsOpen)return false;
   if(!onActions)
   {
    if(crop==StarterIndex){if(!model.OrchardStarter())return false;SoundRequested?.Invoke("select");return true;}
    FocusActions();return true;
   }
   if(!ActionEnabled(action))return false;
   switch(ActionIds[action])
   {
    case "plant":ModeChosen?.Invoke(CropId);return true;
    case "harvest":ModeChosen?.Invoke("harvest");return true;
    case "buy1":case "buy5":{bool bought=model.Buy(CropId,ActionIds[action]=="buy1"?1:5);if(bought)SoundRequested?.Invoke("select");return bought;}
   }
   CloseRequested?.Invoke();return true;
  }
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")||frame.Pressed("homestead")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_prev_tab")){onActions=false;if(crop==StarterIndex)crop=0;}
   else if(frame.Pressed("ui_next_tab"))FocusActions();
   else if(!onActions)
   {
    if(frame.Pressed("ui_down"))crop=Math.Min(StarterIndex,crop+1);else if(frame.Pressed("ui_up"))crop=Math.Max(0,crop-1);else if(frame.Pressed("ui_right")&&crop!=StarterIndex)FocusActions();
   }
   else
   {
    if(frame.Pressed("ui_right"))MoveAction(1);else if(frame.Pressed("ui_left")){int before=action;MoveAction(-1);if(before==action)onActions=false;}else if(frame.Pressed("ui_up"))onActions=false;
   }
   if(frame.Pressed("ui_accept")||frame.Pressed("interact"))Activate();
  }
  /// <summary>One frame of a style-2 garden sheet (nearest frame of the same sheet when the index is short), or null when the sheet is missing.</summary>
  static Sprite Picture(string id,int frame)=>PixelArtLibrary.Shared.TryFrames(id,out var frames)&&frames!=null&&frames.Count>0?frames[Mathf.Clamp(frame,0,frames.Count-1)]:null;
  /// <summary>The growth stage the world would show for this share of the first growth.</summary>
  public static int StageAt(double ratio)=>ratio<.2?0:ratio<.55?1:ratio<1?2:3;
  /// <summary>The growth card: a page inset with the four stages standing on a line of soil, each with its label.</summary>
  bool DrawCard(System.Text.StringBuilder shown)
  {
   PixelUi.Frame("window_inner",CardRect);var inner=PixelUi.Inset("window_inner",CardRect);string note=Tr("Groei op actieve speeltijd · droogte pauzeert veilig");
   bool fits=FarmUi.Text(new Rect(inner.x+6,inner.y,inner.width-12,PixelText.LineHeight(TextTier.Small)),note,UiTones.InkQuiet,TextTier.Small,TextAnchor.UpperLeft,false);shown.Append('\n').Append(note);
   double[] shares={0,.3,.7,1};int drawn=0;
   for(int i=0;i<4;i++)
   {
    var at=new Rect(CardRect.x+26+i*134,CardRect.y+30,64,64);PixelUi.Fill(new Rect(at.x-8,at.yMax-2,80,PixelUi.UiPx.y),UiTones.Tone("dirt",2));
    // The style-2 garden pictures the world shows (garden:* sheets). The grape vine and the bee flowers show stage i directly,
    // so the book always shows all four of their stages.
    if(CropId=="apple"){int frame=StageAt(shares[i]);var trunk=Picture("garden:apple_trunk",frame);var crown=Picture("garden:apple_crown",frame);FarmUi.Art(trunk,at,1,true);FarmUi.Art(crown,at,.95f,true);if(trunk!=null&&crown!=null)drawn++;}
    else{var sprite=Picture("garden:"+CropId,FarmModel.Named(CropId)?StageAt(shares[i]):i);if(FarmUi.Art(sprite,at,1,true))drawn++;}
    string stage=model.Format("Fase %d",i+1);fits&=FarmUi.Text(new Rect(at.x-8,at.yMax+2,90,Math.Min(20,inner.yMax-at.yMax-2)),stage,UiTones.InkQuiet,TextTier.Small,TextAnchor.UpperLeft,false);shown.Append('\n').Append(stage);
   }
   StagesDrawn=drawn;return fits;
  }
  public void Draw()
  {
   if(!IsOpen)return;Draws++;var e=Event.current;
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&(e.type==EventType.MouseDown||e.type==EventType.MouseUp))
   {
    int list=-1,act=-1;for(int i=0;i<=StarterIndex;i++)if(ListRect(i).Contains(e.mousePosition))list=i;for(int i=0;i<ActionIds.Length;i++)if(ActionRect(i).Contains(e.mousePosition)&&ActionEnabled(i))act=i;
    if(e.type==EventType.MouseDown){pressedList=pressedAction=-1;if(e.button==1){e.Use();CloseRequested?.Invoke();return;}if(e.button==0&&openedFrame!=Time.frameCount){pressedList=list;pressedAction=act;if(list>=0&&list<StarterIndex){crop=list;onActions=false;}}}
    else
    {
     bool starter=e.button==0&&list==StarterIndex&&pressedList==StarterIndex,pick=e.button==0&&act>=0&&act==pressedAction;pressedList=pressedAction=-1;
     if(starter){crop=StarterIndex;onActions=false;Activate();crop=0;}else if(pick){action=act;onActions=true;Activate();}
    }
    e.Use();if(!IsOpen)return;
   }
   // The seed book is a page on a wooden sign board: crop list left, the growth card, info and description right, the actions below.
   PixelUi.Frame("sign",PanelRect);var content=PixelUi.Inset("sign",PanelRect);var shown=new System.Text.StringBuilder();
   string heading=Tr("Zadenboek · gewassen en boomgaard");bool fits=FarmUi.Title(new Rect(150,content.y,852,Math.Max(0,ListRect(0).y-2-content.y)),heading);shown.Append(heading);
   for(int i=0;i<StarterIndex;i++){var r=ListRect(i);bool focus=!onActions&&crop==i;string name=model.CropName(CropIds[i]);fits&=FarmUi.Button(r,name,focus,true,true,onActions&&crop==i);if(focus)RenderedSelectedBounds=r;shown.Append('\n').Append(name);}
   {
    var coin=PixelUi.LogicalSize("coin");var icon=new Rect(CoinsRect.x+FarmUi.Gutter,CoinsRect.y,coin.x,CoinsRect.height);PixelUi.Icon("coin",icon);
    string coins=model.Format("Munten: %d",model.State.Coins);float x=icon.xMax+4*PixelUi.UiPx.x;fits&=FarmUi.Text(new Rect(x,CoinsRect.y,CoinsRect.xMax-x,CoinsRect.height),coins,UiTones.Ink,TextTier.Body,TextAnchor.MiddleLeft,false);shown.Append('\n').Append(coins);
   }
   {var r=ListRect(StarterIndex);bool focus=!onActions&&crop==StarterIndex;string starter=Tr("Gratis beginpakket");fits&=FarmUi.Button(r,starter,focus,StarterReady);if(focus)RenderedSelectedBounds=r;shown.Append('\n').Append(starter);}
   string title=CropTitle;fits&=FarmUi.Text(new Rect(444,104,558,32),title,UiTones.Ink,TextTier.Body,TextAnchor.MiddleLeft,false);shown.Append('\n').Append(title);
   fits&=DrawCard(shown);string info=Info;fits&=FarmUi.Text(InfoRect,info,UiTones.Ink);shown.Append('\n').Append(info);
   string description=Description;var tier=FarmUi.Fit(description,DescriptionRect.width,DescriptionRect.height);DescriptionFits=FarmUi.Fits(description,tier,DescriptionRect.width,DescriptionRect.height);
   PixelText.Draw(DescriptionRect,description,tier,UiTones.Ink,null,TextAnchor.UpperLeft,true);shown.Append('\n').Append(description);
   string status=crop==StarterIndex&&!onActions?Tr("Eenmalig: twee van elke groente en kruid, één appelboompje en één bosbessenstek."):Status;fits&=FarmUi.Text(StatusRect,status,UiTones.InkQuiet);shown.Append('\n').Append(status);
   // The action row lies side by side with narrow gaps, so focus shows as the gold plate without an arrow.
   for(int i=0;i<ActionIds.Length;i++){var r=ActionRect(i);bool enabled=ActionEnabled(i),focus=onActions&&action==i;string label=ActionLabel(i);fits&=FarmUi.Button(r,label,focus&&enabled,enabled,false);if(focus)RenderedSelectedBounds=r;shown.Append('\n').Append(label);}
   string hint=binding("ui_prev_tab")+bilingual(" lijst · "," list · ")+binding("ui_next_tab")+bilingual(" knoppen · "," buttons · ")+binding("ui_cancel")+bilingual(" sluiten"," close");
   var line=FarmUi.BottomLine(content);FarmUi.Hint(new Rect(150,line.y,852,line.height),hint);shown.Append('\n').Append(hint);
   LabelsFit=fits;ShownText=shown.ToString();
  }
 }
}
