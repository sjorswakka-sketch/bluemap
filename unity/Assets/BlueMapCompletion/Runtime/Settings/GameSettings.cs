using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// Switches of this computer rather than of one adventure: full screen and the decorations of the Unity version.
 /// They are kept in the player's own settings of this game. Automated runs keep them in memory only, so a test
 /// never changes what the player chose.
 /// </summary>
 public static class GameSettings
 {
  public const string Prefix="bluemap.settings.";
  public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[]{"fullscreen","rumble","camera_lead","sparks","living_world","moving_water","warm_style","outlines","pixel_art"});
  static readonly Dictionary<string,bool> values=new Dictionary<string,bool>(StringComparer.Ordinal);
  /// <summary>True in automated runs: nothing is read from or written to the player's settings and the window is left alone.</summary>
  public static bool MemoryOnly {get;set;}
  public static int Changes {get;private set;}
  // The new look is being built in steps and stays off until the player switches it on.
  static bool Default(string key)=>key!="pixel_art"&&(key!="fullscreen"||(!MemoryOnly&&Screen.fullScreen));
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
  public static bool Sparks=>Get("sparks");public static bool LivingWorld=>Get("living_world");public static bool MovingWater=>Get("moving_water");public static bool WarmStyle=>Get("warm_style");public static bool Outlines=>Get("outlines");public static bool PixelArt=>Get("pixel_art");
  /// <summary>Forget what was read, so the next question asks the stored settings again (or the defaults in memory-only runs).</summary>
  public static void Forget(){values.Clear();}
 }
}
