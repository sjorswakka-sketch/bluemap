using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
using UnityEngine.InputSystem;
namespace BlueMapMigration.Completion
{
 /// <summary>The settings screen: language and sound of your profile, and the switches of this computer.</summary>
 public sealed class SettingsPanel
 {
  /// <summary>A row: Switch is set for on/off rows (drawn as a switch), Level for the volume rows (drawn as a bar between ‹ ›).</summary>
  public sealed class Row{public string Id;public Func<string> Label;public Action<int> Change;public Func<bool> Switch;public Func<float> Level;public bool Steps;}
  /// <summary>What the screen needs from whoever shows it: the pause menu of an adventure or the title screen.</summary>
  public sealed class Hooks
  {
   public Func<string> Locale=()=>"nl";public Action ToggleLanguage=()=>{};public Func<double> Music=()=>1,Sound=()=>1;public Action<bool,int> StepVolume=(music,direction)=>{};
   public Func<bool> Muted=()=>false;public Action ToggleMute=()=>{};
  }
  readonly Phase6Catalog catalog;readonly Func<string,string,string> bilingual;readonly List<Row> rows=new List<Row>();
  InputFrame lastHandled,openingFrame;float nextMove,nextUse;bool wasAccept=true,wasBack=true;int lastFrame=-1;
  // 11 rows since 0.75: the card is two rows (66 px, rounded to 64) lower than the 560 of 0.74, so no empty band shows above the hint.
  public static readonly Rect PanelRect=new Rect(256,44,640,496);public const float RowTop=96,RowStep=33,RowHeight=29;
  public bool IsOpen {get;private set;} public int Selected {get;private set;} public int Draws {get;private set;} public bool LayoutFits {get;private set;}=true;
  public IReadOnlyList<Row> Rows=>rows;public event Action CloseRequested;
  public SettingsPanel(Phase6Catalog sourceCatalog,Func<string,string,string> textTranslator,Hooks hooks)
  {
   catalog=sourceCatalog;bilingual=textTranslator??((nl,en)=>nl);hooks=hooks??new Hooks();
   string OnOff(bool on)=>on?bilingual("aan","on"):bilingual("uit","off");string Percent(double v)=>Mathf.RoundToInt((float)v*100)+"%";
   Row Add(string id,Func<string> label,Action<int> change){var row=new Row{Id=id,Label=label,Change=change};rows.Add(row);return row;}
   Add("language",()=>hooks.Locale()=="en"?"Language: English":"Taal: Nederlands",d=>hooks.ToggleLanguage()).Steps=true;
   var music=Add("music",()=>bilingual("Muziek: ","Music: ")+Percent(hooks.Music()),d=>hooks.StepVolume(true,d));music.Steps=true;music.Level=()=>(float)hooks.Music();
   var sound=Add("sound",()=>bilingual("Geluid: ","Sound: ")+Percent(hooks.Sound()),d=>hooks.StepVolume(false,d));sound.Steps=true;sound.Level=()=>(float)hooks.Sound();
   Add("mute",()=>bilingual("Alles dempen: ","Mute everything: ")+OnOff(hooks.Muted()),d=>hooks.ToggleMute()).Switch=()=>hooks.Muted();
   void Switch(string key,string nl,string en)=>Add(key,()=>bilingual(nl,en)+": "+OnOff(GameSettings.Get(key)),d=>GameSettings.Toggle(key)).Switch=()=>GameSettings.Get(key);
   Switch("fullscreen","Volledig scherm","Full screen");Switch("rumble","Controller trilt bij klappen","Controller rumble on hits");
   Switch("camera_lead","Camera kijkt vooruit","Camera looks ahead");Switch("sparks","Vonken en schokgolven","Sparks and shock rings");
   Switch("living_world","Vuurvliegjes, vlinders, bladeren en voetsporen","Fireflies, butterflies, leaves and footprints");Switch("moving_water","Bewegend water","Moving water");
   // The warm light and the line around figures are part of style 2 since 0.75: always on, so they have no row here.
   Add("close",()=>bilingual("Terug","Back"),d=>CloseRequested?.Invoke());
  }
  public void Open(){IsOpen=true;Selected=0;wasAccept=true;wasBack=true;nextUse=Time.unscaledTime+.25f;nextMove=nextUse;}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;}
  public void Move(int step){Selected=(Selected+step+rows.Count)%rows.Count;}
  public bool Select(string id){int index=rows.FindIndex(row=>row.Id==id);if(index<0)return false;Selected=index;return true;}
  /// <summary>Change the selected row: -1 lowers, +1 raises or switches.</summary>
  public void Change(int direction){if(IsOpen)rows[Selected].Change(direction<0?-1:1);}
  public string Label(string id)=>rows.First(row=>row.Id==id).Label();
  public static Rect RowRect(int index)=>new Rect(PanelRect.x+28,RowTop+index*RowStep,PanelRect.width-56,RowHeight);
  /// <summary>Input of a running adventure.</summary>
  public void HandleInput(InputFrame frame)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_down"))Move(1);else if(frame.Pressed("ui_up"))Move(-1);
   else if(frame.Pressed("ui_left"))Change(-1);else if(frame.Pressed("ui_right")||frame.Pressed("ui_accept")||frame.Pressed("interact"))Change(1);
  }
  /// <summary>Input on the title screen, where no adventure is running.</summary>
  public void Poll(PlayerInputSource input)
  {
   if(!IsOpen||lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
   if(!Application.isFocused){wasAccept=true;wasBack=true;nextUse=Time.unscaledTime+.2f;nextMove=nextUse;return;}
   bool controller=input!=null&&input.ControllerActive;var pad=controller?InputSystem.GetDeviceById(input.ControllerDeviceId) as Gamepad:null;var keyboard=controller?null:Keyboard.current;
   bool accept=pad!=null?pad.buttonSouth.isPressed:keyboard!=null&&(keyboard.enterKey.isPressed||keyboard.eKey.isPressed||keyboard.spaceKey.isPressed);
   bool back=pad!=null?pad.buttonEast.isPressed:keyboard!=null&&keyboard.escapeKey.isPressed;
   int vertical=pad!=null?(pad.dpad.down.isPressed||pad.leftStick.y.ReadValue()<-.5f?1:pad.dpad.up.isPressed||pad.leftStick.y.ReadValue()>.5f?-1:0)
    :keyboard!=null?(keyboard.downArrowKey.isPressed||keyboard.sKey.isPressed?1:keyboard.upArrowKey.isPressed||keyboard.wKey.isPressed?-1:0):0;
   int horizontal=pad!=null?(pad.dpad.right.isPressed||pad.leftStick.x.ReadValue()>.5f?1:pad.dpad.left.isPressed||pad.leftStick.x.ReadValue()<-.5f?-1:0)
    :keyboard!=null?(keyboard.rightArrowKey.isPressed||keyboard.dKey.isPressed?1:keyboard.leftArrowKey.isPressed||keyboard.aKey.isPressed?-1:0):0;
   if(Time.unscaledTime>=nextMove){if(vertical!=0){Move(vertical);nextMove=Time.unscaledTime+.18f;}else if(horizontal!=0){Change(horizontal);nextMove=Time.unscaledTime+.18f;}}
   if(back&&!wasBack&&Time.unscaledTime>=nextUse){wasBack=true;CloseRequested?.Invoke();return;}
   if(accept&&!wasAccept&&Time.unscaledTime>=nextUse){Change(1);nextUse=Time.unscaledTime+.2f;}
   wasAccept=accept;wasBack=back;
  }
  /// <summary>The light paper card behind the rows (window_inner): room for the 11 rows.</summary>
  public static readonly Rect ListRect=new Rect(PanelRect.x+26,RowTop-6,PanelRect.width-52,RowStep*11+8);
  public string Hint=>bilingual("Omhoog/omlaag kiezen  ·  links/rechts of Enter wijzigen  ·  Esc terug","Up/down select  ·  left/right or Enter change  ·  Esc back");
  public string Heading=>bilingual("Instellingen","Settings");
  /// <summary>Every text this screen can show in the current language (for the glyph census).</summary>
  public IEnumerable<string> Texts=>rows.Select(row=>row.Label()).Concat(new[]{Hint,Heading});
  /// <summary>Width of the ‹ bar › cluster at the right of a value row, in logical units.</summary>
  public const float StepsWidth=220;
  /// <summary>The rect the label of a row may use: after the switch, or before the ‹ › cluster.</summary>
  public Rect LabelRect(int index)
  {
   var rect=RowRect(index);var ui=PixelUi.UiPx;var row=rows[index];float left=rect.x+(row.Switch!=null?34:6)*ui.x,right=rect.xMax-(row.Steps?StepsWidth+8:6*ui.x);
   return row.Id=="close"?PixelUi.Inset("button_normal",rect):new Rect(left,rect.y,Math.Max(0,right-left),rect.height);
  }
  public void Draw(bool controller)
  {
   if(!IsOpen)return;Draws++;var screen=new Rect(0,0,1152,648);if(TitlePanel.Showing)PixelUi.TitleBackdrop();else PixelUi.Dim();
   PixelUi.Frame("window",PanelRect);var content=PixelUi.Inset("window",PanelRect);
   var headingTier=PixelText.FitTier(ListRect.y-content.y);PixelText.Draw(new Rect(content.x+8,content.y,content.width-16,PixelText.LineHeight(headingTier)),Heading,headingTier,UiTones.Ink,null,TextAnchor.UpperLeft,false);
   PixelUi.Frame("window_inner",ListRect);
   bool fits=StoryUi.Contains(screen,PanelRect)&&StoryUi.Contains(content,ListRect);var ui=PixelUi.UiPx;
   for(int i=0;i<rows.Count;i++)
   {
    var rect=RowRect(i);var row=rows[i];fits&=StoryUi.Contains(ListRect,rect);string label=row.Label();bool selected=Selected==i;
    var area=LabelRect(i);var tier=TextTier.Body;while(tier>TextTier.Small&&PixelText.Measure(label,tier).x>area.width)tier--;fits&=PixelText.Measure(label,tier).x<=area.width;
    if(row.Id=="close"){PixelUi.ButtonFace(rect,"",selected);PixelText.Draw(area,label,tier,UiTones.Ink,null,TextAnchor.MiddleCenter,false);}
    else
    {
     if(selected)PixelUi.ButtonFace(rect,"",true);
     if(row.Switch!=null)PixelUi.Icon(row.Switch()?"toggle_on":"toggle_off",new Rect(rect.x+6*ui.x,rect.y,24*ui.x+ui.x*.5f,rect.height));
     PixelText.Draw(area,label,tier,UiTones.Ink,null,TextAnchor.MiddleLeft,false);
    }
    int step=0;
    if(row.Steps)
    {
     float arrow=14*ui.x;var less=new Rect(rect.xMax-StepsWidth,rect.y,arrow,rect.height);var more=new Rect(rect.xMax-arrow-4*ui.x,rect.y,arrow,rect.height);
     if(PixelUi.Step(less,false,selected))step=-1;if(PixelUi.Step(more,true,selected))step=1;
     if(row.Level!=null){float h=Math.Min(rect.height-2*ui.y,8*ui.y);PixelUi.Bar(new Rect(less.xMax+4*ui.x,rect.y+(rect.height-h)/2,more.x-less.xMax-8*ui.x,h),row.Level(),"fill_progress");}
    }
    if(controller)continue;
    if(step!=0){Selected=i;Change(step);if(!IsOpen)return;}
    else if(PixelUi.Clicked(rect)){Selected=i;Change(1);if(!IsOpen)return;}
   }
   PixelText.Draw(new Rect(content.x,content.yMax-PixelText.LineHeight(TextTier.Small),content.width,PixelText.LineHeight(TextTier.Small)),Hint,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperCenter,false);
   LayoutFits=fits;
  }
 }
}
