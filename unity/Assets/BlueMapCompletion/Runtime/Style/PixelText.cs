using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The bitmap font of the style-2 UI (ui-font.json with the ui:font_body and ui:font_small sheets). Glyphs are white and tinted
 /// with the text colour; every glyph lands on the ui-px grid. Tiers: Small (line 8 ui px), Body (12), Large (body x2), Huge (body x3).
 /// Measure and Wrap work in logical 1152x648 units, so the existing shrink-to-fit loops keep working.
 /// Per character: the fallback string first ("" = nothing), then the glyph, else notdef (U+FFFD); '\n' breaks the line.
 /// </summary>
 public static class PixelText
 {
  [Serializable] sealed class FontFile{public int version=1,notdef=65533,newline=10,sheetScale=2;public TierData[] tiers=new TierData[0];public Fallback[] fallbacks=new Fallback[0];}
  [Serializable] sealed class TierData{public string name="",sheet="";public int sheetWidth=0,sheetHeight=0,lineHeight=12,baseline=0,capTop=0,capHeight=0,xHeight=0,descent=0,letterGap=1,spaceAdvance=0;public GlyphData[] glyphs=new GlyphData[0];public KernData[] kerning=new KernData[0];}
  [Serializable] sealed class GlyphData{public int code=0,x=0,y=0,w=0,h=0,advance=0;public string ch="";}
  [Serializable] sealed class KernData{public int left=0,right=0,amount=0;}
  [Serializable] sealed class Fallback{public int code=0;public string to="",note="";}
  sealed class Face
  {
   public TierData data;public readonly Dictionary<int,GlyphData> glyphs=new Dictionary<int,GlyphData>();public readonly Dictionary<long,int> kerning=new Dictionary<long,int>();public GlyphData notdef;
   public GlyphData Glyph(int code)=>glyphs.TryGetValue(code,out var g)?g:notdef;
   public int Kern(int left,int right)=>kerning.TryGetValue(((long)left<<21)|(uint)right,out var a)?a:0;
  }
  static Face body,small;static Dictionary<int,int[]> fallbacks;static bool loaded;
  static void Load()
  {
   if(loaded)return;loaded=true;fallbacks=new Dictionary<int,int[]>();
   var asset=Resources.Load<TextAsset>(PixelArtLibrary.Folder+"ui-font");if(asset==null)return;
   var file=JsonUtility.FromJson<FontFile>(asset.text);if(file?.tiers==null)return;
   foreach(var tier in file.tiers)
   {
    var face=new Face{data=tier};foreach(var g in tier.glyphs)face.glyphs[g.code]=g;foreach(var k in tier.kerning)face.kerning[((long)k.left<<21)|(uint)k.right]=k.amount;
    face.glyphs.TryGetValue(file.notdef,out face.notdef);if(face.notdef==null&&face.glyphs.TryGetValue('?',out var q))face.notdef=q;
    if(tier.name=="body")body=face;else if(tier.name=="small")small=face;
   }
   if(file.fallbacks!=null)foreach(var f in file.fallbacks)fallbacks[f.code]=Codes(f.to??"");
  }
  static int[] Codes(string text){var list=new List<int>(text.Length);for(int i=0;i<text.Length;i++){if(char.IsHighSurrogate(text[i])&&i+1<text.Length&&char.IsLowSurrogate(text[i+1])){list.Add(char.ConvertToUtf32(text[i],text[i+1]));i++;}else list.Add(text[i]);}return list.ToArray();}
  static Face FaceOf(TextTier tier){Load();return tier==TextTier.Small?small??body:body??small;}
  static int Times(TextTier tier)=>tier==TextTier.Large?2:tier==TextTier.Huge?3:1;
  /// <summary>True when the font file and both sheets are present.</summary>
  public static bool Ready{get{Load();return body!=null&&small!=null&&PixelUi.Texture(body.data.sheet)!=null&&PixelUi.Texture(small.data.sheet)!=null;}}
  /// <summary>Line height of a tier in ui px (8, 12, 24, 36).</summary>
  public static int LineUiPx(TextTier tier){var f=FaceOf(tier);return (f==null?12:f.data.lineHeight)*Times(tier);}
  static float SX=>Math.Max(1,Screen.width)/1152f;static float SY=>Math.Max(1,Screen.height)/648f;
  /// <summary>Line height of a tier in logical units: lineHeight x U / sy.</summary>
  public static float LineHeight(TextTier tier)=>LineUiPx(tier)*PixelUi.U/SY;
  /// <summary>The largest tier whose line height in logical units fits the size; Small when none does. For labels that shrink.</summary>
  public static TextTier FitTier(float logicalSize)
  {
   if(LineHeight(TextTier.Huge)<=logicalSize)return TextTier.Huge;if(LineHeight(TextTier.Large)<=logicalSize)return TextTier.Large;
   if(LineHeight(TextTier.Body)<=logicalSize)return TextTier.Body;return TextTier.Small;
  }
  /// <summary>The tier for an old TTF font size (1152 units): below 16 Small, up to 23 Body, up to 40 Large, above Huge.</summary>
  public static TextTier TierFor(int fontSize)=>fontSize<16?TextTier.Small:fontSize<24?TextTier.Body:fontSize<=40?TextTier.Large:TextTier.Huge;

  // ---- layout in ui px of the base tier ----
  /// <summary>The code points of a line after fallbacks ('\n' is kept).</summary>
  static List<int> Resolve(string text)
  {
   Load();var list=new List<int>(text?.Length??0);if(string.IsNullOrEmpty(text))return list;
   for(int i=0;i<text.Length;i++)
   {
    int code=text[i];if(char.IsHighSurrogate(text[i])&&i+1<text.Length&&char.IsLowSurrogate(text[i+1])){code=char.ConvertToUtf32(text[i],text[i+1]);i++;}
    if(code!='\n'&&fallbacks.TryGetValue(code,out var to))list.AddRange(to);else list.Add(code);
   }
   return list;
  }
  static int Width(Face face,List<int> codes,int start,int end)
  {
   if(face==null||end<=start)return 0;int pen=0,prev=-1;
   for(int i=start;i<end;i++){int c=codes[i];if(prev>=0)pen+=face.Kern(prev,c);var g=face.Glyph(c);pen+=g?.advance??0;prev=c;}
   return Math.Max(0,pen-face.data.letterGap);
  }
  static int Width(Face face,string line){var codes=Resolve(line);return Width(face,codes,0,codes.Count);}
  /// <summary>Width of one line (no wrapping) in ui px of the tier.</summary>
  public static int LineWidthUiPx(string line,TextTier tier)=>Width(FaceOf(tier),line??"")*Times(tier);

  // ---- wrap ----
  static readonly Dictionary<string,IReadOnlyList<string>> wraps=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
  static readonly char[] newline={'\n'};
  /// <summary>Greedy word wrap at a logical width (keeps '\n', splits a word longer than a line); cached per text, tier, width and screen.</summary>
  public static IReadOnlyList<string> Wrap(string text,TextTier tier,float width)
  {
   text=text??"";int u=PixelUi.U;float limit=width*SX/u/Times(tier);
   string key=((int)tier)+"|"+Mathf.Round(width*100)+"|"+Screen.width+"x"+Screen.height+"|"+text;
   if(wraps.TryGetValue(key,out var known))return known;
   var face=FaceOf(tier);var output=new List<string>();
   foreach(var para in text.Split(newline))
   {
    string line="";
    foreach(var w in para.Split(' '))
    {
     string word=w;string trial=line.Length==0?word:line+" "+word;
     if(Width(face,trial)<=limit+.001f){line=trial;continue;}
     if(line.Length>0)output.Add(line);
     while(word.Length>1&&Width(face,word)>limit+.001f)
     {
      int k=word.Length;while(k>1&&Width(face,word.Substring(0,k))>limit+.001f)k--;
      if(k<word.Length&&char.IsLowSurrogate(word[k])&&k>1)k--;
      output.Add(word.Substring(0,k));word=word.Substring(k);
     }
     line=word;
    }
    output.Add(line);
   }
   if(wraps.Count>4096)wraps.Clear();var result=output.AsReadOnly();wraps[key]=result;return result;
  }
  /// <summary>Size of the text in logical units; wrapped at wrapWidth when it is above 0. An empty text is one line high.</summary>
  public static Vector2 Measure(string text,TextTier tier,float wrapWidth=0)
  {
   IReadOnlyList<string> lines=wrapWidth>0?Wrap(text,tier,wrapWidth):(text??"").Split(newline);int widest=0;
   foreach(var line in lines)widest=Math.Max(widest,LineWidthUiPx(line,tier));int u=PixelUi.U;
   return new Vector2(widest*u/SX,lines.Count*LineUiPx(tier)*u/SY);
  }
  /// <summary>Height in logical units of the text wrapped at the width (the CalcHeight of the bitmap font).</summary>
  public static float Height(string text,TextTier tier,float width)=>Measure(text,tier,width).y;
  /// <summary>The characters of the text that the font does not cover in body and small (after fallbacks); "" when all are covered.</summary>
  public static string MissingGlyphs(string text)
  {
   Load();if(string.IsNullOrEmpty(text)||body==null||small==null)return string.IsNullOrEmpty(text)?"":"(font missing)";
   var missing=new StringBuilder();var seen=new HashSet<int>();
   foreach(var c in Resolve(text))if(c!='\n'&&(!body.glyphs.ContainsKey(c)||!small.glyphs.ContainsKey(c))&&seen.Add(c))missing.Append(char.ConvertFromUtf32(c));
   return missing.ToString();
  }

  // ---- draw ----
  static int glyphs,missingDraws;
  internal static void ResetFrame(){glyphs=0;}
  /// <summary>Glyph quads drawn in the last frame that drew UI (shadows included).</summary>
  public static int Glyphs=>glyphs;
  /// <summary>Text draws that could not happen because the font or a sheet is missing. Cumulative.</summary>
  public static int MissingFont=>missingDraws;
  /// <summary>
  /// Draws text in the rect (Repaint only) with a 1-ui-px shadow down-right when shadow is set. wrap = word wrap at the rect width.
  /// Glyphs past the right edge and lines past the bottom (except the first line) are clipped whole, like the old Clip style.
  /// </summary>
  public static void Draw(Rect rect,string text,TextTier tier,Color ink,Color? shadow=null,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true)
  {
   if(Event.current==null||Event.current.type!=EventType.Repaint||string.IsNullOrEmpty(text))return;
   var face=FaceOf(tier);var texture=face==null?null:PixelUi.Texture(face.data.sheet);if(texture==null){missingDraws++;return;}
   PixelUi.Map();float u=PixelUi.Unit;int k=Times(tier);float cell=face.data.lineHeight*k*u;
   IReadOnlyList<string> lines=wrap?Wrap(text,tier,rect.width):text.Split(newline);
   float left=Mathf.Ceil(PixelUi.ToPxX(rect.xMin)/u-.001f)*u,right=Mathf.Floor(PixelUi.ToPxX(rect.xMax)/u+.001f)*u,top=Mathf.Ceil(PixelUi.ToPxY(rect.yMin)/u-.001f)*u,bottom=Mathf.Floor(PixelUi.ToPxY(rect.yMax)/u+.001f)*u;
   float block=lines.Count*cell,y=top;
   int column=(int)align%3,row=(int)align/3;
   if(row==1)y=top+Mathf.Floor((bottom-top-block)/2/u)*u;else if(row==2)y=bottom-block;if(y<top&&row!=0)y=top;
   var old=GUI.color;
   for(int pass=shadow.HasValue?0:1;pass<2;pass++)
   {
    GUI.color=pass==0?shadow.Value:ink;float off=pass==0?k*u:0;
    for(int i=0;i<lines.Count;i++)
    {
     float ly=y+i*cell;if(i>0&&ly+cell>bottom+cell*.5f)break;
     var codes=Resolve(lines[i]);float width=Width(face,codes,0,codes.Count)*k*u;
     float x=column==0?left:column==1?left+Mathf.Floor((right-left-width)/2/u)*u:right-width;if(x<left)x=left;
     int prev=-1;float pen=0;
     for(int c=0;c<codes.Count;c++)
     {
      int code=codes[c];if(prev>=0)pen+=face.Kern(prev,code)*k*u;var g=face.Glyph(code);prev=code;if(g==null)continue;
      float gx=x+pen;if(gx+g.w*k*u>right+u*.5f)break;
      if(g.w>0){GUI.DrawTextureWithTexCoords(PixelUi.FromPx(gx+off,ly+off,g.w*k*u,g.h*k*u),texture,Uv(face,texture,g));PixelUi.CountQuad();glyphs++;}
      pen+=g.advance*k*u;
     }
    }
   }
   GUI.color=old;
  }
  static Rect Uv(Face face,Texture2D texture,GlyphData g){float s=PixelUi.SheetScale,W=texture.width,H=texture.height;return new Rect(g.x*s/W,1-(g.y+g.h)*s/H,g.w*s/W,g.h*s/H);}
  /// <summary>Draws with the shadow of the text colour (UiTones.ShadowFor).</summary>
  public static void DrawAuto(Rect rect,string text,TextTier tier,Color ink,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true)=>Draw(rect,text,tier,ink,UiTones.ShadowFor(ink),align,wrap);
  /// <summary>The logical width of one line without wrapping (for a caret after it).</summary>
  public static float Advance(string line,TextTier tier){return LineWidthUiPx(line,tier)*PixelUi.U/SX;}
 }
}
