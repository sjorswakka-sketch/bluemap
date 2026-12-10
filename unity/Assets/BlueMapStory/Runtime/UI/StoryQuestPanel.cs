using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using UnityEngine;
namespace BlueMapMigration.Story
{
 /// <summary>
 /// The source's five-row quest ledger with separate details and one optional persisted focus.
 /// Drawn in style 2: a parchment window over the modal dim with the title on a selected tab and the red close seal, quest rows as
 /// paper buttons (check / diamond / bullet, title in Body, status in Small) with the gold focus arrow, the details on a
 /// window_inner card (gold edge while it has focus) and the Follow button. All ledger text is Body except the status lines and hints.
 /// </summary>
 public sealed class StoryQuestPanel
 {
  public static readonly Rect PanelRect=new Rect(76,68,1000,556),ListViewportRect=new Rect(100,176,420,360),DetailsViewportRect=new Rect(546,176,490,350),FollowRect=new Rect(546,542,490,44),CloseRect=new Rect(1034,84,22,32);
  const float RowHeight=72,RowGap=6;readonly Func<string,string> translate,binding;readonly Func<string,string,string> bilingual;IReadOnlyList<StoryQuestEntry> entries=Array.Empty<StoryQuestEntry>();InputFrame lastHandled;int selected,firstRow,focus;float detailsScroll,maxDetailsScroll;double repeatWait,stickWait;bool controller;string selectedId="";
  public event Action<string> ToggleFocusRequested;public event Action CloseRequested;
  public bool IsOpen{get;private set;}public IReadOnlyList<StoryQuestEntry> Entries=>entries;public string SelectedId=>entries.Count==0?"":entries[selected].Id;public int SelectedIndex{get=>selected;set{selected=Mathf.Clamp(value,0,Math.Max(0,entries.Count-1));if(SelectedId!=selectedId){detailsScroll=0;selectedId=SelectedId;}EnsureVisible();}}public int FocusZone=>focus;public int ListScroll=>firstRow;public float DetailsScroll=>detailsScroll;public float MaxDetailsScroll=>maxDetailsScroll;public bool ControllerActive=>controller;public Rect RenderedSelectedBounds{get;private set;}=Rect.zero;public Rect SelectedScreenRect=>entries.Count==0?Rect.zero:Row(selected);public bool SelectionVisible=>entries.Count==0||StoryUi.Contains(ListViewportRect,SelectedScreenRect);public bool LayoutFits=>new[]{PanelRect,ListViewportRect,DetailsViewportRect,FollowRect,CloseRect}.All(r=>StoryUi.Contains(new Rect(0,0,1152,648),r));
  /// <summary>Bitmap-font fit of the last drawn ledger: every visible row title fits its title area (Body, else Small), every status line fits on one line and the Follow label fits the button.</summary>
  public bool TextFits{get;private set;}=true;
  public StoryQuestPanel(Phase6Catalog sourceCatalog,Func<string,string> sourceTranslator,Func<string,string,string> textTranslator,Func<string,string> bindingLabel){translate=sourceTranslator??(s=>s);bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  string T(string nl,string en)=>bilingual(nl,en);
  static float ScrollStep=>2*PixelText.LineHeight(TextTier.Body);
  /// <summary>A ledger row: indented 9 ui px inside the list viewport so the focus arrow stays inside it.</summary>
  Rect Row(int i){float indent=9*PixelUi.UiPx.x;return new Rect(ListViewportRect.x+indent,ListViewportRect.y+(i-firstRow)*RowHeight,ListViewportRect.width-indent,RowHeight-RowGap);}
  /// <summary>The scrolled text area of the details card: inside the window_inner inset with room for the rail on the right.</summary>
  static Rect DetailsTextRect{get{var ui=PixelUi.UiPx;var d=DetailsViewportRect;return new Rect(d.x+6*ui.x,d.y+5*ui.y,d.width-19*ui.x-3,d.height-11*ui.y);}}
  public void SetEntries(IReadOnlyList<StoryQuestEntry> value){string old=SelectedId;entries=value??Array.Empty<StoryQuestEntry>();int found=entries.ToList().FindIndex(e=>e.Id==old);SelectedIndex=found>=0?found:selected;}
  public void Open(){IsOpen=true;lastHandled=null;focus=0;EnsureVisible();}public void Close(){IsOpen=false;lastHandled=null;}public void SetControllerActive(bool active){controller=active;}public void SetFocus(int zone){focus=Mathf.Clamp(zone,0,3);}public void Tick(double delta){if(!double.IsFinite(delta)||delta<0)return;repeatWait=Math.Max(0,repeatWait-delta);stickWait=Math.Max(0,stickWait-delta);}
  public void MoveSelection(int amount)=>SelectedIndex=selected+amount;public void ScrollDetails(float amount)=>detailsScroll=Mathf.Clamp(detailsScroll+amount,0,maxDetailsScroll);
  void EnsureVisible(){if(selected<firstRow)firstRow=selected;if(selected>=firstRow+5)firstRow=selected-4;firstRow=Mathf.Clamp(firstRow,0,Math.Max(0,entries.Count-5));}
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;controller=frame.ControllerActive;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")||frame.Pressed("quests")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_next_tab"))focus=(focus+1)%4;if(frame.Pressed("ui_prev_tab"))focus=(focus+3)%4;
   int vertical=frame.Pressed("ui_down")?1:frame.Pressed("ui_up")?-1:0,horizontal=frame.Pressed("ui_right")?1:frame.Pressed("ui_left")?-1:0;
   if(controller&&frame.UiScroll.magnitude>.45&&stickWait<=0){if(Math.Abs(frame.UiScroll.x)>Math.Abs(frame.UiScroll.y))horizontal=Math.Sign(frame.UiScroll.x);else vertical=Math.Sign(frame.UiScroll.y);stickWait=.13;}
   if(!controller&&frame.UiScroll.y!=0){var point=StoryUi.Pointer(frame.MousePosition);if(ListViewportRect.Contains(point)){MoveSelection(frame.UiScroll.y<0?1:-1);focus=0;}else if(DetailsViewportRect.Contains(point)){ScrollDetails(frame.UiScroll.y<0?ScrollStep:-ScrollStep);focus=1;}}
   if(vertical==0&&horizontal==0&&repeatWait<=0){if(frame.Held("ui_down"))vertical=1;else if(frame.Held("ui_up"))vertical=-1;if(frame.Held("ui_right"))horizontal=1;else if(frame.Held("ui_left"))horizontal=-1;}
   if(horizontal!=0){focus=horizontal>0?1:0;repeatWait=.16;}if(vertical!=0){if(focus==0)MoveSelection(vertical);else if(focus==1)ScrollDetails(vertical*ScrollStep);else focus=vertical>0?(focus+1)%4:(focus+3)%4;repeatWait=.16;}
   if(frame.Pressed("ui_accept")||frame.Pressed("interact")){if(focus==3)CloseRequested?.Invoke();else if(entries.Count>0&&!entries[selected].IsDone)ToggleFocusRequested?.Invoke(SelectedId);}
  }
  public void Draw()
  {
   if(!IsOpen)return;RenderedSelectedBounds=Rect.zero;var e=Event.current;if(controller&&(e.isMouse||e.type==EventType.ScrollWheel))e.Use();if(!controller&&e.type==EventType.MouseDown&&e.button==1){CloseRequested?.Invoke();e.Use();return;}
   var ui=PixelUi.UiPx;float line=PixelText.LineHeight(TextTier.Body),small=PixelText.LineHeight(TextTier.Small);bool fits=true;
   PixelUi.Dim();PixelUi.Frame("window",PanelRect);
   string heading=T("Je opdrachten","Your quests");PixelUi.Tab(new Rect(PanelRect.x+14*ui.x,PanelRect.y-14*ui.y,PixelText.Measure(heading,TextTier.Body).x+14*ui.x,20*ui.y),heading,true);
   var content=PixelUi.Inset("window",PanelRect);PixelText.Draw(new Rect(content.x,content.y,content.width,ListViewportRect.y-6*ui.y-content.y),T("Volg één lopende opdracht; je avontuur blijft vrij.","Follow one active quest; your adventure stays open."),TextTier.Body,UiTones.InkQuiet,null,TextAnchor.UpperLeft,true);
   bool closeHit=PixelUi.Close(PanelRect,focus==3)||PixelUi.Clicked(CloseRect);if(!controller&&closeHit){CloseRequested?.Invoke();e.Use();}
   PixelUi.Frame("window_inner",DetailsViewportRect);if(focus==1)PixelUi.Border(DetailsViewportRect,UiTones.GoldFocus);
   if(!controller&&e.type==EventType.MouseDown&&e.button==0&&DetailsViewportRect.Contains(e.mousePosition)){focus=1;e.Use();}
   var detailsText=DetailsTextRect;
   if(entries.Count==0){var r=Row(0);PixelText.Draw(new Rect(r.x,r.y,r.width,ListViewportRect.yMax-r.y),T("Je hebt nog geen opdrachten. Praat met de mensen in het dorp!","You have no quests yet. Talk to the people in town!"),TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,true);PixelText.Draw(detailsText,T("Hier verschijnen de stappen, routes en gevolgen van ontdekte opdrachten.","Discovered quests will show their steps, routes and consequences here."),TextTier.Body,UiTones.InkQuiet,null,TextAnchor.UpperLeft,true);}
   else
   {
    for(int i=firstRow;i<Math.Min(firstRow+5,entries.Count);i++)
    {
     var q=entries[i];Rect r=Row(i);bool chosen=i==selected;string piece=chosen?(focus==0?"button_focus":"button_pressed"):"button_normal";PixelUi.Frame(piece,r);if(chosen){if(focus==0)PixelUi.FocusArrow(r);RenderedSelectedBounds=r;}
     var inner=PixelUi.Inset(piece,r);string mark=q.IsDone?"check":q.IsFocused?"diamond":"bullet";var size=PixelUi.LogicalSize(mark);PixelUi.SpriteAt(mark,new Vector2(inner.x+(10*ui.x-size.x)/2,inner.y+(line-size.y)/2));
     float tx=inner.x+12*ui.x,tw=Math.Max(0,inner.xMax-tx),th=Math.Max(line,inner.height-small);var tier=TextTier.Body;while(tier>TextTier.Small&&PixelText.Measure(q.Title,tier,tw).y>th+.01f)tier--;fits&=PixelText.Measure(q.Title,tier,tw).y<=th+.01f&&PixelText.Measure(q.Status,TextTier.Small).x<=tw+.01f;
     PixelText.Draw(new Rect(tx,inner.y,tw,th),q.Title,tier,q.IsDone?UiTones.Good:UiTones.Ink,null,TextAnchor.UpperLeft,true);PixelText.Draw(new Rect(tx,inner.yMax-small,tw,small),q.Status,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
     if(!controller&&e.type==EventType.MouseDown&&e.button==0&&new Rect(ListViewportRect.x,r.y,ListViewportRect.width,r.height).Contains(e.mousePosition)){SelectedIndex=i;focus=0;e.Use();}
    }
    float wrap=detailsText.width-2*ui.x;var lines=PixelText.Wrap(entries[selected].Detail??"",TextTier.Body,wrap);float full=lines.Count*line;maxDetailsScroll=Math.Max(0,full-detailsText.height);detailsScroll=Mathf.Clamp(detailsScroll,0,maxDetailsScroll);
    GUI.BeginGroup(detailsText);PixelText.Draw(new Rect(0,-detailsScroll,detailsText.width,Math.Max(detailsText.height,full)),string.Join("\n",lines),TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);GUI.EndGroup();StoryUi.Rail(detailsText,detailsScroll,full);StoryUi.Rail(ListViewportRect,firstRow*RowHeight,entries.Count*RowHeight);
    string follow=entries[selected].IsDone?T("Deze opdracht is afgerond","This quest is complete"):entries[selected].IsFocused?T("Stop met volgen","Stop following"):T("Volg deze opdracht","Follow this quest");fits&=PixelText.Measure(follow,TextTier.Body).x<=PixelUi.Inset("button_normal",FollowRect).width+.01f;
    if(PixelUi.Button(FollowRect,follow,focus==2,!entries[selected].IsDone)&&!controller){ToggleFocusRequested?.Invoke(SelectedId);e.Use();}
   }
   if(e.type==EventType.Repaint)TextFits=fits;
   var hint=new Rect(ListViewportRect.x,ListViewportRect.yMax+8,ListViewportRect.width,content.yMax-ListViewportRect.yMax-8);
   PixelText.Draw(hint,controller?T("↑ ↓ kiezen · → details · rechterstick scrollen · A volgen · B sluiten","↑ ↓ select · → details · right stick scroll · A follow · B close"):T("↑ ↓ kiezen · → details · muiswiel scrollen · Enter volgen · Esc sluiten","↑ ↓ select · → details · wheel scroll · Enter follow · Esc close"),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,true);
  }
 }
}
