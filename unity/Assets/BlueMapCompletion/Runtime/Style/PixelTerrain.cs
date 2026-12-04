using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using BlueMapMigration.Foundation;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// Step 2 of the new look: the ground. Grass, path and water are drawn at 64 pixels per tile from the sheet
 /// terrain.png and laid over the original tiles, which stay in place underneath together with their collision.
 /// Where two kinds meet, the higher one (grass over path over water) grows a ragged edge into the lower one,
 /// so there is no straight seam along the grid. Tiles of other kinds are left exactly as they were.
 /// make_terrain.py holds a mirror of the joining rule; keep both in step.
 /// </summary>
 public static class PixelTerrain
 {
  public const int Tile=64,Period=256,GroundOrder=-19999,DetailOrder=-19998;
  const float Round=26f;const int PageTiles=16;
  static readonly Color32 GrassShade=new Color32(0x25,0x49,0x2e,255),GrassLit=new Color32(0x6c,0x94,0x40,255),EarthDark=new Color32(0x3a,0x2a,0x32,255),EarthDeep=new Color32(0x58,0x42,0x36,255),
   WaterDeep=new Color32(0x16,0x3c,0x50,255),WaterMid=new Color32(0x22,0x58,0x6a,255),WaterClear=new Color32(0x3c,0x7c,0x80,255),WaterPale=new Color32(0x6e,0xa4,0x94,255),WaterFoam=new Color32(0xa8,0xc8,0xb0,255),
   OldShadow=new Color32(0x1b,0x33,0x30,140);
  // The colours of the original grass, and of the soft shadow the original objects throw on it.
  static readonly HashSet<int> OldGrass=new HashSet<int>{Key(82,127,80),Key(98,143,86),Key(110,156,97),Key(129,170,104),Key(145,184,117),Key(124,170,111),Key(119,165,106)};
  static readonly HashSet<int> OldShade=new HashSet<int>{Key(80,117,76),Key(77,114,75),Key(76,118,77)};
  static readonly string[] Kinds={"water","path","grass"};
  static readonly HashSet<string> OnGrass=new HashSet<string>(StringComparer.Ordinal){"tree","bush","rock","dead_tree","well","fence"};
  static int Key(int r,int g,int b)=>r<<16|g<<8|b;
  /// <summary>What was laid down for one map.</summary>
  public sealed class Result
  {
   public GameObject Root;public int Ground,Joined,Details,Pages;
  }
  sealed class Sheet
  {
   public Texture2D Texture;public Color32[] Pixels;public Rect[] Area=new Rect[4];public IReadOnlyList<Sprite> Flowers,Tufts;
   public readonly Dictionary<int,Sprite> Plain=new Dictionary<int,Sprite>();
   // One pixel of kind 0 water, 1 path, 2 grass or 3 edge noise; x and y run from the top left and repeat.
   public Color32 At(int kind,int x,int y){var area=Area[kind];return Pixels[((int)area.yMax-1-(y&(Period-1)))*Texture.width+(int)area.x+(x&(Period-1))];}
  }
  static Sheet sheet;
  static Sheet Load()
  {
   if(sheet!=null)return sheet;
   var art=PixelArtLibrary.Shared;var loaded=new Sheet();string[] ids={"terrain:water","terrain:path","terrain:grass","terrain:edge"};
   for(int i=0;i<ids.Length;i++)
   {
    if(!art.TryFrames(ids[i],out var frames)||frames.Count!=1||frames[0].rect.width!=Period||frames[0].rect.height!=Period)throw new InvalidDataException("Terrain sheet is missing: "+ids[i]);
    if(loaded.Texture!=null&&loaded.Texture!=frames[0].texture)throw new InvalidDataException("Terrain sheets must share one picture.");
    loaded.Texture=frames[0].texture;loaded.Area[i]=frames[0].rect;
   }
   if(!art.TryFrames("terrain:flowers",out loaded.Flowers)||!art.TryFrames("terrain:tufts",out loaded.Tufts)||loaded.Flowers.Count!=8||loaded.Tufts.Count!=8)throw new InvalidDataException("Terrain decals are missing.");
   loaded.Pixels=loaded.Texture.GetPixels32();return sheet=loaded;
  }
  static int Rank(string name)=>name=="water"?0:name=="path"?1:name=="grass"||name=="grass_flowers"||name=="grass_tufts"||OnGrass.Contains(name)?2:-1;
  public static Result Build(Transform parent,FoundationWorldSnapshot snapshot,string[] tileNames,Func<int,int,Sprite> original,Material material)
  {
   var art=Load();var result=new Result{Root=new GameObject("New look: ground")};result.Root.transform.SetParent(parent,false);
   int width=snapshot.Width,height=snapshot.Height;var ranks=new int[width*height];for(int i=0;i<ranks.Length;i++)ranks[i]=-1;
   foreach(var cell in snapshot.TerrainCells)if(cell.X>=0&&cell.Y>=0&&cell.X<width&&cell.Y<height)ranks[cell.Y*width+cell.X]=Rank(tileNames[cell.AtlasX]);
   int grassColumn=Array.IndexOf(tileNames,"grass");
   var joined=new Dictionary<long,Sprite>();var leftovers=new Dictionary<int,Sprite>();var pages=new List<Texture2D>();Color32[] page=null;int slot=0;
   void Flush(){if(page==null)return;pages[pages.Count-1].SetPixels32(page);pages[pages.Count-1].Apply(false,true);page=null;}
   foreach(var cell in snapshot.TerrainCells)
   {
    if(cell.X<0||cell.Y<0||cell.X>=width||cell.Y>=height)continue;
    int rank=ranks[cell.Y*width+cell.X];if(rank<0)continue;
    Vector2 at=FoundationCoordinates.TileCenter(cell.X,cell.Y);
    // The eight neighbours that stand higher: two bits each, 0 for none, otherwise the neighbour's rank.
    int ring=0,bit=0;
    if(rank<2)for(int oy=-1;oy<=1;oy++)for(int ox=-1;ox<=1;ox++)
    {
     if(ox==0&&oy==0)continue;int x=cell.X+ox,y=cell.Y+oy;
     int other=x<0||y<0||x>=width||y>=height?-1:ranks[y*width+x];if(other>rank)ring|=other<<bit;bit+=2;
    }
    Sprite ground;
    if(ring==0)
    {
     int plain=rank<<4|(cell.Y&3)<<2|(cell.X&3);
     if(!art.Plain.TryGetValue(plain,out ground))
     {
      var area=art.Area[rank];
      ground=Sprite.Create(art.Texture,new Rect(area.x+(cell.X&3)*Tile,area.yMax-((cell.Y&3)+1)*Tile,Tile,Tile),new Vector2(.5f,.5f),Tile,0,SpriteMeshType.FullRect);
      ground.name="terrain:"+Kinds[rank]+":"+(cell.X&3)+":"+(cell.Y&3);art.Plain.Add(plain,ground);
     }
    }
    else
    {
     long key=(long)ring<<8|(long)(uint)(rank<<4|(cell.Y&3)<<2|(cell.X&3));
     if(!joined.TryGetValue(key,out ground))
     {
      if(page==null||slot==PageTiles*PageTiles)
      {
       Flush();var texture=new Texture2D(PageTiles*Tile,PageTiles*Tile,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="New look: joined ground "+pages.Count};
       pages.Add(texture);page=new Color32[PageTiles*Tile*PageTiles*Tile];slot=0;
      }
      int column=slot%PageTiles,row=slot/PageTiles;slot++;
      Compose(art,rank,ring,cell.X,cell.Y,page,column*Tile,row*Tile);
      ground=Sprite.Create(pages[pages.Count-1],new Rect(column*Tile,row*Tile,Tile,Tile),new Vector2(.5f,.5f),Tile,0,SpriteMeshType.FullRect);
      ground.name="terrain:joined:"+Kinds[rank];joined.Add(key,ground);
     }
     result.Joined++;
    }
    Node(result.Root.transform,ground,at,GroundOrder,material);result.Ground++;
    string name=tileNames[cell.AtlasX];
    if(name=="grass_flowers"||name=="grass_tufts"){Node(result.Root.transform,(name=="grass_flowers"?art.Flowers:art.Tufts)[cell.AtlasY&7],at,DetailOrder,material);result.Details++;}
    else if(OnGrass.Contains(name)&&grassColumn>=0)
    {
     int id=cell.AtlasX<<8|cell.AtlasY;
     if(!leftovers.TryGetValue(id,out var object_)){object_=Leftover(original(cell.AtlasX,cell.AtlasY),original(grassColumn,cell.AtlasY));leftovers.Add(id,object_);}
     Node(result.Root.transform,object_,at,DetailOrder,material);result.Details++;
    }
   }
   Flush();result.Pages=pages.Count;
   var owner=result.Root.AddComponent<Owned>();owner.Textures.AddRange(pages);foreach(var sprite in leftovers.Values){owner.Textures.Add(sprite.texture);owner.Sprites.Add(sprite);}owner.Sprites.AddRange(joined.Values);
   return result;
  }
  static void Node(Transform parent,Sprite sprite,Vector2 at,int order,Material material)
  {
   var node=new GameObject("New look ground");node.transform.SetParent(parent,false);node.transform.localPosition=at;
   var renderer=node.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sharedMaterial=material;renderer.sortingOrder=order;
  }
  /// <summary>An original object tile with its old grass taken out, so the object stands on the new grass.</summary>
  static Sprite Leftover(Sprite tile,Sprite grass)
  {
   Rect a=tile.textureRect,b=grass.textureRect;int w=(int)a.width,h=(int)a.height;
   Color32[] source=Block(tile.texture,a),under=Block(grass.texture,b);var pixels=new Color32[w*h];
   for(int i=0;i<pixels.Length;i++)
   {
    Color32 c=source[i],g=under[i];int key=Key(c.r,c.g,c.b);
    pixels[i]=c.a==0||(c.r==g.r&&c.g==g.g&&c.b==g.b)||OldGrass.Contains(key)?new Color32(0,0,0,0):OldShade.Contains(key)?OldShadow:c;
   }
   var texture=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="New look: object on grass"};
   texture.SetPixels32(pixels);texture.Apply(false,true);
   return Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),tile.pixelsPerUnit,0,SpriteMeshType.FullRect);
  }
  static Color32[] Block(Texture2D texture,Rect area)
  {
   var colours=texture.GetPixels((int)area.x,(int)area.y,(int)area.width,(int)area.height);var block=new Color32[colours.Length];
   for(int i=0;i<block.Length;i++)block[i]=colours[i];return block;
  }
  /// <summary>Draws one tile where a higher kind of ground grows into this one. Rows in the page run upward.</summary>
  static void Compose(Sheet art,int rank,int ring,int cellX,int cellY,Color32[] page,int left,int bottom)
  {
   int stride=PageTiles*Tile;
   for(int py=0;py<Tile;py++)for(int px=0;px<Tile;px++)
   {
    int gx=cellX*Tile+px,gy=cellY*Tile+py;
    float best=1e9f,side=1e9f,level=1e9f;int other=-1;bool lit=false;int bit=0;
    for(int oy=-1;oy<=1;oy++)for(int ox=-1;ox<=1;ox++)
    {
     if(ox==0&&oy==0)continue;int neighbour=ring>>bit&3;bit+=2;if(neighbour==0)continue;
     float dx=ox<0?px+1:ox>0?Tile-px:0,dy=oy<0?py+1:oy>0?Tile-py:0,d=Mathf.Sqrt(dx*dx+dy*dy);
     if(oy==0)side=Mathf.Min(side,d);if(ox==0)level=Mathf.Min(level,d);
     if(d<best||(d==best&&neighbour>other)){best=d;other=neighbour;lit=ox<0||oy<0;}
    }
    // Two sides meet: round the corner off.
    if(side<Round&&level<Round)best=Mathf.Min(best,Round-Mathf.Sqrt((Round-side)*(Round-side)+(Round-level)*(Round-level)));
    float n=art.At(3,gx,gy).r/255f;Color32 colour=art.At(rank,gx,gy);
    if(other>=0)
    {
     float reach=rank==1?4+10*n:3+7*n;
     if(best<reach){colour=art.At(other,gx,gy);if(best>=reach-1.2f&&other==2)colour=lit?GrassShade:GrassLit;}
     else if(rank==1){if(best<reach+(lit?3f:1.2f))colour=best<reach+1.2f?EarthDark:EarthDeep;}
     else if(best<reach+2.4f)colour=n>.45f?EarthDark:EarthDeep;
     else if(best<reach+4.4f)colour=n>.7f?WaterFoam:WaterPale;
     else if(best<reach+8+6*n)colour=WaterClear;
     else if(best<reach+14+10*n&&colour.r==WaterDeep.r&&colour.g==WaterDeep.g&&colour.b==WaterDeep.b)colour=WaterMid;
    }
    colour.a=255;page[(bottom+Tile-1-py)*stride+left+px]=colour;
   }
  }
  /// <summary>Frees the pictures made for one map when that map is put away.</summary>
  sealed class Owned:MonoBehaviour
  {
   public readonly List<Texture2D> Textures=new List<Texture2D>();public readonly List<Sprite> Sprites=new List<Sprite>();
   void OnDestroy(){foreach(var sprite in Sprites)if(sprite!=null)Destroy(sprite);foreach(var texture in Textures)if(texture!=null)Destroy(texture);}
  }
 }
}
