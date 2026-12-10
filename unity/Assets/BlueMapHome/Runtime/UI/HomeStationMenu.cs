using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Farm;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Home
{
 /// <summary>The small menu of a home station: rest, design the house or design the yard.</summary>
 public sealed class HomeStationMenu
 {
  readonly Func<string,string> binding;readonly Func<string,string,string> bilingual;
  InputFrame lastHandled,openingFrame;bool controller;int selected,pressed=-1,openedFrame=-1;double repeatWait;
  readonly List<KeyValuePair<string,string>> options=new List<KeyValuePair<string,string>>();
  public static readonly Rect PanelRect=new Rect(246,150,660,348),BodyRect=new Rect(270,208,612,96);
  public const float OptionHeight=46;
  public bool IsOpen {get;private set;} public string Title {get;private set;}="";public string Body {get;private set;}="";public int Selected=>selected;
  public IReadOnlyList<string> OptionIds=>options.Select(v=>v.Key).ToArray();public Rect RenderedSelectedBounds {get;private set;}=Rect.zero;
  /// <summary>Every choice label fits its plate in the bitmap font and the title and body fit their bands (last draw).</summary>
  public bool LabelsFit {get;private set;}=true;
  /// <summary>All text of the last draw, for the glyph-coverage check.</summary>
  public string ShownText {get;private set;}="";
  public event Action<string> Chosen;public event Action CloseRequested;
  public static Rect OptionRect(int index)=>new Rect(270,312+index*OptionHeight,612,OptionHeight-8);
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,BodyRect)&&Enumerable.Range(0,Math.Max(1,options.Count)).All(i=>StoryUi.Contains(PanelRect,OptionRect(i)));
  public HomeStationMenu(Phase6Catalog sourceCatalog,Func<string,string,string> textTranslator,Func<string,string> bindingLabel){bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  public void Open(string title,string body,IEnumerable<KeyValuePair<string,string>> choices)
  {Title=title??"";Body=body??"";options.Clear();options.AddRange(choices);if(options.Count>4)throw new ArgumentException("A station menu holds at most four choices");IsOpen=true;selected=0;pressed=-1;openedFrame=Time.frameCount;}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;pressed=-1;}
  public void SetControllerActive(bool active){controller=active;if(active)pressed=-1;}
  public void MoveSelection(int amount){if(IsOpen&&options.Count>0)selected=(selected+Math.Sign(amount)+options.Count)%options.Count;}
  public bool ActivateSelected(){if(!IsOpen||selected<0||selected>=options.Count)return false;Chosen?.Invoke(options[selected].Key);return true;}
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(double.IsFinite(delta)&&delta>0)repeatWait=Math.Max(0,repeatWait-delta);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){CloseRequested?.Invoke();return;}
   int move=frame.Pressed("ui_down")?1:frame.Pressed("ui_up")?-1:0;if(move!=0){MoveSelection(move);repeatWait=.16;}
   if(frame.Pressed("ui_accept")||frame.Pressed("interact"))ActivateSelected();
  }
  public void Draw()
  {
   if(!IsOpen)return;var e=Event.current;
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&(e.type==EventType.MouseDown||e.type==EventType.MouseUp))
   {
    int hit=-1;for(int i=0;i<options.Count;i++)if(OptionRect(i).Contains(e.mousePosition))hit=i;
    if(e.type==EventType.MouseDown){pressed=-1;if(e.button==1){e.Use();CloseRequested?.Invoke();return;}if(e.button==0&&hit>=0&&openedFrame!=Time.frameCount){pressed=hit;selected=hit;}}
    else{bool activate=e.button==0&&hit>=0&&hit==pressed;pressed=-1;if(activate){selected=hit;ActivateSelected();}}
    e.Use();if(!IsOpen)return;
   }
   // A small parchment window: title band, body, one plate per choice with the focus arrow in its gutter, the key hint at the bottom.
   PixelUi.Frame("window",PanelRect);var content=PixelUi.Inset("window",PanelRect);var shown=new System.Text.StringBuilder(Title).Append('\n').Append(Body);
   bool fits=FarmUi.Title(new Rect(BodyRect.x,content.y,BodyRect.width,Math.Max(0,BodyRect.y-content.y)),Title);fits&=FarmUi.Text(BodyRect,Body,UiTones.Ink);
   for(int i=0;i<options.Count;i++){var r=OptionRect(i);fits&=FarmUi.Button(r,options[i].Value,selected==i);if(selected==i)RenderedSelectedBounds=r;shown.Append('\n').Append(options[i].Value);}
   string hint=binding("ui_accept")+bilingual(" kiezen · "," choose · ")+binding("ui_cancel")+bilingual(" sluiten"," close");var line=FarmUi.BottomLine(content);
   // With four choices the last plate reaches the bottom line; the hint then stays away.
   if(options.Count==0||OptionRect(options.Count-1).yMax<=line.y){FarmUi.Hint(new Rect(BodyRect.x,line.y,BodyRect.width,line.height),hint);shown.Append('\n').Append(hint);}
   LabelsFit=fits;ShownText=shown.ToString();
  }
 }
}
