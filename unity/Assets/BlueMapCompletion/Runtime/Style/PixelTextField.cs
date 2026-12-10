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
   // The text sits in the content inset with its capitals centred; a field lower than a body line takes the small tier (PixelText
   // picks it), and the trimming below measures in that same tier so the end of the text and the caret stay visible.
   var inner=PixelUi.Inset("text_field",rect);var ui=PixelUi.UiPx;
   var tier=PixelText.TierIn(inner,"Ag",TextTier.Body,false);
   string shown=value;float room=Math.Max(0,inner.width-2*ui.x);
   while(shown.Length>0&&PixelText.Advance(shown,tier)>room){int cut=char.IsHighSurrogate(shown[0])&&shown.Length>1?2:1;shown=shown.Substring(cut);}
   PixelText.Draw(inner,shown,tier,UiTones.Ink,null,TextAnchor.MiddleLeft,false);
   if(focused&&Mathf.Repeat(Time.realtimeSinceStartup,1f)<.5f)
   {
    // The caret (1x9 ui px) ends on the baseline of the line, one ui px after the text, inside the field.
    PixelUi.Map();float u=PixelUi.Unit;var field=PixelUi.SnapPx(rect);var area=PixelUi.SnapPx(inner);
    float x=area.x+(shown.Length>0?PixelText.LineWidthUiPx(shown,tier)*u+u:0);
    float y=PixelText.LineTopPx(inner,tier,TextAnchor.MiddleLeft)+PixelText.BaselineUiPx(tier)*u-9*u;
    y=Mathf.Clamp(y,field.y+u,Math.Max(field.y+u,field.yMax-10*u));
    PixelUi.SpriteAtPx("caret",Math.Min(x,Math.Max(area.x,area.xMax-u)),y);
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
