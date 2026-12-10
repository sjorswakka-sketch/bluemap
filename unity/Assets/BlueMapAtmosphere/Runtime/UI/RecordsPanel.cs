using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Atmosphere
{
 /// <summary>One row of the achievements or bestiary book.</summary>
 public sealed class RecordRow{public string Id,Title,Detail,Mark;public bool Known;}
 /// <summary>The achievements list and the bestiary: what you earned, what you met, and what is still hidden.</summary>
 public sealed class RecordsPanel
 {
  readonly Phase6Catalog catalog;readonly Func<string,string> translate,binding;readonly Func<string,string,string> bilingual;
  InputFrame lastHandled,openingFrame;bool controller;int selected;float scroll;
  public static readonly Rect PanelRect=new Rect(96,40,960,568),ListRect=new Rect(120,116,480,410),DetailRect=new Rect(620,116,412,410);
  public const float RowHeight=41;
  public bool IsOpen {get;private set;} public string Tab {get;private set;}="achievements";public int Selected=>selected;public int Draws {get;private set;} public bool DetailFits {get;private set;}=true;
  public Func<IReadOnlyList<RecordRow>> Achievements {get;set;}=()=>Array.Empty<RecordRow>();public Func<IReadOnlyList<RecordRow>> Beasts {get;set;}=()=>Array.Empty<RecordRow>();
  public event Action CloseRequested;
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,ListRect)&&StoryUi.Contains(PanelRect,DetailRect)&&ListRect.xMax<=DetailRect.x;
  public RecordsPanel(Phase6Catalog sourceCatalog,Func<string,string> translator,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;translate=translator??(s=>s);bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  public IReadOnlyList<RecordRow> Rows=>Tab=="bestiary"?Beasts():Achievements();
  public void Open(string tab){IsOpen=true;Tab=tab=="bestiary"?"bestiary":"achievements";selected=0;scroll=0;}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;}
  public void SetControllerActive(bool active){controller=active;}
  public void SetTab(string tab){if(IsOpen){Tab=tab=="bestiary"?"bestiary":"achievements";selected=0;scroll=0;}}
  public void Move(int amount)
  {
   int count=Rows.Count;if(count==0)return;selected=Mathf.Clamp(selected+amount,0,count-1);float top=selected*RowHeight;
   if(top<scroll)scroll=top;else if(top+RowHeight>scroll+ListRect.height)scroll=top+RowHeight-ListRect.height;
  }
  public bool SelectionVisible{get{float top=selected*RowHeight-scroll;return top>=-.1f&&top+RowHeight<=ListRect.height+.1f;}}
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")||frame.Pressed("wereld_prestaties")||frame.Pressed("wereld_beestenboek")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_next_tab")||frame.Pressed("ui_prev_tab")||frame.Pressed("ui_left")||frame.Pressed("ui_right")){SetTab(Tab=="bestiary"?"achievements":"bestiary");return;}
   if(frame.Pressed("ui_down"))Move(1);else if(frame.Pressed("ui_up"))Move(-1);
   if(Math.Abs(frame.UiScroll.y)>.2f)Move(frame.UiScroll.y<0?1:-1);
  }
  /// <summary>Tabs stand on the window's top band: 16 ui px high (20 when selected) at PanelRect.y - 14 ui px.</summary>
  public static Rect TabRect(int index,bool selected){var ui=PixelUi.UiPx;return new Rect(620+index*204,PixelUi.Snap(PanelRect).y-14*ui.y,192,(selected?20:16)*ui.y);}
  /// <summary>List rows drawn in the last repaint.</summary>
  public int RowsDrawn {get;private set;}
  static TextTier FitLine(string text,float width,float height,TextTier from){var tier=from;while(tier>TextTier.Small&&(PixelText.LineHeight(tier)>height+.1f||PixelText.Measure(text,tier).x>width))tier--;return tier;}
  public void Draw()
  {
   if(!IsOpen)return;Draws++;var e=Event.current;var rows=Rows;if(selected>=rows.Count)selected=Math.Max(0,rows.Count-1);
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&e.type==EventType.ScrollWheel){Move(e.delta.y>0?1:-1);e.Use();}
   if(!controller&&e.type==EventType.MouseUp)
   {
    if(e.button==1||e.button==0&&PixelUi.CloseRect(PanelRect).Contains(e.mousePosition)){e.Use();CloseRequested?.Invoke();return;}
    if(TabRect(0,Tab=="achievements").Contains(e.mousePosition))SetTab("achievements");else if(TabRect(1,Tab=="bestiary").Contains(e.mousePosition))SetTab("bestiary");
    else if(ListRect.Contains(e.mousePosition)){int hit=(int)((e.mousePosition.y-ListRect.y+scroll)/RowHeight);if(hit>=0&&hit<rows.Count)selected=hit;}
    e.Use();rows=Rows;
   }
   int known=rows.Count(r=>r.Known);
   string[] tabs={translate("Prestaties"),translate("Beestenboek")};int chosen=Tab=="bestiary"?1:0;
   for(int i=0;i<2;i++)if(i!=chosen)PixelUi.Tab(TabRect(i,false),tabs[i],false);
   PixelUi.Frame("window",PanelRect);PixelUi.Tab(TabRect(chosen,true),tabs[chosen],true);PixelUi.Close(PanelRect);
   var content=PixelUi.Inset("window",PanelRect);string heading=tabs[chosen]+"  ·  "+known+" / "+rows.Count;float headH=ListRect.y-content.y;
   PixelText.Draw(new Rect(ListRect.x,content.y,ListRect.width,headH),heading,FitLine(heading,ListRect.width,headH,TextTier.Large),UiTones.Ink);
   // Rows leave room on the left for the focus arrow, which the group would clip otherwise.
   var ui=PixelUi.UiPx;float room=9*ui.x;var tier=PixelText.LineHeight(TextTier.Body)+6*ui.y<=RowHeight-5+.1f?TextTier.Body:TextTier.Small;int drawn=0;
   GUI.BeginGroup(ListRect);
   for(int i=0;i<rows.Count;i++)
   {
    var r=new Rect(room,i*RowHeight-scroll,ListRect.width-14-room,RowHeight-5);if(r.yMax<0||r.y>ListRect.height)continue;drawn++;
    PixelUi.ButtonFace(r,"",selected==i,true);var face=PixelUi.Inset("button_normal",r);string mark=rows[i].Mark??"";float markW=mark==""?0:PixelText.Measure(mark,TextTier.Small).x+6*ui.x;
    var label=new Rect(face.x,face.y,Math.Max(0,face.width-markW),face.height);var fit=tier;if(fit>TextTier.Small&&PixelText.Measure(rows[i].Title,fit).x>label.width)fit=TextTier.Small;
    PixelText.Draw(label,rows[i].Title,fit,rows[i].Known?UiTones.Ink:UiTones.InkDisabled,null,TextAnchor.MiddleLeft,false);
    if(mark!="")PixelText.Draw(face,mark,TextTier.Small,UiTones.GoldOnParchment,null,TextAnchor.MiddleRight,false);
   }
   GUI.EndGroup();if(e.type==EventType.Repaint)RowsDrawn=drawn;PixelUi.RailFace(new Rect(ListRect.x,ListRect.y,ListRect.width-12,ListRect.height),scroll,rows.Count*RowHeight);
   PixelUi.Frame("window_inner",DetailRect);
   if(rows.Count>0)
   {
    var card=PixelUi.Inset("window_inner",DetailRect);var row=rows[selected];float titleH=PixelText.LineHeight(TextTier.Body);
    PixelText.Draw(new Rect(card.x,card.y,card.width,titleH),row.Title,FitLine(row.Title,card.width,titleH,TextTier.Body),row.Known?UiTones.GoldOnParchment:UiTones.InkDisabled,null,TextAnchor.UpperLeft,false);
    float gap=titleH+6*ui.y;var box=new Rect(card.x,card.y+gap,card.width,Math.Max(0,card.height-gap));string detail=row.Detail??"";
    var body=TextTier.Body;while(body>TextTier.Small&&PixelText.Measure(detail,body,box.width).y>box.height)body--;DetailFits=PixelText.Measure(detail,body,box.width).y<=box.height+.5f;
    PixelText.Draw(box,detail,body,UiTones.Ink);
   }
   string hint=binding("ui_prev_tab")+" / "+binding("ui_next_tab")+bilingual(" wisselen · "," switch · ")+binding("ui_cancel")+bilingual(" sluiten"," close");
   float small=PixelText.LineHeight(TextTier.Small);PixelText.Draw(new Rect(ListRect.x,content.yMax-small,DetailRect.xMax-ListRect.x,small),hint,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
  }
 }
}
