using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 public enum UiState { Normal, Focus, Pressed, Disabled, Selected }
 public enum TextTier { Small, Body, Large, Huge }
 /// <summary>
 /// The UI of style 2, variant B "hout en perkament": parchment windows in wooden frames, drawn from the ui:* sheets with the
 /// 9-slice rules of ui-pieces.json. One ui px is one drawn pixel of the world (PixelPicture Scale screen px), so every edge lies on
 /// the art grid. Layouts stay in the 1152x648 canvas: a rect is snapped INWARD to the grid and a frame draws inside it, so every
 /// LayoutFits and Contains check keeps its meaning. Drawing happens on Repaint only; clicks use MouseUp like StoryUi.Button did.
 /// </summary>
 public static class PixelUi
 {
  /// <summary>Sheet px per ui px. The ui:* sheets are stored at 1x since 0.75 (2 until 0.74), like every sheet of the art library.</summary>
  public const int SheetScale=1;
  [Serializable] sealed class PieceFile{public int version=1,sheetScale=1;public Piece[] pieces=new Piece[0];}
  [Serializable] internal sealed class Piece{public string id="",sheet="",edges="",center="",group="",notes="";public int x=0,y=0,w=0,h=0,frames=1,l=0,t=0,r=0,b=0,il=0,it=0,ir=0,ib=0,periodX=0,periodY=0;public bool sliced=false;public float pivotX=0,pivotY=0;}
  static Dictionary<string,Piece> pieces;
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
  static Dictionary<string,Piece> Pieces
  {
   get
   {
    if(pieces!=null)return pieces;pieces=new Dictionary<string,Piece>(StringComparer.Ordinal);
    var data=Resources.Load<TextAsset>(PixelArtLibrary.Folder+"ui-pieces");if(data==null)return pieces;
    var file=JsonUtility.FromJson<PieceFile>(data.text);if(file?.pieces!=null)foreach(var piece in file.pieces)if(!string.IsNullOrEmpty(piece.id))pieces[piece.id]=piece;
    return pieces;
   }
  }
  internal static Piece Find(string id)=>id!=null&&Pieces.TryGetValue(id,out var piece)?piece:null;
  /// <summary>The sheet texture of a ui:* library id (frames[0].texture covers the whole file), cached.</summary>
  public static Texture2D Texture(string sheet)
  {
   // A miss or a texture that was destroyed (library rebuilt) is looked up again, so one early miss does not stick for the session.
   if(string.IsNullOrEmpty(sheet))return null;if(textures.TryGetValue(sheet,out var known)&&known!=null)return known;
   Texture2D texture=null;if(PixelArtLibrary.Shared.TryFrames(sheet,out var frames)&&frames.Count>0&&frames[0]!=null)texture=frames[0].texture;
   textures[sheet]=texture;return texture;
  }
  /// <summary>True when the piece exists in ui-pieces.json and its sheet is loaded.</summary>
  public static bool Has(string piece){var p=Find(piece);return p!=null&&Texture(p.sheet)!=null;}
  /// <summary>Size of a piece in ui px (one frame), zero when unknown.</summary>
  public static Vector2Int PieceSize(string piece){var p=Find(piece);return p==null?Vector2Int.zero:new Vector2Int(p.w,p.h);}

  // ---- units ----
  /// <summary>Screen px per ui px: PixelPicture.For(Screen.width, Screen.height).Scale (3 at 1080p, 2 at 1152x648, 720p and 960x540).</summary>
  public static int U=>PixelPicture.For(Screen.width,Screen.height).Scale;
  static float SX=>Math.Max(1,Screen.width)/1152f;static float SY=>Math.Max(1,Screen.height)/648f;
  /// <summary>One ui px in logical (1152x648) units: (U/sx, U/sy).</summary>
  public static Vector2 UiPx=>new Vector2(U/SX,U/SY);
  // Mapping of the current GUI space (group offsets and GUI.matrix included) to screen px, taken once per draw call.
  static Vector2 origin,scale=Vector2.one;static int unit=2;
  internal static void Map()
  {
   unit=U;
   // Outside OnGUI (layout queries of probes) the logical space is the plain 1152x648 canvas.
   if(Event.current==null){origin=Vector2.zero;scale=new Vector2(SX,SY);return;}
   var m=GUI.matrix;var m00=Math.Abs(m.m00)<1e-5f?1:m.m00;var m11=Math.Abs(m.m11)<1e-5f?1:m.m11;
   var a=GUIUtility.GUIToScreenPoint(Vector2.zero);var b=GUIUtility.GUIToScreenPoint(new Vector2(256,256));var d=(b-a)/256f;
   if(Math.Abs(d.x-m00)<.002f&&Math.Abs(d.y-m11)<.002f&&Math.Abs(d.x)>1e-5f&&Math.Abs(d.y)>1e-5f){origin=a;scale=d;}
   // GUIToScreenPoint without the matrix: the group offset is in logical units, so the matrix (scale and translation) maps it.
   else{origin=new Vector2(a.x*m00+m.m03,a.y*m11+m.m13);scale=new Vector2(m00,m11);}
  }
  internal static int Unit=>unit;
  internal static float ToPxX(float x)=>origin.x+x*scale.x;internal static float ToPxY(float y)=>origin.y+y*scale.y;
  internal static Rect FromPx(float x,float y,float w,float h)=>new Rect((x-origin.x)/scale.x,(y-origin.y)/scale.y,w/scale.x,h/scale.y);
  /// <summary>A logical rect in screen px, rounded inward to the ui-px grid (left/top up, right/bottom down). Call Map first.</summary>
  internal static Rect SnapPx(Rect logical)
  {
   float u=unit,l=Mathf.Ceil(ToPxX(logical.xMin)/u-.001f)*u,t=Mathf.Ceil(ToPxY(logical.yMin)/u-.001f)*u,r=Mathf.Floor(ToPxX(logical.xMax)/u+.001f)*u,b=Mathf.Floor(ToPxY(logical.yMax)/u+.001f)*u;
   return new Rect(l,t,Math.Max(0,r-l),Math.Max(0,b-t));
  }
  /// <summary>The rect snapped inward to the ui-px grid, in logical units of the current GUI space.</summary>
  public static Rect Snap(Rect logical){Map();var px=SnapPx(logical);return FromPx(px.x,px.y,px.width,px.height);}
  /// <summary>The content rect of a piece: the snapped rect minus the piece inset (il, it, ir, ib ui px), in logical units.</summary>
  public static Rect Inset(string piece,Rect logical)
  {
   Map();var px=SnapPx(logical);var p=Find(piece);if(p==null)return FromPx(px.x,px.y,px.width,px.height);float u=unit;
   float l=px.x+p.il*u,t=px.y+p.it*u,r=Math.Max(l,px.xMax-p.ir*u),b=Math.Max(t,px.yMax-p.ib*u);return FromPx(l,t,r-l,b-t);
  }

  // ---- counters ----
  static int counted=-1;
  static void Count(){if(counted==Time.frameCount)return;counted=Time.frameCount;frames=0;quads=0;PixelText.ResetFrame();}
  static int frames,quads;
  /// <summary>Pieces drawn in the last frame that drew UI (reset at the first draw of a new frame).</summary>
  public static int Frames=>frames;
  /// <summary>Texture quads drawn in the last frame that drew UI (pieces and glyphs).</summary>
  public static int Quads=>quads;
  /// <summary>Frame number of the last frame that drew UI.</summary>
  public static int CountedFrame=>counted;
  /// <summary>Calls of a leftover default-skin route (GUI.Button/Box/TextField/Toggle); stays 0. Cumulative, never reset.</summary>
  public static int FallbackCalls {get;private set;}
  /// <summary>Count one leftover default-skin call (for code that still has to use one).</summary>
  public static void CountFallback()=>FallbackCalls++;
  /// <summary>Draws of a piece that is not in ui-pieces.json or whose sheet is missing. Cumulative.</summary>
  public static int MissingPieces {get;private set;}
  /// <summary>The id (and sheet) of the last piece counted in MissingPieces, "" when none; for a one-line probe detail.</summary>
  public static string LastMissing {get;private set;}="";
  /// <summary>The last frame rect drawn, in screen px; its edges are multiples of U.</summary>
  public static Rect LastFrameScreen {get;private set;}
  /// <summary>The last piece id drawn as a frame.</summary>
  public static string LastFramePiece {get;private set;}="";
  internal static void CountQuad(){Count();quads++;}
  static bool Repaint=>Event.current!=null&&Event.current.type==EventType.Repaint;

  // ---- primitives ----
  /// <summary>Draws the source rect (1x ui px, origin top-left of the sheet) of a sheet into a screen-px rect. Repaint only; Map first.</summary>
  internal static void Blit(Texture2D texture,float x,float y,float w,float h,float px,float py,float pw,float ph)
  {
   if(texture==null||w<=0||h<=0||pw<=0||ph<=0)return;float W=texture.width,H=texture.height,s=SheetScale;
   GUI.DrawTextureWithTexCoords(FromPx(px,py,pw,ph),texture,new Rect(x*s/W,1-(y+h)*s/H,w*s/W,h*s/H));CountQuad();
  }
  static void Tile(Texture2D texture,float x,float y,float w,float h,float px,float py,float pw,float ph,bool alongX,bool alongY,float u)
  {
   float stepX=alongX?w*u:pw,stepY=alongY?h*u:ph;
   for(float oy=0;oy<ph-.01f;oy+=stepY)
   {
    float segY=Math.Min(stepY,ph-oy);
    for(float ox=0;ox<pw-.01f;ox+=stepX){float segX=Math.Min(stepX,pw-ox);Blit(texture,x,y,alongX?segX/u:w,alongY?segY/u:h,px+ox,py+oy,segX,segY);}
   }
  }
  static void Part(Texture2D texture,Piece p,string mode,float x,float y,float w,float h,float px,float py,float pw,float ph,bool horizontal,float u)
  {
   if(pw<=0||ph<=0||w<=0||h<=0)return;
   if(mode=="tile")Tile(texture,x,y,w,h,px,py,pw,ph,horizontal,!horizontal,u);
   else Blit(texture,x,y,w,h,px,py,pw,ph);
  }
  /// <summary>9-slice of a piece into a screen-px rect (multiples of u).</summary>
  static void Slice(Piece p,Texture2D texture,Rect px,int frame=0)
  {
   float u=unit,sx=p.x+frame*p.w,sy=p.y;
   if(!p.sliced){Blit(texture,sx,sy,p.w,p.h,px.x,px.y,px.width,px.height);return;}
   float W=px.width/u,H=px.height/u;
   // Corners are drawn once at their own size; on a rect smaller than l+r or t+b they are cropped.
   float l=Math.Min(p.l,Mathf.Floor(W/2)),r=Math.Min(p.r,W-l),t=Math.Min(p.t,Mathf.Floor(H/2)),b=Math.Min(p.b,H-t);
   float mw=p.w-p.l-p.r,mh=p.h-p.t-p.b,cw=W-l-r,ch=H-t-b;
   float x0=px.x,x1=px.x+l*u,x2=px.xMax-r*u,y0=px.y,y1=px.y+t*u,y2=px.yMax-b*u;
   bool cornersOnly=mw<=0||mh<=0;
   Blit(texture,sx,sy,l,t,x0,y0,l*u,t*u);
   Blit(texture,sx+p.w-r,sy,r,t,x2,y0,r*u,t*u);
   Blit(texture,sx,sy+p.h-b,l,b,x0,y2,l*u,b*u);
   Blit(texture,sx+p.w-r,sy+p.h-b,r,b,x2,y2,r*u,b*u);
   if(cw>0&&mw>0)
   {
    Part(texture,p,p.edges,sx+p.l,sy,mw,t,x1,y0,cw*u,t*u,true,u);
    Part(texture,p,p.edges,sx+p.l,sy+p.h-b,mw,b,x1,y2,cw*u,b*u,true,u);
   }
   if(ch>0&&mh>0)
   {
    Part(texture,p,p.edges,sx,sy+p.t,l,mh,x0,y1,l*u,ch*u,false,u);
    Part(texture,p,p.edges,sx+p.w-r,sy+p.t,r,mh,x2,y1,r*u,ch*u,false,u);
   }
   if(cw>0&&ch>0&&!cornersOnly&&p.center!="hollow")
   {
    if(p.center=="tile")Tile(texture,sx+p.l,sy+p.t,mw,mh,x1,y1,cw*u,ch*u,true,true,u);
    else Blit(texture,sx+p.l,sy+p.t,mw,mh,x1,y1,cw*u,ch*u);
   }
  }
  static bool Ready(string piece,out Piece p,out Texture2D texture)
  {
   p=Find(piece);texture=p==null?null:Texture(p.sheet);if(texture!=null)return true;MissingPieces++;LastMissing=(piece??"(null)")+(p==null?" (not in ui-pieces)":" (sheet "+p.sheet+" missing)");return false;
  }
  /// <summary>Draws a piece by the 9-slice rules inside the rect (snapped inward). A fixed sprite is stretched to the snapped rect.</summary>
  public static void Frame(string piece,Rect rect)
  {
   if(!Repaint)return;if(!Ready(piece,out var p,out var texture))return;Map();var px=SnapPx(rect);if(px.width<=0||px.height<=0)return;
   Slice(p,texture,px);Count();frames++;LastFrameScreen=px;LastFramePiece=piece;
  }
  /// <summary>The piece id of a control in a state: "button", "slot", "tab", "text_field", "swatch", "close", "arrow_left", "arrow_right", "toggle", "fishing_zone".</summary>
  public static string PieceFor(string control,UiState state)
  {
   bool on=state==UiState.Focus||state==UiState.Selected||state==UiState.Pressed;
   switch(control)
   {
    case "button":return state==UiState.Focus||state==UiState.Selected?"button_focus":state==UiState.Pressed?"button_pressed":state==UiState.Disabled?"button_disabled":"button_normal";
    case "slot":return on?"slot_selected":"slot_normal";
    case "tab":return on?"tab_selected":"tab_normal";
    case "text_field":return on?"text_field_focus":"text_field";
    case "swatch":return on?"swatch_frame_selected":"swatch_frame";
    case "close":return on?"close_focus":"close";
    case "arrow_left":return on?"arrow_left_focus":"arrow_left";
    case "arrow_right":return on?"arrow_right_focus":"arrow_right";
    case "toggle":return on?"toggle_on":"toggle_off";
    case "fishing_zone":return on?"fishing_zone_in":"fishing_zone";
    default:return control;
   }
  }
  public static void Frame(string control,Rect rect,UiState state)=>Frame(PieceFor(control,state),rect);
  /// <summary>A fixed sprite at its own size times scale; its pivot (ui px) lands on the point, rounded to the ui-px grid.</summary>
  public static void Sprite(string piece,Vector2 pivotAt,int scale=1,int frame=0)
  {
   if(!Repaint)return;if(!Ready(piece,out var p,out var texture))return;Map();float u=unit;scale=Math.Max(1,scale);frame=Mathf.Clamp(frame,0,Math.Max(0,p.frames-1));
   float x=Mathf.Round(ToPxX(pivotAt.x)/u)*u-p.pivotX*u*scale,y=Mathf.Round(ToPxY(pivotAt.y)/u)*u-p.pivotY*u*scale;
   Blit(texture,p.x+frame*p.w,p.y,p.w,p.h,x,y,p.w*u*scale,p.h*u*scale);
  }
  /// <summary>Places a sprite with its top-left corner at a point (no pivot); returns its screen-px rect.</summary>
  internal static Rect SpriteAtPx(string piece,float pxX,float pxY,int scale=1,int frame=0)
  {
   if(!Ready(piece,out var p,out var texture))return default;float u=unit;var place=new Rect(pxX,pxY,p.w*u*scale,p.h*u*scale);
   if(Repaint)Blit(texture,p.x+Mathf.Clamp(frame,0,Math.Max(0,p.frames-1))*p.w,p.y,p.w,p.h,place.x,place.y,place.width,place.height);return place;
  }
  /// <summary>A fixed sprite at the largest whole multiple that fits the rect (at least 1), centred and on the grid.</summary>
  public static void Icon(string piece,Rect rect)=>Icon(piece,rect,0);
  public static void Icon(string piece,Rect rect,int frame)
  {
   if(!Repaint)return;var p=Find(piece);if(p==null){MissingPieces++;LastMissing=(piece??"(null)")+" (not in ui-pieces)";return;}Map();float u=unit;var px=SnapPx(rect);
   int k=Math.Max(1,(int)Math.Floor(Math.Min(px.width/(p.w*u),px.height/(p.h*u))));
   float x=px.x+Mathf.Floor((px.width/u-p.w*k)/2)*u,y=px.y+Mathf.Floor((px.height/u-p.h*k)/2)*u;SpriteAtPx(piece,x,y,k,frame);
  }
  /// <summary>A flat colour on the ui-px grid (snapped inward). For swatches, plan cells and other flat areas.</summary>
  public static void Fill(Rect rect,Color colour)
  {
   if(!Repaint)return;Map();var px=SnapPx(rect);if(px.width<=0||px.height<=0)return;
   var old=GUI.color;GUI.color=colour;GUI.DrawTexture(FromPx(px.x,px.y,px.width,px.height),Texture2D.whiteTexture);GUI.color=old;CountQuad();
  }
  /// <summary>A flat border of a whole number of ui px inside the snapped rect.</summary>
  public static void Border(Rect rect,Color colour,int uiPx=1)
  {
   if(!Repaint)return;Map();var px=SnapPx(rect);float w=Math.Max(1,uiPx)*unit;if(px.width<=0||px.height<=0)return;
   var old=GUI.color;GUI.color=colour;
   void Bar(float x,float y,float bw,float bh){if(bw>0&&bh>0){GUI.DrawTexture(FromPx(x,y,bw,bh),Texture2D.whiteTexture);CountQuad();}}
   Bar(px.x,px.y,px.width,Math.Min(w,px.height));Bar(px.x,Math.Max(px.y,px.yMax-w),px.width,Math.Min(w,px.height));
   Bar(px.x,px.y+w,Math.Min(w,px.width),px.height-2*w);Bar(Math.Max(px.x,px.xMax-w),px.y+w,Math.Min(w,px.width),px.height-2*w);
   GUI.color=old;
  }
  /// <summary>ModalDim over the whole screen.</summary>
  public static void Dim()
  {
   if(!Repaint)return;Map();var old=GUI.color;GUI.color=UiTones.ModalDim;GUI.DrawTexture(FromPx(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);GUI.color=old;CountQuad();
  }

  // ---- controls ----
  static bool down;static Rect downRect;
  /// <summary>True on the MouseUp of the left button inside the rect (the click rule of StoryUi.Button; the event is not used).</summary>
  public static bool Clicked(Rect rect){var e=Event.current;return e!=null&&e.type==EventType.MouseUp&&e.button==0&&rect.Contains(e.mousePosition);}
  static void Track(Rect rect)
  {
   var e=Event.current;if(e==null)return;
   if(e.type==EventType.MouseDown&&e.button==0&&rect.Contains(e.mousePosition)){down=true;downRect=rect;}
   else if(e.type==EventType.MouseUp&&e.button==0)down=false;
  }
  static bool Held(Rect rect){var e=Event.current;return down&&downRect==rect&&e!=null&&rect.Contains(e.mousePosition);}
  /// <summary>Draws a button face with its label (no input). Focus adds the gold rim and the focus arrow to the left.</summary>
  public static void ButtonFace(Rect rect,string label,bool focus=false,bool enabled=true,TextTier tier=TextTier.Body,TextAnchor align=TextAnchor.MiddleCenter)
  {
   Track(rect);if(!Repaint)return;
   var state=!enabled?UiState.Disabled:Held(rect)?UiState.Pressed:focus?UiState.Focus:UiState.Normal;
   Frame("button",rect,state);if(focus&&enabled)FocusArrow(rect);
   if(string.IsNullOrEmpty(label))return;
   // The label area is the content inset of the face in this state (pressed sits 2 ui px lower) plus the last face row above the lip.
   // PixelText centres the capitals in it and drops to a smaller tier when the face is too low, so the label never runs over the lip.
   Map();var px=SnapPx(rect);var p=Find(PieceFor("button",state))??Find("button_normal");float u=unit;
   int il=p?.il??5,it=p?.it??2,ir=p?.ir??5,ib=p?.ib??4;
   float l=px.x+il*u,t=px.y+it*u,r=Math.Max(l,px.xMax-ir*u),b=Math.Max(t,px.yMax-Math.Max(0,ib-1)*u);
   // A label never wraps; when it is wider than the face it may use the outer margin (3 ui px from the edge), where only flat paper lies.
   if(PixelText.LineWidthUiPx(label,tier)*u>r-l){l=Math.Min(l,px.x+3*u);r=Math.Max(r,px.xMax-3*u);}
   PixelText.Draw(FromPx(l,t,r-l,b-t),label,tier,enabled?UiTones.Ink:UiTones.InkDisabled,null,align,false);
  }
  /// <summary>A button: true on MouseUp inside the rect while enabled (the click rule of StoryUi.Button).</summary>
  public static bool Button(Rect rect,string label,bool focus=false,bool enabled=true,TextTier tier=TextTier.Body,TextAnchor align=TextAnchor.MiddleCenter)
  {ButtonFace(rect,label,focus,enabled,tier,align);return enabled&&Clicked(rect);}
  /// <summary>The gold focus arrow left of a control: at (x-8, y+(face_h-9)/2) ui px, face_h = control h - 2.</summary>
  public static void FocusArrow(Rect control)
  {
   if(!Repaint)return;Map();var px=SnapPx(control);float u=unit;float faceH=px.height/u-2;
   SpriteAtPx("focus_arrow",px.x-8*u,px.y+Mathf.Floor((faceH-9)/2)*u);
  }
  /// <summary>A tab: tab_normal (draw it before the window) or tab_selected (after it); label InkOnWood or Ink. True on click.</summary>
  public static bool Tab(Rect rect,string label,bool selected)
  {
   if(Repaint)
   {
    var piece=selected?"tab_selected":"tab_normal";Frame(piece,rect);
    if(!string.IsNullOrEmpty(label))
    {
     // Line top at y+2 (normal) or y+3 (selected) ui px as in the contract; the area ends at the tab bottom, so PixelText lifts or
     // shrinks a label that would run past it instead of drawing under the tab.
     var p=Find(piece);Map();var px=SnapPx(rect);float u=unit;int il=p?.il??4,ir=p?.ir??4;
     float l=px.x+il*u,r=Math.Max(l,px.xMax-ir*u),t=Math.Min(px.yMax,px.y+(selected?3:2)*u);var area=FromPx(l,t,r-l,px.yMax-t);
     var ink=selected?UiTones.Ink:UiTones.InkOnWood;PixelText.Draw(area,label,TextTier.Body,ink,UiTones.ShadowFor(ink),TextAnchor.UpperCenter,false);
    }
   }
   return Clicked(rect);
  }
  /// <summary>The rect of the close seal of a window: 13x13 ui px at (x+w-11, y-4).</summary>
  public static Rect CloseRect(Rect window){Map();var px=SnapPx(window);float u=unit;return FromPx(px.xMax-11*u,px.y-4*u,13*u,13*u);}
  /// <summary>The close seal on the window's top-right corner; true on click.</summary>
  public static bool Close(Rect window,bool focus=false)
  {
   var hit=CloseRect(window);if(Repaint){Map();var px=SnapPx(window);float u=unit;SpriteAtPx(focus?"close_focus":"close",px.xMax-11*u,px.y-4*u);}
   return Clicked(hit);
  }
  /// <summary>A step button ‹ or › (12x14 ui px, centred in the rect); true on click.</summary>
  public static bool Step(Rect rect,bool right,bool focus=false)
  {
   Icon(PieceFor(right?"arrow_right":"arrow_left",focus?UiState.Focus:UiState.Normal),rect);return Clicked(rect);
  }
  /// <summary>A switch (24x12 ui px) at the left of the rect, the label after it; returns the new value (flipped on click).</summary>
  public static bool Toggle(Rect rect,bool value,string label=null)
  {
   if(Repaint)
   {
    Map();var px=SnapPx(rect);float u=unit;float y=px.y+Mathf.Floor((px.height/u-12)/2)*u;SpriteAtPx(value?"toggle_on":"toggle_off",px.x,y);
    if(!string.IsNullOrEmpty(label)){var area=FromPx(px.x+28*u,px.y,Math.Max(0,px.width-28*u),px.height);PixelText.Draw(area,label,TextTier.Body,UiTones.Ink,null,TextAnchor.MiddleLeft,false);}
   }
   return Clicked(rect)?!value:value;
  }
  /// <summary>An inventory or gear slot, the favourite star at (x+w-10, y+1) ui px; true on click.</summary>
  public static bool Slot(Rect rect,bool selected,bool favourite=false)
  {
   if(Repaint)
   {
    Frame(selected?"slot_selected":"slot_normal",rect);
    if(favourite){Map();var px=SnapPx(rect);float u=unit;SpriteAtPx("slot_star",px.xMax-10*u,px.y+u);}
   }
   return Clicked(rect);
  }
  /// <summary>The inset of a slot, where its icon goes.</summary>
  public static Rect SlotInset(Rect rect)=>Inset("slot_normal",rect);
  /// <summary>A bar: bar_frame plus a fill_* piece ("fill_xp", "fill_stamina", ...) of inset width x value; skipped below 1 ui px.</summary>
  public static void Bar(Rect rect,float value,string fill)
  {
   if(!Repaint)return;Frame("bar_frame",rect);if(!Ready(fill,out var p,out var texture))return;Map();
   var px=SnapPx(rect);var f=Find("bar_frame");float u=unit;float l=px.x+(f?.il??2)*u,t=px.y+(f?.it??2)*u,w=px.width-((f?.il??2)+(f?.ir??2))*u,h=px.height-((f?.it??2)+(f?.ib??2))*u;
   if(w<=0||h<=0)return;float units=Mathf.Floor(w/u*Mathf.Clamp01(value));if(units<1)return;Slice(p,texture,new Rect(l,t,units*u,h));
  }
  /// <summary>The vertical fishing progress bar: bar_frame plus fill_fishing_progress rising from the bottom.</summary>
  public static void VerticalBar(Rect rect,float value)
  {
   if(!Repaint)return;Frame("bar_frame",rect);if(!Ready("fill_fishing_progress",out var p,out var texture))return;Map();
   var px=SnapPx(rect);var f=Find("bar_frame");float u=unit;float l=px.x+(f?.il??2)*u,t=px.y+(f?.it??2)*u,w=px.width-((f?.il??2)+(f?.ir??2))*u,h=px.height-((f?.it??2)+(f?.ib??2))*u;
   if(w<=0||h<=0)return;float units=Mathf.Floor(h/u*Mathf.Clamp01(value));if(units<1)return;Slice(p,texture,new Rect(l,t+h-units*u,w,units*u));
  }
  /// <summary>The rect of the scroll rail of a view: 6 ui px wide, 3 logical right of the view.</summary>
  public static Rect RailRect(Rect view)=>new Rect(view.xMax+3,view.y,6*UiPx.x+UiPx.x*.5f,view.height);
  static Rect ThumbPx(Rect rail,float scroll,float viewHeight,float contentHeight,float u)
  {
   float h=Math.Max(6*u,Mathf.Round(rail.height*viewHeight/contentHeight/u)*u);h=Math.Min(h,rail.height);
   float y=rail.y+Mathf.Round((rail.height-h)*Mathf.Clamp01(scroll/(contentHeight-viewHeight))/u)*u;return new Rect(rail.x,y,rail.width,h);
  }
  /// <summary>Draws the rail, thumb and grip of a scrolled view (no input); nothing when everything fits.</summary>
  public static void RailFace(Rect view,float scroll,float contentHeight)
  {
   if(!Repaint||contentHeight<=view.height)return;Map();var rail=SnapPx(RailRect(view));if(rail.width<=0||rail.height<=0)return;float u=unit;
   rail.width=6*u;var rp=Find("scroll_rail");var tp=Find("scroll_thumb");
   if(rp!=null&&Texture(rp.sheet)!=null){Slice(rp,Texture(rp.sheet),rail);Count();frames++;}
   var thumb=ThumbPx(rail,scroll,view.height,contentHeight,u);
   if(tp!=null&&Texture(tp.sheet)!=null)Slice(tp,Texture(tp.sheet),thumb);
   if(thumb.height>=10*u)SpriteAtPx("scroll_grip",thumb.x+2*u,thumb.y+Mathf.Floor((thumb.height/u-4)/2)*u);
  }
  static bool railDrag;static Rect railView;
  /// <summary>The rail of a scrolled view with thumb dragging; returns the new scroll (clamped to 0..content-view).</summary>
  public static float Rail(Rect view,float scroll,float contentHeight)
  {
   float max=Math.Max(0,contentHeight-view.height);scroll=Mathf.Clamp(scroll,0,max);RailFace(view,scroll,contentHeight);if(max<=0)return 0;
   var e=Event.current;if(e==null)return scroll;var rail=RailRect(view);
   if(e.type==EventType.MouseDown&&e.button==0&&rail.Contains(e.mousePosition)){railDrag=true;railView=view;}
   if(railDrag&&railView==view&&(e.type==EventType.MouseDown||e.type==EventType.MouseDrag))
   {
    float thumb=Math.Max(6*UiPx.y,rail.height*view.height/contentHeight);scroll=Mathf.Clamp((e.mousePosition.y-rail.y-thumb/2)/Math.Max(1,rail.height-thumb)*max,0,max);e.Use();
   }
   if(e.type==EventType.MouseUp&&railDrag&&railView==view){railDrag=false;e.Use();}
   return scroll;
  }
  /// <summary>A speech bubble with the tail nearest the speaker (bubble_tail left of the centre, bubble_tail_right right of it).</summary>
  public static void Bubble(Rect rect,Vector2 speaker)
  {
   if(!Repaint)return;Frame("bubble",rect);Map();var px=SnapPx(rect);float u=unit;if(px.width<=0)return;
   bool right=ToPxX(speaker.x)>px.center.x;float tip=right?3:2;
   float x=Mathf.Round((ToPxX(speaker.x)-tip*u)/u)*u;x=Mathf.Clamp(x,px.x+3*u,Math.Max(px.x+3*u,px.xMax-9*u));
   SpriteAtPx(right?"bubble_tail_right":"bubble_tail",x,px.yMax-2*u);
  }
  /// <summary>A colour swatch: the colour fills the hollow inset, the frame (gold when selected) goes round it.</summary>
  public static void Swatch(Rect rect,Color colour,bool selected)
  {
   if(!Repaint)return;var piece=selected?"swatch_frame_selected":"swatch_frame";Fill(Inset(piece,rect),colour);Frame(piece,rect);
  }
  /// <summary>A HUD icon or any fixed sprite with its top-left on the point, at a whole scale.</summary>
  public static void SpriteAt(string piece,Vector2 topLeft,int scale=1,int frame=0)
  {
   if(!Repaint)return;Map();float u=unit;SpriteAtPx(piece,Mathf.Round(ToPxX(topLeft.x)/u)*u,Mathf.Round(ToPxY(topLeft.y)/u)*u,Math.Max(1,scale),frame);
  }
  /// <summary>Size of a piece in logical units at a whole scale.</summary>
  public static Vector2 LogicalSize(string piece,int scale=1){var s=PieceSize(piece);var ui=UiPx;return new Vector2(s.x*ui.x*scale,s.y*ui.y*scale);}

  // ---- full screens ----
  /// <summary>Clears the screen to ScreenClear and draws the title backdrop (640x360 ui px) anchored bottom-centre.</summary>
  public static void TitleBackdrop()
  {
   if(!Repaint)return;Map();ClearScreen();var p=Find("title_backdrop");if(p==null){MissingPieces++;LastMissing="title_backdrop (not in ui-pieces)";return;}float u=unit;
   float x=Mathf.Floor((Screen.width/u-p.w)/2)*u,y=Mathf.Floor(Screen.height/u-p.h)*u;SpriteAtPx("title_backdrop",x,y);Count();frames++;
  }
  /// <summary>The logo (260x60 ui px) centred in the rect, at 2x when the screen is at least 1280 ui px wide.</summary>
  public static void Logo(Rect rect)
  {
   if(!Repaint)return;Map();var px=SnapPx(rect);float u=unit;int k=Screen.width/u>=1280?2:1;
   SpriteAtPx("logo",px.x+Mathf.Floor((px.width/u-260*k)/2)*u,px.y+Mathf.Floor((px.height/u-60*k)/2)*u,k);
  }
  internal static void ClearScreen(){var old=GUI.color;GUI.color=UiTones.ScreenClear;GUI.DrawTexture(FromPx(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);GUI.color=old;CountQuad();}
  /// <summary>The loading screen (six layers of the contract); see LoadingScreen.</summary>
  public static void LoadingScreen(float progress,string text,float time)=>global::BlueMapMigration.Completion.LoadingScreen.Draw(progress,text,time);
 }
}
