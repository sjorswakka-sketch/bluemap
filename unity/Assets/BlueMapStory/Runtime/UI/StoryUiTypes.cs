using System;
using System.Collections.Generic;
using BlueMapMigration.Completion;
using UnityEngine;
namespace BlueMapMigration.Story
{
 /// <summary>Presentation-only snapshots. The original story model owns choices, conditions and all actions.</summary>
 public sealed class StoryDialogueView
 {
  public object Token;public string Id="",Speaker="";public IReadOnlyList<string> Lines=Array.Empty<string>(),Choices=Array.Empty<string>();public bool ChoicesReady,FromData=true;public int LineIndex;
 }
 public sealed class StoryQuestEntry
 {
  public string Id="",Title="",Status="",Detail="";public bool IsDone,IsMain,IsFocused;
 }
 /// <summary>
 /// The shared UI kit of the story panels, drawn in style 2 ("hout en perkament") through PixelUi and PixelText: every panel is a parchment
 /// window in a wooden frame. The panels draw their frames, buttons and text with PixelUi/PixelText directly; this kit keeps the
 /// shared geometry helpers and Rail, the wooden scroll rail. No GUIStyle or default-skin font is used any more.
 /// </summary>
 internal static class StoryUi
 {
  public static bool Contains(Rect outer,Rect inner)=>inner.width>=0&&inner.height>=0&&inner.x>=outer.x-.1f&&inner.y>=outer.y-.1f&&inner.xMax<=outer.xMax+.1f&&inner.yMax<=outer.yMax+.1f;
  public static Vector2 Pointer(Vector2 physical)=>new Vector2(physical.x*1152/Math.Max(1,Screen.width),(Screen.height-physical.y)*648/Math.Max(1,Screen.height));
  public static int RuneCount(string value){int count=0;for(int i=0;i<(value??"").Length;i++,count++)if(char.IsHighSurrogate(value[i])&&i+1<value.Length&&char.IsLowSurrogate(value[i+1]))i++;return count;}
  public static string Prefix(string value,int runes){int index=0;while(index<value.Length&&runes-->0){if(char.IsHighSurrogate(value[index])&&index+1<value.Length&&char.IsLowSurrogate(value[index+1]))index++;index++;}return value.Substring(0,index);}
  public static void Rail(Rect view,float offset,float fullHeight)=>PixelUi.RailFace(view,offset,fullHeight);
 }
}
