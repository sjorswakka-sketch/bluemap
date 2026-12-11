using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// Switches of this computer rather than of one adventure: full screen, rumble, the camera and the living extras.
 /// They are kept in the player's own settings of this game. Automated runs keep them in memory only, so a test
 /// never changes what the player chose. The look itself (style 2 with the warm story picture and the figure lines)
 /// is not a setting: it is always on. Old stored values of "pixel_art", "warm_style" and "outlines" are never read,
 /// written or removed.
 /// </summary>
 public static class GameSettings
 {
  public const string Prefix="bluemap.settings.";
  public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[]{"fullscreen","rumble","camera_lead","sparks","living_world","moving_water"});
  static readonly Dictionary<string,bool> values=new Dictionary<string,bool>(StringComparer.Ordinal);
  /// <summary>True in automated runs: nothing is read from or written to the player's settings and the window is left alone.</summary>
  public static bool MemoryOnly {get;set;}
  public static int Changes {get;private set;}
  // Style 2 is the look of the game itself (no switch since 0.72; the warm look and the figure lines since 0.75).
  static bool Default(string key)=>key!="fullscreen"||(!MemoryOnly&&Screen.fullScreen);
  public static bool Get(string key)
  {
   if(values.TryGetValue(key,out bool known))return known;bool value=Default(key);
   if(!MemoryOnly&&PlayerPrefs.HasKey(Prefix+key))value=PlayerPrefs.GetInt(Prefix+key)!=0;
   values[key]=value;return value;
  }
  public static void Set(string key,bool value)
  {
   bool valid=false;foreach(string known in Keys)valid|=known==key;if(!valid)throw new ArgumentException("Unknown setting: "+key);
   if(Get(key)==value)return;values[key]=value;Changes++;if(MemoryOnly)return;
   PlayerPrefs.SetInt(Prefix+key,value?1:0);PlayerPrefs.Save();
   if(key=="fullscreen")
   {
    if(value)Screen.SetResolution(Display.main.systemWidth,Display.main.systemHeight,FullScreenMode.FullScreenWindow);
    else Screen.SetResolution(1152,648,FullScreenMode.Windowed);
   }
  }
  public static void Toggle(string key)=>Set(key,!Get(key));
  public static bool Fullscreen=>Get("fullscreen");public static bool Rumble=>Get("rumble");public static bool CameraLead=>Get("camera_lead");
  public static bool Sparks=>Get("sparks");public static bool LivingWorld=>Get("living_world");public static bool MovingWater=>Get("moving_water");
  /// <summary>Forget what was read, so the next question asks the stored settings again (or the defaults in memory-only runs).</summary>
  public static void Forget(){values.Clear();}
 }
}
