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
  public sealed class Row{public string Id;public Func<string> Label;public Action<int> Change;}
  /// <summary>What the screen needs from whoever shows it: the pause menu of an adventure or the title screen.</summary>
  public sealed class Hooks
  {
   public Func<string> Locale=()=>"nl";public Action ToggleLanguage=()=>{};public Func<double> Music=()=>1,Sound=()=>1;public Action<bool,int> StepVolume=(music,direction)=>{};
   public Func<bool> Muted=()=>false;public Action ToggleMute=()=>{};
  }
  readonly Phase6Catalog catalog;readonly Func<string,string,string> bilingual;readonly List<Row> rows=new List<Row>();
  InputFrame lastHandled,openingFrame;float nextMove,nextUse;bool wasAccept=true,wasBack=true;int lastFrame=-1;
  public static readonly Rect PanelRect=new Rect(256,44,640,560);public const float RowTop=96,RowStep=33,RowHeight=29;
  public bool IsOpen {get;private set;} public int Selected {get;private set;} public int Draws {get;private set;} public bool LayoutFits {get;private set;}=true;
  public IReadOnlyList<Row> Rows=>rows;public event Action CloseRequested;
  public SettingsPanel(Phase6Catalog sourceCatalog,Func<string,string,string> textTranslator,Hooks hooks)
  {
   catalog=sourceCatalog;bilingual=textTranslator??((nl,en)=>nl);hooks=hooks??new Hooks();
   string OnOff(bool on)=>on?bilingual("aan","on"):bilingual("uit","off");string Percent(double v)=>Mathf.RoundToInt((float)v*100)+"%";
   void Add(string id,Func<string> label,Action<int> change)=>rows.Add(new Row{Id=id,Label=label,Change=change});
   Add("language",()=>hooks.Locale()=="en"?"Language: English":"Taal: Nederlands",d=>hooks.ToggleLanguage());
   Add("music",()=>bilingual("Muziek: ","Music: ")+Percent(hooks.Music()),d=>hooks.StepVolume(true,d));
   Add("sound",()=>bilingual("Geluid: ","Sound: ")+Percent(hooks.Sound()),d=>hooks.StepVolume(false,d));
   Add("mute",()=>bilingual("Alles dempen: ","Mute everything: ")+OnOff(hooks.Muted()),d=>hooks.ToggleMute());
   void Switch(string key,string nl,string en)=>Add(key,()=>bilingual(nl,en)+": "+OnOff(GameSettings.Get(key)),d=>GameSettings.Toggle(key));
   Switch("fullscreen","Volledig scherm","Full screen");Switch("rumble","Controller trilt bij klappen","Controller rumble on hits");
   Switch("camera_lead","Camera kijkt vooruit","Camera looks ahead");Switch("sparks","Vonken en schokgolven","Sparks and shock rings");
   Switch("living_world","Vuurvliegjes, vlinders, bladeren en voetsporen","Fireflies, butterflies, leaves and footprints");Switch("moving_water","Bewegend water","Moving water");
   Switch("warm_style","Warm licht met zachte gloed","Warm light with a soft glow");Switch("outlines","Lijn om figuren en vijanden","Line around figures and enemies");
   Switch("pixel_art","Nieuwe look (in opbouw): dorp, bos, kustgrond, held, bewoners en vijanden","New look (in progress): village, forest, coast ground, hero, residents and enemies");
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
  public void Draw(bool controller)
  {
   if(!IsOpen)return;Draws++;var screen=new Rect(0,0,1152,648);StoryUi.Fill(screen,new Color(.03f,.05f,.11f,.9f));StoryUi.Panel(PanelRect);
   var heading=StoryUi.Text(catalog,28);heading.normal.textColor=new Color(.94f,.83f,.61f);GUI.Label(new Rect(PanelRect.x+28,PanelRect.y+14,PanelRect.width-56,40),bilingual("Instellingen","Settings"),heading);
   bool fits=StoryUi.Contains(screen,PanelRect);
   for(int i=0;i<rows.Count;i++)
   {
    var rect=RowRect(i);fits&=StoryUi.Contains(PanelRect,rect);var style=StoryUi.Text(catalog,18);string label=rows[i].Label();
    while(style.fontSize>12&&style.CalcSize(new GUIContent(label)).x>rect.width-40)style.fontSize--;fits&=style.CalcSize(new GUIContent(label)).x<=rect.width-30;
    if(StoryUi.Button(rect,label,style,controller,Selected==i)){Selected=i;Change(1);if(!IsOpen)return;}
   }
   var small=StoryUi.Text(catalog,14);small.normal.textColor=StoryUi.Quiet;small.alignment=TextAnchor.MiddleCenter;
   GUI.Label(new Rect(PanelRect.x,PanelRect.yMax-34,PanelRect.width,24),bilingual("Omhoog/omlaag kiezen  ·  links/rechts of Enter wijzigen  ·  Esc terug","Up/down select  ·  left/right or Enter change  ·  Esc back"),small);
   LayoutFits=fits;
  }
 }
}
