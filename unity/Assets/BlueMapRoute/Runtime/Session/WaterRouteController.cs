using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Farm;
using BlueMapMigration.Foundation;
using BlueMapMigration.Home;
using UnityEngine;
namespace BlueMapMigration.Route
{
 /// <summary>
 /// Moving water: glints on the lake, flow marks and ripples on every kind of water, steam above the hot spring
 /// and the geyser that erupts every twelve seconds. Follows scripts/entities/meer_water.gd and water_scenery.gd.
 /// It is decoration only and changes nothing in the game itself.
 /// </summary>
 public sealed partial class RouteWorldController
 {
  public const int GlintTilesX=11,GlintTilesY=7;public const float GeyserPeriod=12,GeyserBurst=3,GeyserHeight=82;
  static readonly Color GlintColour=new Color(1,1,1,.85f);
  bool? waterEffectsEnabled;
  /// <summary>Automated proofs of earlier phases compare plain pictures; they keep moving water off unless they ask for it.</summary>
  public bool WaterEffectsEnabled{get=>(waterEffectsEnabled??!Automated)&&GameSettings.MovingWater;set{waterEffectsEnabled=value;if(waterRoot!=null)waterRoot.SetActive(value);}}
  public int WaterGlints {get;private set;} public int WaterFlowMarks {get;private set;} public int WaterSteamPuffs {get;private set;} public bool GeyserErupting {get;private set;}
  public bool WaterSparkles=>waterSparkles;public int WaterFeatureCount=>waterFeatures.Count;public double WaterTime=>waterTime;
  GameObject waterRoot;Sprite waterPixel;readonly List<SpriteRenderer> waterPool=new List<SpriteRenderer>();int waterUsed;FoundationWorldSnapshot waterBuiltFor;
  IReadOnlyList<WaterFeature> waterFeatures=Array.Empty<WaterFeature>();readonly HashSet<HomeCell> waterCells=new HashSet<HomeCell>();bool waterSparkles;double waterTime;
  void ClearWater(){if(waterRoot!=null)UnityEngine.Object.Destroy(waterRoot);waterRoot=null;waterPool.Clear();waterUsed=0;waterBuiltFor=null;waterFeatures=Array.Empty<WaterFeature>();waterCells.Clear();WaterGlints=WaterFlowMarks=WaterSteamPuffs=0;GeyserErupting=false;}
  void BuildWater()
  {
   ClearWater();waterBuiltFor=Session.Current;string map=Session.Current.MapId;
   waterFeatures=WaterModel.MapIds.Contains(map,StringComparer.Ordinal)?WaterModel.Describe(map):Array.Empty<WaterFeature>();
   foreach(var feature in waterFeatures)foreach(var cell in feature.Cells)waterCells.Add(cell);
   // Glints belong to maps that carry the lake's own sparkle object.
   waterSparkles=Session.Current.Root.Require("scene").Items.Any(node=>node.TryGet("script",out var script)&&script.Kind=="string"&&System.IO.Path.GetFileNameWithoutExtension(script.AsString())=="meer_water");
   if(waterFeatures.Count==0)return;
   waterRoot=new GameObject("Moving water");waterRoot.transform.SetParent(World.transform,false);waterRoot.SetActive(WaterEffectsEnabled);
   if(waterPixel==null){var texture=new Texture2D(1,1,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,hideFlags=HideFlags.HideAndDontSave};texture.SetPixel(0,0,Color.white);texture.Apply(false,true);waterPixel=Sprite.Create(texture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);waterPixel.hideFlags=HideFlags.HideAndDontSave;}
  }
  /// <summary>
  /// One coloured rectangle in original pixels (top-left origin), drawn from a small pool. In the new look it lies on whole pixels of
  /// the 32 grid in the nearest colour of the palette and never fades: a faint mark (less than half opaque) is a checkerboard of
  /// opaque pixels that keeps its place in the world, as the faint lines of PixelLines are; only a mark that has all but faded goes out.
  /// </summary>
  void WaterRect(float x,float y,float width,float height,Color colour,int order)
  {
   if(colour.a<=WaterGoneAlpha)return;
   int left=Mathf.RoundToInt(x),top=Mathf.RoundToInt(y),w=Mathf.Max(1,Mathf.RoundToInt(width)),h=Mathf.Max(1,Mathf.RoundToInt(height));
   // A faint mark wider or taller than one checker piece (62 px) is laid as several pieces, each with its own world phase, so it
   // stays a checkerboard instead of turning solid. None is that big today (steam at most about 19 px, ripples about 14 px).
   const int piece=WaterCheckerSize-2;
   if(colour.a<.5f&&(w>piece||h>piece)){for(int py=0;py<h;py+=piece)for(int px=0;px<w;px+=piece)WaterRect(left+px,top+py,Mathf.Min(piece,w-px),Mathf.Min(piece,h-py),colour,order);return;}
   bool faint=colour.a<.5f;
   SpriteRenderer renderer;
   if(waterUsed<waterPool.Count)renderer=waterPool[waterUsed];
   else{var node=new GameObject("water mark");node.transform.SetParent(waterRoot.transform,false);renderer=node.AddComponent<SpriteRenderer>();waterPool.Add(renderer);}
   waterUsed++;renderer.enabled=true;renderer.color=PixelLines.Snap(colour);renderer.sortingOrder=order;
   var centre=FoundationCoordinates.ToUnity(new Vector2(left+w/2f,top+h/2f));renderer.transform.position=new Vector3(centre.x,centre.y,0);
   if(faint){renderer.sprite=WaterChecker(w,h,(left+top+h-1)&1);renderer.transform.localScale=Vector3.one;}
   else{renderer.sprite=waterPixel;renderer.transform.localScale=new Vector3(w/32f,h/32f,1);}
  }
  /// <summary>Below this a fading mark has gone out (the steam at the top of its rise); above it, it is drawn opaque or as a checkerboard.</summary>
  public const float WaterGoneAlpha=.04f;const int WaterCheckerSize=64;
  Texture2D waterCheckerTexture;readonly Dictionary<int,Sprite> waterCheckers=new Dictionary<int,Sprite>();
  /// <summary>A white checkerboard of w by h pixels (32 a tile); phase 0 has its bottom-left pixel set.</summary>
  Sprite WaterChecker(int w,int h,int phase)
  {
   int key=(w<<8|h)<<1|phase;if(waterCheckers.TryGetValue(key,out var sprite)&&sprite!=null)return sprite;
   if(waterCheckerTexture==null)
   {
    waterCheckerTexture=new Texture2D(WaterCheckerSize,WaterCheckerSize,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
    var pixels=new Color32[WaterCheckerSize*WaterCheckerSize];for(int py=0;py<WaterCheckerSize;py++)for(int px=0;px<WaterCheckerSize;px++)pixels[py*WaterCheckerSize+px]=((px+py)&1)==0?new Color32(255,255,255,255):new Color32(0,0,0,0);
    waterCheckerTexture.SetPixels32(pixels);waterCheckerTexture.Apply(false,true);
   }
   sprite=Sprite.Create(waterCheckerTexture,new Rect(phase,0,w,h),new Vector2(.5f,.5f),32,0,SpriteMeshType.FullRect);sprite.name="water:checker";sprite.hideFlags=HideFlags.HideAndDontSave;waterCheckers[key]=sprite;return sprite;
  }
  /// <summary>One opaque mark of the moving waterfall foam: a rectangle in original pixels from the waterfall node (top-left origin).</summary>
  public struct FoamMark{public RectInt Rect;public Color32 Colour;}
  static Color FoamHex(int rgb)=>new Color((rgb>>16&255)/255f,(rgb>>8&255)/255f,(rgb&255)/255f);
  /// <summary>
  /// The moving foam over the still waterfall of the new look, as scripts/core/water_art.gd fall() moves it: 9 streaks of 2x7 falling
  /// down the water column, 7 foam clumps of 5x3 bobbing at its foot and the half ring of ripple (2 px thick) that breathes under it.
  /// Every mark lies on whole pixels in an opaque colour of the palette. Fills into (cleared first) and returns how many marks it holds.
  /// Used by RouteSourcePresentation.WaterfallFoam; the still itself (loose:node-98a87...) holds the rocks and the water column.
  /// </summary>
  public static int WaterfallFoam(double clock,List<FoamMark> into)
  {
   into.Clear();float time=(float)clock;
   Color32 streak=PixelLines.Snap(FoamHex(0xd9eddf)),clump=PixelLines.Snap(FoamHex(0xd9ede2)),ring=PixelLines.Snap(FoamHex(0xb4ded8));
   for(int i=0;i<9;i++){int y=Mathf.FloorToInt(-41+Mathf.Repeat(time*58+i*8,62));into.Add(new FoamMark{Rect=new RectInt(-8+(i%3)*7,y,2,7),Colour=streak});}
   for(int i=0;i<7;i++)into.Add(new FoamMark{Rect=new RectInt(-20+i*7,22+Mathf.RoundToInt(Mathf.Sin(time*4+i)*2),5,3),Colour=clump});
   // The lower half ring around (0,23), radius 22 +- 2, 2 px thick: per pixel column the run of pixels between the inner and outer edge.
   float radius=22+Mathf.Sin(time*2)*2,inner=radius-1,outer=radius+1;int reach=Mathf.CeilToInt(outer);
   for(int x=-reach;x<reach;x++)
   {
    float cx=x+.5f;if(Mathf.Abs(cx)>=outer)continue;
    int from=Mathf.FloorToInt(Mathf.Sqrt(Mathf.Max(0,inner*inner-cx*cx))),to=Mathf.CeilToInt(Mathf.Sqrt(outer*outer-cx*cx));
    if(to>from)into.Add(new FoamMark{Rect=new RectInt(x,23+from,1,to-from),Colour=ring});
   }
   return into.Count;
  }
  static Color WaterColour(FoundationValue spec)
  {
   if(spec!=null&&spec.TryGet("color",out var value))
   {
    if(value.Kind=="array"&&value.Items.Count>=3)return new Color((float)value.Items[0].AsDouble(),(float)value.Items[1].AsDouble(),(float)value.Items[2].AsDouble(),1);
    if(value.Kind=="string"&&ColorUtility.TryParseHtmlString("#"+value.AsString().TrimStart('#'),out var parsed))return parsed;
   }
   return new Color(.62f,.84f,.88f,1);
  }
  static float WaterFlow(FoundationValue spec)=>spec!=null&&spec.TryGet("flow",out var value)&&(value.Kind=="float"||value.Kind=="int")?(float)value.AsDouble():0;
  /// <summary>Whether a lake tile glints at this moment: each tile has its own rhythm and lights up briefly once a round.</summary>
  public static bool GlintsAt(int x,int y,double time,out Vector2 offset)
  {
   int h=unchecked((x*73856093)^(y*19349663));float phase=(h&1023)/1023f*Mathf.PI*2;offset=new Vector2(((h>>10)&15)+6,((h>>14)&15)+6);
   return Math.Sin(time*1.1+phase)>.96;
  }
  public static float GeyserHeightAt(double time){double pulse=time%GeyserPeriod;return pulse<GeyserBurst?(float)(Math.Sin(pulse/GeyserBurst*Math.PI)*GeyserHeight):0;}
  /// <summary>Loading stage: prepares the moving water of the current map now instead of on the first frame after arrival (same build as TickWater).</summary>
  public System.Collections.IEnumerator BuildWaterStage(){if(Session?.Current!=null&&!ReferenceEquals(waterBuiltFor,Session.Current))BuildWater();yield break;}
  void TickWater(double delta)
  {
   if(Session?.Current==null)return;if(!ReferenceEquals(waterBuiltFor,Session.Current))BuildWater();
   waterTime+=delta;if(waterRoot==null)return;waterUsed=0;int glints=0,marks=0,puffs=0;bool erupting=false;
   if(WaterEffectsEnabled)
   {
    var player=World.Position;float time=(float)waterTime;var view=new Rect(player.x-700,player.y-460,1400,920);
    if(waterSparkles)
    {
     int cx=Mathf.FloorToInt(player.x/32),cy=Mathf.FloorToInt(player.y/32);
     for(int dy=-GlintTilesY;dy<=GlintTilesY;dy++)for(int dx=-GlintTilesX;dx<=GlintTilesX;dx++)
     {
      int x=cx+dx,y=cy+dy;if(!waterCells.Contains(new HomeCell(x,y))||!GlintsAt(x,y,waterTime,out var offset))continue;
      float px=x*32+offset.x,py=y*32+offset.y;WaterRect(px,py,4,2,GlintColour,4);WaterRect(px+1,py-2,2,6,new Color(1,1,1,.51f),4);glints++;
     }
    }
    foreach(var feature in waterFeatures)
    {
     var spec=WaterModel.Types.TryGet(feature.Kind,out var found)?found:null;var colour=WaterColour(spec);colour.a=.4f;float flow=WaterFlow(spec);
     if(feature.Kind=="hot_spring"||feature.Kind=="geyser")
     {
      var centre=feature.Center;
      if(view.Contains(centre))
      {
       for(int i=0;i<6;i++)
       {float rise=(time*10+i*9)%48,size=(5+rise*.09f)*2;WaterRect(centre.x+Mathf.Sin(time+i)*12-size/2,centre.y-rise-size/2,size,size,new Color(.8f,.89f,.84f,.23f*(1-rise/65)),20000);puffs++;}
       if(feature.Kind=="geyser")
       {
        float height=GeyserHeightAt(waterTime);
        if(height>0)
        {
         erupting=true;WaterRect(centre.x-5,centre.y-height,10,height+5,new Color(.68f,.85f,.83f),20000);WaterRect(centre.x-2,centre.y-height,4,height,new Color(.86f,.93f,.88f),20000);
         for(int i=0;i<5;i++)WaterRect(centre.x+Mathf.Sin(time*6+i)*14,centre.y-height+(time*25+i*7)%24,3,4,new Color(.86f,.93f,.88f),20000);
        }
       }
      }
     }
     foreach(var cell in feature.Cells)
     {
      if(((cell.X*3+cell.Y*7)%9+9)%9!=0)continue;float ax=cell.X*32,ay=cell.Y*32;if(!view.Contains(new Vector2(ax,ay)))continue;
      if(flow>.3f){float offset=(time*flow*12+cell.X*3)%24;WaterRect(ax+12,ay+offset,1,6,colour,4);WaterRect(ax+10,ay+offset+3,2,1,colour,4);}
      else{float radius=5+Mathf.Sin(time+cell.X)*2;WaterRect(ax+16-radius,ay+18+radius*.6f,radius*2,1,colour,4);}
      marks++;
     }
    }
   }
   for(int i=waterUsed;i<waterPool.Count;i++)waterPool[i].enabled=false;
   WaterGlints=glints;WaterFlowMarks=marks;WaterSteamPuffs=puffs;GeyserErupting=erupting;
  }
 }
}
