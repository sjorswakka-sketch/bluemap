using System;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// A one-line text field in the style-2 UI (inventory search, persistence import): text_field / text_field_focus with the bitmap
 /// font and a blinking caret. A click inside focuses it, a click outside or Return/Escape ends typing; it takes typed characters,
 /// Backspace and paste (Ctrl/Cmd+V). Characters the font does not cover are still kept (they draw as the notdef glyph).
 /// </summary>
 public static class PixelTextField
 {
  /// <summary>Characters typed or pasted into any field (probe counter, cumulative).</summary>
  public static int Typed {get;private set;}
  /// <summary>Draws the field and handles input while focused; returns the new value.</summary>
  public static string Draw(Rect rect,string value,ref bool focused,int maxLength=64)
  {
   value=value??"";var e=Event.current;if(e==null)return value;
   if(e.type==EventType.MouseDown&&e.button==0){bool inside=rect.Contains(e.mousePosition);if(inside!=focused){focused=inside;if(inside)e.Use();}}
   if(focused&&e.type==EventType.KeyDown)
   {
    bool command=e.control||e.command;
    if(command&&e.keyCode==KeyCode.V){value=Append(value,GUIUtility.systemCopyBuffer,maxLength);e.Use();}
    else if(e.keyCode==KeyCode.Backspace){if(value.Length>0){int cut=value.Length-1;if(cut>0&&char.IsLowSurrogate(value[cut])&&char.IsHighSurrogate(value[cut-1]))cut--;value=value.Substring(0,cut);}e.Use();}
    else if(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter||e.keyCode==KeyCode.Escape){focused=false;e.Use();}
    else if(!command&&e.character!='\0'&&!char.IsControl(e.character)){value=Append(value,e.character.ToString(),maxLength);e.Use();}
    else if(!command&&e.character!='\0')e.Use();
   }
   if(e.type!=EventType.Repaint)return value;
   PixelUi.Frame(focused?"text_field_focus":"text_field",rect);
   var inner=PixelUi.Inset("text_field",rect);var ui=PixelUi.UiPx;
   // Long text shows its end, so the caret stays visible.
   string shown=value;float room=Math.Max(0,inner.width-2*ui.x);
   while(shown.Length>0&&PixelText.Advance(shown,TextTier.Body)>room){int cut=char.IsHighSurrogate(shown[0])&&shown.Length>1?2:1;shown=shown.Substring(cut);}
   PixelText.Draw(new Rect(inner.x,inner.y,inner.width,Math.Max(inner.height,PixelText.LineHeight(TextTier.Body))),shown,TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);
   if(focused&&Mathf.Repeat(Time.realtimeSinceStartup,1f)<.5f)
   {
    var field=PixelUi.Snap(rect);float x=inner.x+(shown.Length>0?PixelText.Advance(shown,TextTier.Body)+ui.x:0);
    PixelUi.SpriteAt("caret",new Vector2(Math.Min(x,inner.xMax-ui.x),field.y+3*ui.y));
   }
   return value;
  }
  static string Append(string value,string add,int maxLength)
  {
   if(string.IsNullOrEmpty(add))return value;add=add.Replace("\r","").Replace("\n"," ").Replace("\t"," ");
   int room=Math.Max(0,maxLength-value.Length);if(add.Length>room){add=add.Substring(0,room);if(add.Length>0&&char.IsHighSurrogate(add[add.Length-1]))add=add.Substring(0,add.Length-1);}
   Typed+=add.Length;return value+add;
  }
 }
}
