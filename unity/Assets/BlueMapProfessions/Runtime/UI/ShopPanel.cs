using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Professions
{
 /// <summary>Native view of an original shop: the same rows, prices, one-time purchases and refusals. Drawn in style 2: a parchment
 /// window in a wooden frame, paper row buttons with the gold focus arrow and the bitmap font.</summary>
 public sealed class ShopPanel
 {
  readonly Phase6Catalog catalog;readonly ProfessionsModel model;readonly Func<string,string,string> bilingual;readonly Func<string,string> binding;
  InputFrame lastHandled,openingFrame;bool controller;int selected,pressed=-1,openedFrame=-1;float scroll;double repeatWait;IReadOnlyList<ShopRow> rows=Array.Empty<ShopRow>();
  public const float RowHeight=44;
  public static readonly Rect PanelRect=new Rect(276,54,600,540),ListRect=new Rect(296,146,560,280),DescriptionRect=new Rect(296,436,560,62),CloseRect=new Rect(296,534,560,40),HintRect=new Rect(296,506,560,22);
  public bool IsOpen {get;private set;} public string ShopId {get;private set;}="";
  public IReadOnlyList<ShopRow> Rows=>rows;public int Selected=>selected;public float Scroll=>scroll;public bool ControllerActive=>controller;public Rect RenderedSelectedBounds {get;private set;}=Rect.zero;
  /// <summary>Index of the close control, directly after the last shop row.</summary>
  public int CloseIndex=>rows.Count;
  public event Action CloseRequested;
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&new[]{ListRect,DescriptionRect,CloseRect,HintRect}.All(r=>StoryUi.Contains(PanelRect,r))&&ListRect.yMax<=DescriptionRect.y&&DescriptionRect.yMax<=HintRect.y&&HintRect.yMax<=CloseRect.y;
  public bool SelectionVisible{get{if(!IsOpen||selected>=rows.Count)return true;float top=selected*RowHeight-scroll;return top>=-.1f&&top+RowHeight<=ListRect.height+.1f;}}
  public ShopPanel(Phase6Catalog sourceCatalog,ProfessionsModel sourceModel,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;model=sourceModel??throw new ArgumentNullException(nameof(sourceModel));bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  string T(string nl,string en)=>bilingual(nl,en);string Tr(string source)=>model.Tr(source);
  bool Selectable(int index)=>index==rows.Count||index>=0&&index<rows.Count&&!rows[index].Owned;
  public bool Open(string shop)
  {
   if(!model.Shops.TryGet(shop??"",out _))return false;ShopId=shop;IsOpen=true;scroll=0;pressed=-1;openedFrame=Time.frameCount;Populate(0);return true;
  }
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;pressed=-1;}
  public void SetControllerActive(bool active){controller=active;if(active)pressed=-1;}
  /// <summary>Rebuilds the visible rows and keeps the focus on the row that was just used, as the source does.</summary>
  void Populate(int focus)
  {
   rows=model.ShopRows(ShopId);int first=-1;
   for(int i=0;i<rows.Count;i++)if(!rows[i].Owned&&(first<0||i==focus))first=i;
   selected=first<0?rows.Count:first;KeepVisible();
  }
  public void Refresh(){if(IsOpen)Populate(selected);}
  void KeepVisible()
  {
   float max=Math.Max(0,rows.Count*RowHeight-ListRect.height);if(selected<rows.Count){float top=selected*RowHeight;if(top<scroll)scroll=top;else if(top+RowHeight>scroll+ListRect.height)scroll=top+RowHeight-ListRect.height;}
   scroll=Mathf.Clamp(scroll,0,max);
  }
  public void MoveSelection(int amount)
  {
   if(!IsOpen||amount==0)return;int count=rows.Count+1,next=selected;
   for(int i=0;i<count;i++){next=(next+Math.Sign(amount)+count)%count;if(Selectable(next))break;}
   selected=next;KeepVisible();
  }
  public bool ActivateSelected()
  {
   if(!IsOpen)return false;pressed=-1;if(selected>=rows.Count){CloseRequested?.Invoke();return true;}
   int index=selected;bool bought=model.Buy(ShopId,rows[index].EntryIndex);Populate(index);return bought;
  }
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(double.IsFinite(delta)&&delta>0)repeatWait=Math.Max(0,repeatWait-delta);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){CloseRequested?.Invoke();return;}
   int move=frame.Pressed("ui_down")?1:frame.Pressed("ui_up")?-1:0;if(move==0&&repeatWait<=0){if(frame.Held("ui_down"))move=1;else if(frame.Held("ui_up"))move=-1;}
   if(move!=0){MoveSelection(move);repeatWait=.16;}
   if(frame.Pressed("ui_accept")||frame.Pressed("interact"))ActivateSelected();
  }
  public string Description=>selected<rows.Count?Tr(model.Inventory.ItemDescription(rows[selected].Item)):rows.All(r=>r.Owned)&&rows.Count>0?Tr("Je hebt alles gekocht!"):"";
  public void Draw()
  {
   if(!IsOpen)return;var e=Event.current;
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&e.type==EventType.ScrollWheel){scroll=Mathf.Clamp(scroll+e.delta.y*20,0,Math.Max(0,rows.Count*RowHeight-ListRect.height));e.Use();return;}
   if(!controller&&(e.type==EventType.MouseDown||e.type==EventType.MouseUp))
   {
    int hit=-1;if(ListRect.Contains(e.mousePosition)){hit=(int)((e.mousePosition.y-ListRect.y+scroll)/RowHeight);if(hit>=rows.Count)hit=-1;}else if(CloseRect.Contains(e.mousePosition)||PixelUi.CloseRect(PanelRect).Contains(e.mousePosition))hit=rows.Count;
    if(e.type==EventType.MouseDown){pressed=-1;if(e.button==1){e.Use();CloseRequested?.Invoke();return;}if(e.button==0&&hit>=0&&Selectable(hit)&&openedFrame!=Time.frameCount){pressed=hit;selected=hit;}}
    else{bool activate=e.button==0&&hit>=0&&hit==pressed;pressed=-1;if(activate){selected=hit;ActivateSelected();}}
    e.Use();if(!IsOpen)return;
   }
   // Room for the gold focus arrow (8 ui px left of a control) inside the parchment.
   var ui=PixelUi.UiPx;float arrow=9*ui.x;
   PixelUi.Dim();PixelUi.Frame("window",PanelRect);PixelUi.Close(PanelRect,selected==rows.Count);var content=PixelUi.Inset("window",PanelRect);
   // Title on the left, the purse (coin and count) on the same line at the right.
   string name=model.ShopName(ShopId),purse=ProfessionsModel.Fill(Tr("Munten: %d"),model.State.Coins);var coin=PixelUi.LogicalSize("coin");
   float head=Math.Max(PixelText.LineHeight(TextTier.Body),Math.Min(PixelText.LineHeight(TextTier.Large),ListRect.y-4-content.y)),purseWidth=PixelText.Advance(purse,TextTier.Body);
   float titleWidth=Math.Max(0,content.width-purseWidth-coin.x-12*ui.x);var titleTier=PixelText.LineHeight(TextTier.Large)<=head&&PixelText.Advance(name,TextTier.Large)<=titleWidth?TextTier.Large:TextTier.Body;
   PixelText.Draw(new Rect(content.x,content.y,titleWidth,head),name,titleTier,UiTones.Ink,null,TextAnchor.MiddleLeft,false);
   float line=PixelText.LineHeight(TextTier.Body),lineY=content.y+(head-line)/2;
   PixelUi.SpriteAt("coin",new Vector2(content.xMax-purseWidth-coin.x-3*ui.x,lineY+(line-coin.y)/2));
   PixelText.Draw(new Rect(content.xMax-purseWidth-2*ui.x,lineY,purseWidth+2*ui.x,line),purse,TextTier.Body,UiTones.GoldOnParchment,null,TextAnchor.UpperRight,false);
   // Paper row buttons; owned rows are greyed out.
   float rowWidth=ListRect.width-28-arrow;
   GUI.BeginGroup(ListRect);
   for(int i=0;i<rows.Count;i++)
   {
    var r=new Rect(arrow,i*RowHeight-scroll,rowWidth,RowHeight-6);if(r.yMax<0||r.y>ListRect.height)continue;
    var tier=PixelText.Advance(rows[i].Text,TextTier.Body)<=PixelUi.Inset("button_normal",r).width?TextTier.Body:TextTier.Small;
    PixelUi.ButtonFace(r,rows[i].Text,selected==i,!rows[i].Owned,tier);if(selected==i)RenderedSelectedBounds=new Rect(ListRect.x+r.x,ListRect.y+r.y,r.width,r.height);
   }
   GUI.EndGroup();PixelUi.RailFace(new Rect(ListRect.x,ListRect.y,ListRect.width-24,ListRect.height),scroll,rows.Count*RowHeight);
   string description=Description;var descriptionTier=PixelText.Height(description,TextTier.Body,DescriptionRect.width)<=DescriptionRect.height?TextTier.Body:TextTier.Small;
   PixelText.Draw(DescriptionRect,description,descriptionTier,UiTones.Ink);
   PixelText.Draw(HintRect,ProfessionsModel.Fill(Tr("↑ ↓ kiezen  ·  %s kopen  ·  %s sluiten"),binding("ui_accept"),binding("ui_cancel")),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.MiddleLeft,false);
   PixelUi.ButtonFace(new Rect(CloseRect.x+arrow,CloseRect.y,CloseRect.width-2*arrow,Math.Min(CloseRect.height,content.yMax-CloseRect.y)),Tr("Sluiten"),selected==rows.Count);if(selected==rows.Count)RenderedSelectedBounds=CloseRect;
  }
 }
 /// <summary>Native view of the original lake fishing: the line, the bite, the reel bar and the result card, in style 2 (fishing_bar
 /// track, fishing_zone, fishing_marker, the rising fill_fishing_progress bar and parchment cards).</summary>
 public sealed class FishingView
 {
  readonly Phase6Catalog catalog;readonly ProfessionsModel model;readonly Func<string,string,string> bilingual;readonly Func<string,string> binding;
  InputFrame lastHandled,openingFrame;bool controller,mouseHeld;
  public static readonly Rect ReelPanel=new Rect(826,120,270,400),Bar=new Rect(872,190,64,280),ProgressBar=new Rect(962,190,26,280),StatusPanel=new Rect(326,468,500,70),ResultCard=new Rect(346,150,460,300);
  public FishingSession Session {get;private set;}
  public bool IsOpen=>Session!=null&&Session.Active;public bool Holding {get;set;}
  public event Action CloseRequested;
  public bool LayoutFits=>new[]{ReelPanel,StatusPanel,ResultCard}.All(r=>StoryUi.Contains(new Rect(0,0,1152,648),r))&&StoryUi.Contains(ReelPanel,Bar)&&StoryUi.Contains(ReelPanel,ProgressBar)&&Bar.xMax<=ProgressBar.x;
  public FishingView(Phase6Catalog sourceCatalog,ProfessionsModel sourceModel,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;model=sourceModel??throw new ArgumentNullException(nameof(sourceModel));bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  string T(string nl,string en)=>bilingual(nl,en);string Tr(string source)=>model.Tr(source);
  public void Bind(FishingSession session){Session=session;Holding=false;mouseHeld=false;}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void SetControllerActive(bool active){controller=active;if(active)mouseHeld=false;}
  public void HandleInput(InputFrame frame)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);
   Holding=frame.Held("interact")||frame.Held("ui_accept")||!controller&&mouseHeld;
   if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("interact")||frame.Pressed("ui_accept"))Session.Press();
  }
  public string StatusLine
  {
   get
   {
    if(Session==null)return "";
    switch(Session.Phase)
    {
     case "cast":return T("Je werpt je lijn uit…","You cast your line…");
     case "wait":return T("Wachten op een beet…","Waiting for a bite…");
     case "bite":return T("Beet! Sla aan!","A bite! Strike!");
     case "reel":return T("Houd de vis in de groene zone.","Keep the fish inside the green zone.");
     case "result":return Session.Outcome=="gevangen"?ProfessionsModel.Fill(T("Gevangen: %s","Caught: %s"),model.ItemName(Session.CatchId)):Session.Outcome=="te_laat"?T("Te laat — de vis is weg.","Too late — the fish is gone."):T("De vis is ontsnapt.","The fish escaped.");
    }
    return "";
   }
  }
  public string HintLine
  {
   get
   {
    if(Session==null)return "";string accept=binding("interact"),cancel=binding("ui_cancel");
    switch(Session.Phase)
    {
     case "bite":return accept+T(" aanslaan"," strike");
     case "reel":return accept+T(" ingedrukt: zone omhoog · loslaten: zone zakt"," held: zone rises · released: zone sinks");
     case "result":return (Session.CanCastAgain?accept+T(" opnieuw uitwerpen · "," cast again · "):"")+cancel+T(" stoppen"," stop");
    }
    return cancel+T(" stoppen"," stop");
   }
  }
  public void Draw()
  {
   if(!IsOpen)return;var e=Event.current;
   if(e.type==EventType.MouseDown||e.type==EventType.MouseUp)
   {
    if(!controller){if(e.button==0){mouseHeld=e.type==EventType.MouseDown;if(e.type==EventType.MouseDown)Session.Press();}else if(e.button==1&&e.type==EventType.MouseDown){e.Use();CloseRequested?.Invoke();return;}}
    e.Use();if(!IsOpen)return;
   }
   var ui=PixelUi.UiPx;float bodyLine=PixelText.LineHeight(TextTier.Body);
   // Status strip: the line in ink, the key hint quieter below it.
   PixelUi.Frame("toast",StatusPanel);var status=PixelUi.Inset("toast",StatusPanel);var statusText=new Rect(status.x+3*ui.x,status.y,Math.Max(0,status.width-6*ui.x),status.height);
   PixelText.Draw(new Rect(statusText.x,statusText.y,statusText.width,bodyLine),StatusLine,TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);
   PixelText.Draw(new Rect(statusText.x,statusText.y+bodyLine,statusText.width,Math.Max(0,statusText.height-bodyLine)),HintLine,TextTier.Small,UiTones.InkQuiet);
   if(Session.Phase=="bite"){float left=Mathf.Clamp01(1f-(float)(Session.PhaseTime/Session.BiteWindow)),h=7*ui.y;PixelUi.Bar(new Rect(StatusPanel.x,StatusPanel.y-h-2,StatusPanel.width,h),left,"fill_work");}
   var reel=Session.Reel;
   if(Session.Phase=="reel"&&reel!=null)
   {
    PixelUi.Frame("window",ReelPanel);var inner=PixelUi.Inset("window",ReelPanel);string fish=model.ItemName(Session.CatchId);float room=Bar.y-2-inner.y;
    var tier=PixelText.LineHeight(TextTier.Large)<=room&&PixelText.Advance(fish,TextTier.Large)<=inner.width?TextTier.Large:TextTier.Body;
    PixelText.Draw(new Rect(inner.x,inner.y,inner.width,Math.Max(room,PixelText.LineHeight(tier))),fish,tier,UiTones.Ink,null,TextAnchor.UpperCenter,false);
    // The water track, the green zone (lit while the fish is inside), the fish marker and the catch progress rising beside it.
    PixelUi.Frame("fishing_bar",Bar);var track=PixelUi.Inset("fishing_bar",Bar);
    float zoneHeight=track.height*(float)reel.ZoneSize,zoneCentre=track.yMax-track.height*(float)reel.ZonePos;
    float zoneTop=Mathf.Clamp(zoneCentre-zoneHeight/2,track.y,track.yMax),zoneBottom=Mathf.Clamp(zoneCentre+zoneHeight/2,track.y,track.yMax);
    PixelUi.Frame("fishing_zone",new Rect(track.x,zoneTop,track.width,zoneBottom-zoneTop),reel.InZone?UiState.Selected:UiState.Normal);
    float fishY=track.yMax-track.height*(float)reel.FishPos,marker=Math.Min(13*ui.y,track.height);
    PixelUi.Icon("fishing_marker",new Rect(track.x,Mathf.Clamp(fishY-marker/2,track.y,track.yMax-marker),track.width,marker));
    PixelUi.VerticalBar(ProgressBar,(float)reel.Progress);
   }
   if(Session.Phase=="result")
   {
    bool caught=Session.Outcome=="gevangen";string piece=caught?"confirm":"window";PixelUi.Frame(piece,ResultCard);var card=PixelUi.Inset(piece,ResultCard);
    var titleTier=PixelText.Advance(StatusLine,TextTier.Large)<=card.width?TextTier.Large:TextTier.Body;float titleHeight=PixelText.LineHeight(titleTier);
    PixelText.Draw(new Rect(card.x,card.y,card.width,titleHeight),StatusLine,titleTier,UiTones.Ink,null,TextAnchor.UpperLeft,false);
    string hint=HintLine;float hintHeight=Math.Min(PixelText.Height(hint,TextTier.Small,card.width),2*PixelText.LineHeight(TextTier.Small));
    PixelText.Draw(new Rect(card.x,card.yMax-hintHeight,card.width,hintHeight),hint,TextTier.Small,UiTones.InkQuiet);
    if(caught)
    {
     string body=Tr(model.Inventory.ItemDescription(Session.CatchId))+"\n\n"+ProfessionsModel.Fill(T("Vissen: niveau %d","Fishing: level %d"),model.Level("fishing"));
     var area=new Rect(card.x,card.y+titleHeight+4*ui.y,card.width,Math.Max(0,card.yMax-hintHeight-4*ui.y-(card.y+titleHeight+4*ui.y)));
     PixelText.Draw(area,body,PixelText.Height(body,TextTier.Body,area.width)<=area.height?TextTier.Body:TextTier.Small,UiTones.Ink);
    }
   }
  }
 }
}
