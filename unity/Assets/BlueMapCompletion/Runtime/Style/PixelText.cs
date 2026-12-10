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
  // Vertical metrics of a tier in ui px from the line top (x Times for Large and Huge). A face without metrics counts its whole cell as ink.
  static int CapTopUi(Face f)=>f==null||f.data.capHeight<=0?0:Mathf.Clamp(f.data.capTop,0,f.data.lineHeight);
  static int CapHeightUi(Face f)=>f==null?12:f.data.capHeight>0?f.data.capHeight:f.data.baseline>0?f.data.baseline:f.data.lineHeight;
  static int BaselineUi(Face f)=>f==null?12:f.data.baseline>0?Math.Min(f.data.baseline,f.data.lineHeight):f.data.lineHeight;
  /// <summary>The row under the lowest ink (descenders included), at most the line height.</summary>
  static int InkBottomUi(Face f)=>f==null?12:f.data.baseline>0?Mathf.Clamp(f.data.baseline+Math.Max(0,f.data.descent),1,f.data.lineHeight):f.data.lineHeight;
  /// <summary>Rows from the top of the capitals to the lowest descender (the room a line needs when it may rise into the empty rows above the capitals).</summary>
  internal static int InkRowsUiPx(TextTier tier){var f=FaceOf(tier);return (InkBottomUi(f)-CapTopUi(f))*Times(tier);}
  /// <summary>Height of the capitals in ui px.</summary>
  internal static int CapRowsUiPx(TextTier tier)=>CapHeightUi(FaceOf(tier))*Times(tier);
  /// <summary>Rows from the line top to the baseline in ui px.</summary>
  internal static int BaselineUiPx(TextTier tier)=>BaselineUi(FaceOf(tier))*Times(tier);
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
   int u=PixelUi.U;return WrapAt(text,tier,width*SX/u/Times(tier));
  }
  /// <summary>The wrap at a limit in ui px of the base face (line width x Times(tier) is at most limit x Times(tier) screen ui px).</summary>
  static IReadOnlyList<string> WrapAt(string text,TextTier tier,float limit)
  {
   text=text??"";
   string key=((int)tier)+"|"+Mathf.Round(limit*1000)+"|"+text;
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
  /// <summary>Screen-px top of the first line and the tier of the last Draw that drew (for a caret next to the text).</summary>
  internal static float LastLineTopPx {get;private set;}
  internal static TextTier LastTier {get;private set;}=TextTier.Body;
  /// <summary>
  /// The tier a text gets in a screen-px area of roomUi x availUi ui px: the asked tier when a line (capitals to descenders) fits the
  /// height and, without wrap, the widest line fits the width; else the largest smaller tier that does; else the largest whose
  /// capitals fit (descenders are cropped); else Small. A label in a too low button so shrinks instead of running over the lip.
  /// </summary>
  static TextTier Choose(string text,TextTier tier,bool wrap,float roomUi,float availUi)
  {
   int widest(TextTier t){int w=0;foreach(var line in text.Split(newline))w=Math.Max(w,LineWidthUiPx(line,t));return w;}
   for(int pass=0;pass<4;pass++)
    for(var t=tier;t>=TextTier.Small;t--)
    {
     bool tall=pass%2==0?InkRowsUiPx(t)<=availUi+.001f:CapRowsUiPx(t)<=availUi+.001f;
     if(tall&&(pass>=2||wrap||widest(t)<=roomUi+.001f))return t;
    }
   return TextTier.Small;
  }
  /// <summary>The tier Draw will use for the text in this rect (see Choose); the asked tier outside OnGUI or for an empty rect.</summary>
  internal static TextTier TierIn(Rect rect,string text,TextTier tier,bool wrap)
  {
   if(string.IsNullOrEmpty(text)||FaceOf(tier)==null)return tier;PixelUi.Map();float u=PixelUi.Unit;
   if(!Area(rect,u,out float left,out float right,out float top,out float bottom))return tier;
   return Choose(text,tier,wrap,(right-left)/u,(bottom-top)/u);
  }
  /// <summary>
  /// The drawing area of a logical rect in screen px on the ui-px grid. Top and bottom round inward, so nothing is drawn under the
  /// rect. The width keeps every whole ui px of the rect (left rounds up, the width rounds down), so a line that Measure says fits
  /// the rect width never loses its last glyph to the inward rounding of both edges.
  /// </summary>
  static bool Area(Rect rect,float u,out float left,out float right,out float top,out float bottom)
  {
   float lx=PixelUi.ToPxX(rect.xMin),rx=PixelUi.ToPxX(rect.xMax),ty=PixelUi.ToPxY(rect.yMin),by=PixelUi.ToPxY(rect.yMax);
   if(rx<lx){var t=lx;lx=rx;rx=t;}if(by<ty){var t=ty;ty=by;by=t;}
   left=Mathf.Ceil(lx/u-.001f)*u;right=Math.Max(Mathf.Floor(rx/u+.001f)*u,left+Mathf.Floor((rx-lx)/u+.001f)*u);
   top=Mathf.Ceil(ty/u-.001f)*u;bottom=Mathf.Floor(by/u+.001f)*u;
   return right>left&&bottom>top;
  }
  /// <summary>Screen-px top of the first of n lines (row 0 upper, 1 middle, 2 lower) between top and bottom; see Draw.</summary>
  static float BlockTop(Face face,int k,float u,int n,int row,float top,float bottom)
  {
   float K=k*u,cell=face.data.lineHeight*K,capTop=CapTopUi(face)*K,cap=CapHeightUi(face)*K,inkBottom=InkBottomUi(face)*K;
   float y=row==0?top:row==1?top+Mathf.Floor((bottom-top-((n-1)*cell+cap))/2/u)*u-capTop:bottom-((n-1)*cell+inkBottom);
   float over=y+(n-1)*cell+inkBottom-bottom;if(over>0)y-=over;
   if(y<top-capTop)y=top-capTop;
   return y;
  }
  /// <summary>Screen-px top of a single line of the tier placed in the rect as Draw places it (the tier is taken as given). Map first.</summary>
  internal static float LineTopPx(Rect rect,TextTier tier,TextAnchor align)
  {
   var face=FaceOf(tier);float u=PixelUi.Unit;if(face==null||!Area(rect,u,out _,out _,out float top,out float bottom))return PixelUi.ToPxY(rect.y);
   return BlockTop(face,Times(tier),u,1,(int)align/3,top,bottom);
  }
  /// <summary>
  /// Draws text in the rect (Repaint only) with a 1-ui-px shadow down-right when shadow is set. wrap = word wrap at the rect width.
  /// Vertical placement uses the capitals: Middle centres the band from the first cap top to the last baseline, Upper puts the line
  /// top at the rect top, Lower puts the lowest descender on the rect bottom. Nothing is drawn under the rect: a block that would run
  /// past the bottom is lifted (at most into the empty rows above the capitals), a tier whose line does not fit the height (or,
  /// without wrap, the width) falls back to a smaller tier, further lines that do not fit are left out and the last rows are cropped.
  /// Glyphs past the right edge are clipped whole, like the old Clip style.
  /// </summary>
  public static void Draw(Rect rect,string text,TextTier tier,Color ink,Color? shadow=null,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true)
  {
   if(Event.current==null||Event.current.type!=EventType.Repaint||string.IsNullOrEmpty(text))return;
   if(FaceOf(tier)==null){missingDraws++;return;}
   PixelUi.Map();float u=PixelUi.Unit;
   if(!Area(rect,u,out float left,out float right,out float top,out float bottom))return;
   float roomUi=(right-left)/u;tier=Choose(text,tier,wrap,roomUi,(bottom-top)/u);
   var face=FaceOf(tier);var texture=face==null?null:PixelUi.Texture(face.data.sheet);if(texture==null){missingDraws++;return;}
   int k=Times(tier);float K=k*u,cell=face.data.lineHeight*K,baseline=BaselineUi(face)*K;
   IReadOnlyList<string> lines=wrap?WrapAt(text,tier,roomUi/k):text.Split(newline);
   int n=Math.Max(1,lines.Count);int column=(int)align%3;
   float y=BlockTop(face,k,u,n,(int)align/3,top,bottom);
   LastLineTopPx=y;LastTier=tier;
   var old=GUI.color;
   for(int pass=shadow.HasValue?0:1;pass<2;pass++)
   {
    GUI.color=pass==0?shadow.Value:ink;float off=pass==0?K:0;
    for(int i=0;i<lines.Count;i++)
    {
     float ly=y+i*cell;if(i>0&&ly+baseline>bottom+.01f)break;
     var codes=Resolve(lines[i]);float width=Width(face,codes,0,codes.Count)*K;
     float x=column==0?left:column==1?left+Mathf.Floor((right-left-width)/2/u)*u:right-width;if(x<left)x=left;
     int prev=-1;float pen=0;
     for(int c=0;c<codes.Count;c++)
     {
      int code=codes[c];if(prev>=0)pen+=face.Kern(prev,code)*K;var g=face.Glyph(code);prev=code;if(g==null)continue;
      float gx=x+pen;if(gx+g.w*K>right+u*.5f)break;
      if(g.w>0)
      {
       // Rows of the glyph cell (shadow included) that lie under the rect bottom are cropped.
       int rows=Math.Min(g.h,(int)Mathf.Floor((bottom-(ly+off))/K+.001f));
       if(rows>0){GUI.DrawTextureWithTexCoords(PixelUi.FromPx(gx+off,ly+off,g.w*K,rows*K),texture,Uv(texture,g.x,g.y,g.w,rows));PixelUi.CountQuad();glyphs++;}
      }
      pen+=g.advance*K;
     }
    }
   }
   GUI.color=old;
  }
  static Rect Uv(Texture2D texture,int x,int y,int w,int h){float s=PixelUi.SheetScale,W=texture.width,H=texture.height;return new Rect(x*s/W,1-(y+h)*s/H,w*s/W,h*s/H);}
  /// <summary>Draws with the shadow of the text colour (UiTones.ShadowFor).</summary>
  public static void DrawAuto(Rect rect,string text,TextTier tier,Color ink,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true)=>Draw(rect,text,tier,ink,UiTones.ShadowFor(ink),align,wrap);
  /// <summary>The logical width of one line without wrapping (for a caret after it).</summary>
  public static float Advance(string line,TextTier tier){return LineWidthUiPx(line,tier)*PixelUi.U/SX;}
 }
}
