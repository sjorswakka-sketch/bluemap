using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Farm
{
 /// <summary>
 /// Shared style-2 drawing ("hout en perkament") of the farm and home panels: list rows and button plates with the gold focus
 /// arrow in a gutter inside the row, text that falls back from Body to Small, world sprites at whole multiples on the ui-px grid
 /// and plan cells whose edges meet without gaps.
 /// </summary>
 internal static class FarmUi
 {
  /// <summary>Room inside the left of a row for the focus arrow (8 ui px), so the arrow never lies on a frame or a neighbour.</summary>
  public static float Gutter=>8*PixelUi.UiPx.x;
  public static bool Fits(string text,TextTier tier,float width,float height,bool wrap=true){var s=PixelText.Measure(text??"",tier,wrap?width:0);return s.y<=height+.5f&&(wrap||s.x<=width+.5f);}
  /// <summary>The largest tier from top down to Small that fits the rect; Small when none does.</summary>
  public static TextTier Fit(string text,float width,float height,TextTier top=TextTier.Body,bool wrap=true){var tier=top;while(tier>TextTier.Small&&!Fits(text,tier,width,height,wrap))tier--;return tier;}
  /// <summary>Text on parchment (no shadow) with the first tier that fits; true when it fits.</summary>
  public static bool Text(Rect r,string text,Color ink,TextTier top=TextTier.Body,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true)
  {var tier=Fit(text,r.width,r.height,top,wrap);PixelText.Draw(r,text,tier,ink,null,align,wrap);return Fits(text,tier,r.width,r.height,wrap);}
  /// <summary>A window title in the band above the content: Large when it fits, else Body or Small.</summary>
  public static bool Title(Rect band,string text)=>Text(band,text,UiTones.Ink,TextTier.Large,TextAnchor.MiddleLeft,false);
  /// <summary>The key hint on one Small line in quiet ink: the first variant that fits the width is drawn.</summary>
  public static void Hint(Rect line,params string[] variants)
  {string pick=variants.Length>0?variants[variants.Length-1]:"";foreach(var v in variants)if(PixelText.Advance(v,TextTier.Small)<=line.width+.5f){pick=v;break;}PixelText.Draw(line,pick,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.MiddleLeft,false);}
  /// <summary>The bottom Small line of a content rect.</summary>
  public static Rect BottomLine(Rect content)=>new Rect(content.x,content.yMax-PixelText.LineHeight(TextTier.Small),content.width,PixelText.LineHeight(TextTier.Small));
  /// <summary>The part of a row right of the arrow gutter.</summary>
  public static Rect Plate(Rect r,bool arrow)=>arrow?new Rect(r.x+Gutter,r.y,Math.Max(0,r.width-Gutter),r.height):r;
  /// <summary>Label tier of a button plate: Body when the plate is tall and wide enough for it, else Small.</summary>
  public static TextTier LabelTier(Rect plate,string label)
  {var inner=PixelUi.Inset("button_normal",plate);var ui=PixelUi.UiPx;return inner.height+3*ui.y>=PixelText.LineHeight(TextTier.Body)-.5f&&PixelText.Measure(label??"",TextTier.Body).x<=inner.width+4*ui.x+.5f?TextTier.Body:TextTier.Small;}
  /// <summary>
  /// A button plate (button_normal / _focus / _disabled) with its label in ink (a label wider than the inset may use the flat paper
  /// up to 2 ui px from the plate edge); with arrow the gold focus arrow of the focused
  /// plate sits in the gutter inside the rect. Lit shows the gold plate without the arrow (the chosen entry while focus is elsewhere).
  /// Draw only: the panels keep their own click handling. True when the label fits the plate.
  /// </summary>
  public static bool Button(Rect r,string label,bool focus,bool enabled=true,bool arrow=true,bool lit=false)
  {
   var plate=Plate(r,arrow);PixelUi.Frame("button",plate,!enabled?UiState.Disabled:focus||lit?UiState.Focus:UiState.Normal);if(focus&&arrow)PixelUi.FocusArrow(plate);
   var tier=LabelTier(plate,label);var inner=PixelUi.Inset("button_normal",plate);float m=2*PixelUi.UiPx.x;
   if(PixelText.Measure(label??"",tier).x>inner.width){inner.xMin=Math.Max(plate.x+m,inner.xMin-m);inner.xMax=Math.Min(plate.xMax-m,inner.xMax+m);}
   PixelText.Draw(inner,label,tier,enabled?UiTones.Ink:UiTones.InkDisabled,null,TextAnchor.MiddleCenter,false);return PixelText.Measure(label??"",tier).x<=inner.width+.5f;
  }
  /// <summary>A list row on the parchment: the chosen row lies on light paper, the focused row gets a gold line and the arrow. True when the label fits.</summary>
  public static bool Row(Rect r,string label,bool chosen,bool focus,Color? ink=null)
  {
   var plate=Plate(r,true);if(chosen)PixelUi.Fill(plate,UiTones.Tone("linen",4));if(focus){PixelUi.Border(plate,UiTones.GoldOnParchment);PixelUi.FocusArrow(plate);}
   var ui=PixelUi.UiPx;var inner=new Rect(plate.x+3*ui.x,plate.y,Math.Max(0,plate.width-6*ui.x),plate.height);
   var tier=PixelText.LineHeight(TextTier.Body)<=inner.height+.5f&&PixelText.Advance(label??"",TextTier.Body)<=inner.width+.5f?TextTier.Body:TextTier.Small;
   PixelText.Draw(inner,label,tier,ink??UiTones.Ink,null,TextAnchor.MiddleLeft,false);return PixelText.Advance(label??"",tier)<=inner.width+.5f;
  }
  /// <summary>A plan cell with both edges rounded the same way, so neighbouring cells meet on the grid without gaps.</summary>
  public static Rect Cell(Rect r){var a=PixelUi.Snap(new Rect(r.x,r.y,0,0));var b=PixelUi.Snap(new Rect(r.xMax,r.yMax,0,0));return new Rect(a.x,a.y,Math.Max(0,b.x-a.x),Math.Max(0,b.y-a.y));}
  /// <summary>
  /// A world sprite at the largest whole multiple of half its sheet px that fits the rect, on the ui-px grid (as in 0.73 and 0.74, when this
  /// divided by PixelUi.SheetScale, then 2; the ui sheets are 1x since 0.75, these pictures keep their size in the menus),
  /// centred (or standing on the bottom). A sprite larger than the rect fills the snapped rect. True when there was a sprite.
  /// </summary>
  public static bool Art(Sprite sprite,Rect box,float alpha=1,bool bottom=false)
  {
   if(sprite==null||sprite.texture==null)return false;if(Event.current==null||Event.current.type!=EventType.Repaint)return true;
   var tr=sprite.textureRect;var ui=PixelUi.UiPx;var r=Cell(box);float w=tr.width/2f,h=tr.height/2f;
   float cw=Mathf.Round(r.width/ui.x),ch=Mathf.Round(r.height/ui.y);int k=w<=0||h<=0?0:(int)Math.Floor(Math.Min(cw/w,ch/h));var place=r;
   if(k>=1){float dx=Mathf.Floor((cw-w*k)/2),dy=bottom?Mathf.Floor(ch-h*k):Mathf.Floor((ch-h*k)/2);place=new Rect(r.x+dx*ui.x,r.y+dy*ui.y,w*k*ui.x,h*k*ui.y);}
   var old=GUI.color;GUI.color=new Color(1,1,1,alpha);
   GUI.DrawTextureWithTexCoords(place,sprite.texture,new Rect(tr.x/sprite.texture.width,tr.y/sprite.texture.height,tr.width/sprite.texture.width,tr.height/sprite.texture.height));GUI.color=old;return true;
  }
  public static bool Painting=>Event.current!=null&&Event.current.type==EventType.Repaint;
 }
 /// <summary>One choice of a garden menu; an unavailable choice stays visible but cannot be picked.</summary>
 public sealed class GardenOption
 {
  public string Id,Label,Info="";public bool Enabled=true;
  public GardenOption(string id,string label,bool enabled=true,string info=""){Id=id;Label=label;Enabled=enabled;Info=info??"";}
 }
 /// <summary>
 /// The menu of the hoe and of every garden station: a title, explanatory lines and up to fourteen choices
 /// in two columns. It is rebuilt after each choice, so counts and progress are always current.
 /// </summary>
 public sealed class GardenMenu
 {
  readonly Func<string,string> binding;readonly Func<string,string,string> bilingual;
  InputFrame lastHandled,openingFrame;bool controller;int selected,pressed=-1,openedFrame=-1;
  readonly List<GardenOption> options=new List<GardenOption>();
  public static readonly Rect PanelRect=new Rect(126,44,900,560);
  public const float OptionHeight=44,ColumnWidth=420;public const int MaxOptions=14;
  public bool IsOpen {get;private set;} public string Role {get;private set;}="";public string Title {get;private set;}="";public string Body {get;private set;}="";
  public int Selected=>selected;public string SelectedId=>selected>=0&&selected<options.Count?options[selected].Id:"";
  public IReadOnlyList<string> OptionIds=>options.Select(v=>v.Id).ToArray();public IReadOnlyList<GardenOption> Options=>options;
  public Rect RenderedSelectedBounds {get;private set;}=Rect.zero;public bool BodyFits {get;private set;}=true;public int Draws {get;private set;}
  /// <summary>Every choice label fits its plate in the bitmap font, and the title and info line fit their bands (last draw).</summary>
  public bool LabelsFit {get;private set;}=true;
  /// <summary>All text of the last draw, for the glyph-coverage check.</summary>
  public string ShownText {get;private set;}="";
  public event Action<string> Chosen;public event Action CloseRequested;
  int Rows=>(options.Count+1)/2;
  /// <summary>Room under the choices for the key hint, clear of the wooden frame.</summary>
  const float Footer=42;
  /// <summary>The body height in the bitmap font (a rough line count without it); the frame grows with the text and the choices instead of leaving a tall empty panel.</summary>
  float TextHeight=>PixelText.Ready?PixelText.Measure(Body,TextTier.Body,852).y:Body.Split('\n').Sum(line=>Math.Max(1,(int)Math.Ceiling(line.Length/72.0)))*25;
  float BodyHeight=>Mathf.Clamp(TextHeight+12,50,PanelRect.height-56-46-Rows*OptionHeight-Footer-8);
  /// <summary>The drawn frame, centred inside the largest allowed panel.</summary>
  public Rect Frame{get{float height=56+BodyHeight+8+46+Rows*OptionHeight+Footer;return new Rect(PanelRect.x,PanelRect.y+(PanelRect.height-height)/2,PanelRect.width,height);}}
  float GridTop=>Frame.yMax-Footer-Rows*OptionHeight;
  public Rect OptionRect(int index)=>new Rect(PanelRect.x+24+(index%2)*(ColumnWidth+12),GridTop+(index/2)*OptionHeight,ColumnWidth,OptionHeight-6);
  public Rect InfoRect=>new Rect(PanelRect.x+24,GridTop-46,852,40);
  public Rect BodyRect=>new Rect(PanelRect.x+24,Frame.y+56,852,Math.Max(0,InfoRect.y-Frame.y-62));
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,Frame)&&BodyRect.height>=40&&Enumerable.Range(0,options.Count).All(i=>StoryUi.Contains(Frame,OptionRect(i)))&&StoryUi.Contains(Frame,InfoRect);
  public GardenMenu(Phase6Catalog sourceCatalog,Func<string,string,string> textTranslator,Func<string,string> bindingLabel){bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  /// <summary>Show a menu; when it is rebuilt for the same role the chosen entry stays under the cursor.</summary>
  public void Open(string role,string title,IEnumerable<string> lines,IEnumerable<GardenOption> choices,string focus=null)
  {
   string keep=focus??(IsOpen&&Role==role?SelectedId:null);bool fresh=!IsOpen;
   Role=role??"";Title=title??"";Body=String.Join("\n",(lines??Array.Empty<string>()).Where(v=>!String.IsNullOrEmpty(v)));options.Clear();options.AddRange(choices);
   if(options.Count>MaxOptions)throw new ArgumentException("A garden menu holds at most fourteen choices");
   IsOpen=true;pressed=-1;if(fresh)openedFrame=Time.frameCount;
   selected=options.FindIndex(v=>v.Id==keep&&v.Enabled);if(selected<0)selected=options.FindIndex(v=>v.Enabled);if(selected<0)selected=0;
  }
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;pressed=-1;}
  public void SetControllerActive(bool active){controller=active;if(active)pressed=-1;}
  public bool Enabled(string id)=>options.Any(v=>v.Id==id&&v.Enabled);
  public string Label(string id)=>options.FirstOrDefault(v=>v.Id==id)?.Label??"";
  /// <summary>Move through the two columns; unavailable choices are stepped over.</summary>
  public void Move(int dx,int dy)
  {
   if(!IsOpen||options.Count==0)return;int index=selected;
   if(dx!=0){int side=index%2==0?index+1:index-1;if(side>=0&&side<options.Count&&options[side].Enabled)index=side;}
   if(dy!=0){int next=index+dy*2;while(next>=0&&next<options.Count&&!options[next].Enabled)next+=dy*2;if(next>=0&&next<options.Count)index=next;else{int other=index%2==0?index+1:index-1;next=other+dy*2;while(next>=0&&next<options.Count&&!options[next].Enabled)next+=dy*2;if(next>=0&&next<options.Count)index=next;}}
   selected=index;
  }
  public bool Select(string id){int index=options.FindIndex(v=>v.Id==id&&v.Enabled);if(!IsOpen||index<0)return false;selected=index;return true;}
  public bool ActivateSelected(){if(!IsOpen||selected<0||selected>=options.Count||!options[selected].Enabled)return false;Chosen?.Invoke(options[selected].Id);return true;}
  public bool Choose(string id)=>Select(id)&&ActivateSelected();
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")||frame.Pressed("homestead")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_down"))Move(0,1);else if(frame.Pressed("ui_up"))Move(0,-1);else if(frame.Pressed("ui_left")||frame.Pressed("ui_right"))Move(1,0);
   if(frame.Pressed("ui_accept")||frame.Pressed("interact"))ActivateSelected();
  }
  public void Draw()
  {
   if(!IsOpen)return;Draws++;var e=Event.current;
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&(e.type==EventType.MouseDown||e.type==EventType.MouseUp))
   {
    int hit=-1;for(int i=0;i<options.Count;i++)if(options[i].Enabled&&OptionRect(i).Contains(e.mousePosition))hit=i;
    if(e.type==EventType.MouseDown){pressed=-1;if(e.button==1){e.Use();CloseRequested?.Invoke();return;}if(e.button==0&&hit>=0&&openedFrame!=Time.frameCount){pressed=hit;selected=hit;}}
    else{bool activate=e.button==0&&hit>=0&&hit==pressed;pressed=-1;if(activate){selected=hit;ActivateSelected();}}
    e.Use();if(!IsOpen)return;
   }
   // Parchment window in its wooden frame: title band, body text, the info line of the chosen entry, two columns of plates, key hint.
   var frame=Frame;PixelUi.Frame("window",frame);var content=PixelUi.Inset("window",frame);var body=BodyRect;
   bool fits=FarmUi.Title(new Rect(content.x,content.y,content.width,Math.Max(0,body.y-content.y)),Title);
   var tier=FarmUi.Fit(Body,body.width,body.height);BodyFits=FarmUi.Fits(Body,tier,body.width,body.height);PixelText.Draw(body,Body,tier,UiTones.Ink,null,TextAnchor.UpperLeft,true);
   string info=selected>=0&&selected<options.Count?options[selected].Info:"";if(info!="")fits&=FarmUi.Text(InfoRect,info,UiTones.GoldOnParchment);
   var shown=new System.Text.StringBuilder(Title).Append('\n').Append(Body).Append('\n').Append(info);
   for(int i=0;i<options.Count;i++){var r=OptionRect(i);fits&=FarmUi.Button(r,options[i].Label,selected==i&&options[i].Enabled,options[i].Enabled);if(selected==i)RenderedSelectedBounds=r;shown.Append('\n').Append(options[i].Label);}
   string hint=binding("ui_accept")+bilingual(" kiezen · "," choose · ")+binding("ui_cancel")+bilingual(" sluiten"," close");FarmUi.Hint(FarmUi.BottomLine(content),hint);
   LabelsFit=fits;ShownText=shown.Append('\n').Append(hint).ToString();
  }
 }
}
