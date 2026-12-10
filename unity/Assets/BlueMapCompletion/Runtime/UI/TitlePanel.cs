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
 /// <summary>The title screen: continue, new game, New Game+, sound, controls, saves, quit and the language button.</summary>
 public sealed class TitlePanel
 {
  /// <summary>Entries in the order of the original menu; the language button sits apart in the corner.</summary>
  public static readonly string[] Entries={"continue","new","new_plus","settings","controls","saves","quit","language"};
  readonly Phase6Catalog catalog;readonly Func<string,string,string> bilingual;
  float nextMove,nextUse;bool wasAccept=true;int lastFrame=-1;
  public bool Visible {get;private set;} public int Focus {get;private set;} public int Draws {get;private set;} public bool LayoutFits {get;private set;}=true;
  public string Version {get;set;}="";public string Notice {get;set;}="";
  public Func<bool> CanContinue {get;set;}=()=>false;public Func<bool> CanNewGamePlus {get;set;}=()=>false;public Func<bool> Muted {get;set;}=()=>false;public Func<string> Locale {get;set;}=()=>"nl";
  public event Action<string> Chosen;
  public TitlePanel(Phase6Catalog sourceCatalog,Func<string,string,string> textTranslator){catalog=sourceCatalog;bilingual=textTranslator??((nl,en)=>nl);}
  public bool Enabled(string id)=>id=="continue"?CanContinue():id!="new_plus"||CanNewGamePlus();
  public string Label(string id)
  {
   switch(id)
   {
    case "continue":return bilingual("Doorgaan","Continue");case "new":return bilingual("Nieuw spel","New game");case "new_plus":return bilingual("Nieuw spel+","New Game+");
    case "settings":return bilingual("Instellingen","Settings");case "controls":return bilingual("Bediening","Controls");
    case "saves":return bilingual("Opslag en import","Saves and import");case "quit":return bilingual("Afsluiten","Quit");
    default:return Locale()=="en"?"Language: English":"Taal: Nederlands";
   }
  }
  public void Show(){Visible=true;shown.Add(this);Focus=Array.IndexOf(Entries,CanContinue()?"continue":"new");wasAccept=true;nextUse=Time.unscaledTime+.25f;nextMove=nextUse;}
  public void Hide(){Visible=false;shown.Remove(this);}
  /// <summary>Move to the next entry that can be used; the list wraps, so the language button is reachable from both ends.</summary>
  public void Move(int step)
  {for(int i=0;i<Entries.Length;i++){Focus=(Focus+step+Entries.Length)%Entries.Length;if(Enabled(Entries[Focus]))return;}}
  public bool Activate(string id){if(!Visible||Array.IndexOf(Entries,id)<0||!Enabled(id))return false;Focus=Array.IndexOf(Entries,id);Chosen?.Invoke(id);return true;}
  public static Rect EntryRect(string id)
  {
   switch(id)
   {
    case "continue":return new Rect(406,262,340,46);case "new":return new Rect(406,316,166,46);case "new_plus":return new Rect(580,316,166,46);
    case "settings":return new Rect(406,370,340,46);case "controls":return new Rect(406,424,340,46);case "saves":return new Rect(406,478,340,46);
    case "quit":return new Rect(406,532,340,46);default:return new Rect(886,16,250,44);
   }
  }
  void Navigate(PlayerInputSource input)
  {
   if(lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
   if(!Application.isFocused){wasAccept=true;nextUse=Time.unscaledTime+.2f;nextMove=nextUse;return;}
   bool controller=input!=null&&input.ControllerActive;var pad=controller?InputSystem.GetDeviceById(input.ControllerDeviceId) as Gamepad:null;var keyboard=controller?null:Keyboard.current;
   bool accept=pad!=null?pad.buttonSouth.isPressed:keyboard!=null&&(keyboard.enterKey.isPressed||keyboard.eKey.isPressed||keyboard.spaceKey.isPressed);
   int vertical=pad!=null?(pad.dpad.down.isPressed||pad.leftStick.y.ReadValue()<-.5f?1:pad.dpad.up.isPressed||pad.leftStick.y.ReadValue()>.5f?-1:0)
    :keyboard!=null?(keyboard.downArrowKey.isPressed||keyboard.sKey.isPressed?1:keyboard.upArrowKey.isPressed||keyboard.wKey.isPressed?-1:0):0;
   if(vertical!=0&&Time.unscaledTime>=nextMove){Move(vertical);nextMove=Time.unscaledTime+.18f;}
   if(accept&&!wasAccept&&Time.unscaledTime>=nextUse){Activate(Entries[Focus]);nextUse=Time.unscaledTime+.2f;}
   wasAccept=accept;
  }
  /// <summary>The wooden menu window round the entries (the design area 230,104,180,150 of the 640x360 title).</summary>
  public static readonly Rect MenuRect=new Rect(358,232,436,376);
  /// <summary>Where the logo (260x60 ui px) is centred.</summary>
  public static readonly Rect LogoRect=new Rect(0,20,1152,132);
  static readonly HashSet<TitlePanel> shown=new HashSet<TitlePanel>();
  /// <summary>True while a title screen is shown, so a screen opened from it (settings) draws the title backdrop instead of a dim.</summary>
  public static bool Showing=>shown.Any(panel=>panel.Visible);
  public string Hint(bool controller)=>controller?bilingual("Linkerstick / D-pad kiezen  ·  A bevestigen","Left stick / D-pad select  ·  A confirm"):bilingual("W/S of pijlen kiezen  ·  Enter of E bevestigen  ·  muis werkt ook","W/S or arrows select  ·  Enter or E confirm  ·  mouse works too");
  public string Subtitle=>bilingual("Een kleine fantasy-quest","A small fantasy quest");
  /// <summary>Every text this screen can show in the current language (for the glyph census).</summary>
  public IEnumerable<string> Texts=>Entries.Select(Label).Concat(new[]{Subtitle,Hint(true),Hint(false),Notice,Version});
  public void Draw(PlayerInputSource input)
  {
   if(!Visible)return;Navigate(input);if(!Visible)return;Draws++;var screen=new Rect(0,0,1152,648);bool controller=input!=null&&input.ControllerActive;
   PixelUi.TitleBackdrop();PixelUi.Logo(LogoRect);
   // Below the logo as drawn (at 960x540 the 60 ui px logo is taller than LogoRect); a notice takes the subtitle's place.
   float below=Math.Max(LogoRect.yMax,LogoRect.center.y+PixelUi.LogicalSize("logo").y/2+PixelUi.UiPx.y)+4;
   if(Notice=="")PixelText.DrawAuto(new Rect(0,below,1152,PixelText.LineHeight(TextTier.Body)),Subtitle,TextTier.Body,UiTones.GoldFocus,TextAnchor.UpperCenter,false);
   PixelUi.Frame("window",MenuRect);
   bool fits=StoryUi.Contains(screen,MenuRect);
   foreach(string id in Entries)
   {
    if(id=="new_plus"&&!CanNewGamePlus())continue;var rect=EntryRect(id);if(id=="new"&&!CanNewGamePlus())rect=new Rect(406,316,340,46);
    fits&=StoryUi.Contains(screen,rect)&&(id=="language"||StoryUi.Contains(PixelUi.Inset("window",MenuRect),rect));
    bool enabled=Enabled(id);fits&=PixelText.Measure(Label(id),TextTier.Body).x<=rect.width;
    if(PixelUi.Button(rect,Label(id),Focus==Array.IndexOf(Entries,id),enabled)&&!controller)Activate(id);
   }
   if(Notice!="")
   {
    // The toast is as high as its (wrapped) text plus the toast inset and one ui px of snapping, centred between the logo and the menu.
    var ui=PixelUi.UiPx;float room=MenuRect.y-4-below,width=800-12*ui.x;var tier=TextTier.Body;
    while(tier>TextTier.Small&&PixelText.Height(Notice,tier,width)+10*ui.y>room)tier--;
    float h=Math.Min(room,PixelText.Height(Notice,tier,width)+10*ui.y);var toast=new Rect(176,below+(room-h)/2,800,h);
    PixelUi.Frame("toast",toast);PixelText.Draw(PixelUi.Inset("toast",toast),Notice,tier,UiTones.Ink,null,TextAnchor.MiddleCenter,true);
   }
   PixelText.DrawAuto(new Rect(0,MenuRect.yMax+4,1152,PixelText.LineHeight(TextTier.Small)),Hint(controller),TextTier.Small,UiTones.InkOnWood,TextAnchor.UpperCenter,false);
   PixelText.DrawAuto(new Rect(886,624,250,PixelText.LineHeight(TextTier.Small)),Version,TextTier.Small,UiTones.InkQuietOnWood,TextAnchor.UpperRight,false);
   LayoutFits=fits;
  }
 }
}
