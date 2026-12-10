using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The colours of the UI in style 2, variant B "hout en perkament": the 25 ramps of 5 hard tones (dark to light) mirrored from
 /// style2.py RAMPS, and the named text colours of the UI contract. UI colours are never warmed (OnGUI runs after WarmStoryEffect).
 /// </summary>
 public static class UiTones
 {
  static readonly Dictionary<string,Color[]> ramps=new Dictionary<string,Color[]>(StringComparer.Ordinal);
  static readonly string[] table=
  {
   "grass","#263c30","#375a3c","#4f7646","#6c9452","#93b26a",
   "dirt","#4a3830","#6a5040","#8c7058","#ae9274","#ccb698",
   "stone","#2e2c38","#4a4856","#6c6a78","#94929c","#c2c0c4",
   "water","#12243e","#1c3f66","#285f8c","#3d86b0","#79bfd8",
   "leaf","#142a22","#1f4430","#2f6638","#4b8a3c","#7cb350",
   "lily","#183a24","#245a30","#357a3a","#5a9e48","#8cc460",
   "reed","#20301c","#34502a","#4c7034","#70943e","#a0b858",
   "cattail","#2e1c14","#4e3020","#6e4428","#8e5c34","#b07c48",
   "bark","#241820","#3c2628","#5a3a30","#7c5438","#a07448",
   "wood","#2e1c18","#4c2e22","#6e4630","#93633f","#b98a5a",
   "plaster","#6d5f5a","#998678","#c2ae98","#e0d0b6","#f6ecd8",
   "roof","#3a1418","#64221e","#91382a","#b9553a","#db8459",
   "slate","#1e2030","#30344a","#4a5068","#6a7290","#9aa2b8",
   "teal","#14302e","#1e4a46","#2c6a5e","#44907a","#76b89a",
   "brick","#3a1c1c","#5e2e28","#84443a","#a8604c","#c88a70",
   "sandstone","#4a3a2e","#6e5640","#98785a","#bc9c74","#dcc49a",
   "glass","#1a2430","#2a3a4c","#3e566e","#6a8aa0","#b8d0dc",
   "shutter","#1c2c2c","#2a4440","#3c6458","#5a8a70","#86b490",
   "metal","#26262e","#3e3e4a","#5c5c6a","#8a8a96","#b8b8c2",
   "gold","#4a2e18","#7a5020","#b07c2c","#dcac44","#f6dc84",
   "linen","#6a5c54","#9a8a78","#c8b89c","#e6dac0","#fbf4e2",
   "cloth","#3c1a2a","#66243a","#94344a","#bc5058","#e0806e",
   "crystal","#1c2e5a","#2c4c8e","#4a7cc4","#7cb4e6","#c4ecfa",
   "ice","#24366e","#365aa0","#5486c8","#8ab8e4","#d2ecf8",
   "fire","#6a2418","#b04a20","#e0842c","#f4c04c","#fbf0b0",
   "smoke","#6e6e7c","#9090a0","#b4b4c0","#d4d4da","#eeeef2",
  };
  static UiTones()
  {
   for(int i=0;i+5<table.Length;i+=6){var tones=new Color[5];for(int t=0;t<5;t++)tones[t]=Hex(table[i+1+t]);ramps[table[i]]=tones;}
  }
  static Color Hex(string hex){int v=Convert.ToInt32(hex.Substring(1),16);return new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);}
  /// <summary>The ramp names (grass, dirt, ... smoke).</summary>
  public static IEnumerable<string> Ramps=>ramps.Keys;
  /// <summary>Tone 0 (dark) to 4 (light) of a ramp; magenta for an unknown ramp so a typo shows.</summary>
  public static Color Tone(string ramp,int tone)=>ramp!=null&&ramps.TryGetValue(ramp,out var tones)?tones[Mathf.Clamp(tone,0,4)]:Color.magenta;
  /// <summary>Text on parchment, paper and buttons (wood 0).</summary>
  public static readonly Color Ink=Hex("#2e1c18");
  /// <summary>Hints, secondary lines and counters on parchment (wood 2).</summary>
  public static readonly Color InkQuiet=Hex("#6e4630");
  /// <summary>The label of a disabled button and greyed-out entries (linen 0).</summary>
  public static readonly Color InkDisabled=Hex("#6a5c54");
  /// <summary>Text on wood (hud_card, tab_normal), with the wood 0 shadow (linen 4).</summary>
  public static readonly Color InkOnWood=Hex("#fbf4e2");
  /// <summary>Secondary text on wood (linen 2), with the wood 0 shadow.</summary>
  public static readonly Color InkQuietOnWood=Hex("#c8b89c");
  /// <summary>Focus marks and highlighted values on wood or a dark ground (gold 3), with the gold 0 shadow.</summary>
  public static readonly Color GoldFocus=Hex("#dcac44");
  /// <summary>Focus and highlighted words on parchment (gold 1).</summary>
  public static readonly Color GoldOnParchment=Hex("#7a5020");
  /// <summary>Done, OK and gains on parchment (leaf 2).</summary>
  public static readonly Color Good=Hex("#2f6638");
  /// <summary>Done and OK on wood (leaf 4), with the wood 0 shadow.</summary>
  public static readonly Color GoodOnWood=Hex("#7cb350");
  /// <summary>Warnings, damage and missing items on parchment (cloth 2).</summary>
  public static readonly Color Warn=Hex("#94344a");
  /// <summary>Warnings on wood (cloth 4), with the wood 0 shadow.</summary>
  public static readonly Color WarnOnWood=Hex("#e0806e");
  /// <summary>Slate 0 at 150/255 over the whole screen under a modal; the only colour that is not opaque.</summary>
  public static readonly Color ModalDim=new Color32(30,32,48,150);
  /// <summary>Around the title and loading backdrops on screens larger than 640x360 ui px (slate 0).</summary>
  public static readonly Color ScreenClear=Hex("#1e2030");
  static readonly Color WoodShadow=Hex("#2e1c18"),GoldShadow=Hex("#4a2e18");
  static bool Same(Color a,Color b)=>Mathf.Abs(a.r-b.r)<.004f&&Mathf.Abs(a.g-b.g)<.004f&&Mathf.Abs(a.b-b.b)<.004f;
  /// <summary>The 1-ui-px shadow of a text colour: wood 0 under the light colours on wood, gold 0 under GoldFocus, none on parchment.</summary>
  public static Color? ShadowFor(Color text)
  {
   if(Same(text,InkOnWood)||Same(text,InkQuietOnWood)||Same(text,GoodOnWood)||Same(text,WarnOnWood))return WoodShadow;
   if(Same(text,GoldFocus))return GoldShadow;
   return null;
  }
  /// <summary>The tone 3 of the ramp nearest to an accent colour (per-area and per-skill accents); alpha is kept.</summary>
  public static Color NearestTone3(Color accent)
  {
   Color best=accent;float bestDistance=float.MaxValue;
   foreach(var tones in ramps.Values){var c=tones[3];float d=(c.r-accent.r)*(c.r-accent.r)*.3f+(c.g-accent.g)*(c.g-accent.g)*.59f+(c.b-accent.b)*(c.b-accent.b)*.11f;if(d<bestDistance){bestDistance=d;best=c;}}
   best.a=accent.a;return best;
  }
 }
}
