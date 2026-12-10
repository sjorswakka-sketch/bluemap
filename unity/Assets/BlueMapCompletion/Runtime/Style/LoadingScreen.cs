using System;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The loading screen of style 2: six layers, all centred on the screen in ui px (designed at 640x360).
 /// 1 background (loading_bg, cover, ScreenClear around it), 2 card (loading_card), 3 bar slot (loading_bar),
 /// 4 bar fill (bar_fill: width round(154 x progress), columns 0..3 tiled, the last column is the cap; skipped below 1),
 /// 5 compass (loading_anim, 4 frames at 6 fps), 6 caption (body, Ink, no shadow, centred).
 /// Set Progress and Caption and call Draw(time) from an OnGUI, or call Draw(progress, caption, time).
 /// </summary>
 public static class LoadingScreen
 {
  public const int BarFillWidth=154;
  /// <summary>Progress 0..1 shown by the bar.</summary>
  public static float Progress {get;set;}
  /// <summary>The caption under the compass; "Laden…" (NL) or "Loading…" (EN).</summary>
  public static string Caption {get;set;}="Laden…";
  /// <summary>The caption for a language: "Laden…" for Dutch, "Loading…" otherwise.</summary>
  public static string CaptionFor(bool dutch)=>dutch?"Laden…":"Loading…";
  /// <summary>Layers drawn by the last Draw (6 with a fill, 5 without), the fill width in ui px and the compass frame.</summary>
  public static int Layers {get;private set;}
  public static int LastFillWidth {get;private set;}
  public static int LastAnimFrame {get;private set;}
  public static int Draws {get;private set;}
  public static void Draw(float time)=>Draw(Progress,Caption,time);
  public static void Draw(float progress,string caption,float time)
  {
   if(Event.current==null||Event.current.type!=EventType.Repaint)return;
   PixelUi.Map();float u=PixelUi.Unit;float cx=Mathf.Floor(Screen.width/u/2),cy=Mathf.Floor(Screen.height/u/2);int layers=0;
   float X(float fromCentre)=>(cx+fromCentre)*u;float Y(float fromCentre)=>(cy+fromCentre)*u;
   PixelUi.ClearScreen();
   if(PixelUi.Has("loading_bg")){PixelUi.SpriteAtPx("loading_bg",X(-320),Y(-180));layers++;}
   if(PixelUi.Has("loading_card")){PixelUi.SpriteAtPx("loading_card",X(-110),Y(-62));layers++;}
   if(PixelUi.Has("loading_bar")){PixelUi.SpriteAtPx("loading_bar",X(-80),Y(22));layers++;}
   int width=Mathf.RoundToInt(BarFillWidth*Mathf.Clamp01(progress));LastFillWidth=width;
   var fill=PixelUi.Find("bar_fill");var texture=fill==null?null:PixelUi.Texture(fill.sheet);
   if(width>=1&&texture!=null)
   {
    float x=X(-77),y=Y(25);int tile=Math.Max(1,fill.w-1);
    for(int ox=0;ox<width-1;ox+=tile){int seg=Math.Min(tile,width-1-ox);PixelUi.Blit(texture,fill.x,fill.y,seg,fill.h,x+ox*u,y,seg*u,fill.h*u);}
    PixelUi.Blit(texture,fill.x+fill.w-1,fill.y,1,fill.h,x+(width-1)*u,y,u,fill.h*u);layers++;
   }
   int frame=((int)Mathf.Floor(Math.Max(0,time)*6))%4;LastAnimFrame=frame;
   if(PixelUi.Has("loading_anim")){PixelUi.SpriteAtPx("loading_anim",X(-12),Y(-48),1,frame);layers++;}
   if(!string.IsNullOrEmpty(caption)){PixelText.Draw(PixelUi.FromPx(X(-90),Y(-16),180*u,14*u),caption,TextTier.Body,UiTones.Ink,null,TextAnchor.UpperCenter,false);layers++;}
   Layers=layers;Draws++;
  }
 }
}
