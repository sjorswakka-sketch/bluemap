using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using BlueMapMigration.Foundation;
using LoadingRun = BlueMapMigration.Route.LoadingRun;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The tiles of the new look. Step 2 is the ground, stored at 1x like every sheet since 0.75: 32 texture pixels per tile, one per drawn
 /// pixel, so on screen it lies on the 32 grid of style 2 like everything else (until 0.74 the sheets were stored at 64 per tile and
 /// drawn in blocks of 2x2; the joined ground is the same pixel for pixel, see Compose): grass, path and water from the sheet terrain.png and, for the coast, sea, shallows, beach, dune and cliff from the sheet coast. Where two kinds
 /// meet, the higher one (rock over cave floor over sandstone over cliff over snow over grass over desert over dune over path over beach over mud over ice over bog over water
 /// over shallows over sea) grows
 /// a ragged edge into the lower one, so there is no straight seam along the grid. Step 3 is the objects that are part of the map:
 /// trees, bushes, rocks, fence, well, crates, bridge, houses, the temple wall and, in the forest, the ruin wall,
 /// its stairs and the cave mouth, from the sheet objects.png.
 /// Everything is laid over the original tiles, which stay in place underneath together with their collision.
 /// Tiles of other kinds are left exactly as they were.
 /// make_terrain.py holds a mirror of the joining rule and village_new.py one of the whole map; keep them in step.
 /// </summary>
 public static class PixelTerrain
 {
  public const int Tile=32,Period=128,GroundOrder=-19999,DetailOrder=-19998;
  // The ragged edges are measured in half drawn pixels (the texture pixels of the 2x sheets of 0.74), so their reach and the rounding
  // of the corners keep the numbers they were tuned with and the ground joins exactly as before.
  const int Fine=2;
  const float Round=26f;const int PageTiles=16;
  // Style 2: the edges use the ladders of grass, dirt and water (stijlproef8); WaterDeep is the base tone of the water picture.
  // The coast (0.65): the beach shade, the surf and the cliff rim come from the style-2 ladders of sand, sea and cliff.
  // The cave (0.66): the rock rim and the shade on the cave floor come from the style-2 ladders of rock and floor.
  // The snow (0.67): the snow rim, the shade on lower ground and the bank of the ice come from the style-2 ladders of snow and ice.
  // The desert (0.68): the sandstone rim and its drop shade and the shade on the desert sand come from the style-2 ladders of sandstone and sand.
  // The marsh (0.69): the bank and the duckweed of the bog and the shade on the mud come from the style-2 ladders of bog and mud.
  static readonly Color32 GrassShade=new Color32(0x37,0x5a,0x3c,255),GrassLit=new Color32(0x6c,0x94,0x52,255),EarthDark=new Color32(0x4a,0x38,0x30,255),EarthDeep=new Color32(0x6a,0x50,0x40,255),
   WaterDeep=new Color32(0x1c,0x3f,0x66,255),WaterMid=new Color32(0x28,0x5f,0x8c,255),WaterClear=new Color32(0x3d,0x86,0xb0,255),WaterPale=new Color32(0x79,0xbf,0xd8,255),WaterFoam=new Color32(0xd8,0xf0,0xf4,255),
   RockDark=new Color32(0x1c,0x18,0x22,255),RockDeep=new Color32(0x2a,0x25,0x30,255),RockMid=new Color32(0x94,0x92,0x9c,255),RockLit=new Color32(0xa4,0x9a,0x82,255),SandShade=new Color32(0xa0,0x84,0x62,255),Surf=new Color32(0xd8,0xf0,0xf4,255),
   CliffDark=new Color32(0x2c,0x28,0x34,255),CliffLit=new Color32(0xb2,0xa6,0x8c,255),
   SnowShade=new Color32(0xc6,0xd5,0xea,255),SnowEdge=new Color32(0xfb,0xfc,0xf8,255),IceShade=new Color32(0x5f,0x98,0xc8,255),IceDeep=new Color32(0x3e,0x6c,0xa6,255),SandstoneDark=new Color32(0x6a,0x46,0x28,255),SandstoneLit=new Color32(0xdc,0xb0,0x78,255),SandstoneDeep=new Color32(0x7c,0x5a,0x36,255),SandstoneMid=new Color32(0xb0,0x88,0x50,255),DesertShade=new Color32(0xb0,0x88,0x50,255),DesertShadeMid=new Color32(0xd4,0xac,0x66,255),BogBank=new Color32(0x2c,0x20,0x16,255),BogBankDeep=new Color32(0x3e,0x2f,0x1f,255),MudShade=new Color32(0x3e,0x2f,0x1f,255),SandLit=new Color32(0xae,0x94,0x68,255),EarthMid=new Color32(0x8c,0x70,0x58,255),BogLeaf=new Color32(0x7a,0x9c,0x48,255),BogMoss=new Color32(0x58,0x7a,0x3a,255);
  // The kinds of ground from low to high; a kind grows into every lower kind beside it. Noise is the picture that makes the edges ragged.
  // Sixteen kinds: the ring of neighbours holds four bits for each, so this is the most there can be.
  const int Sea=0,Shore=1,Water=2,Bog=3,Ice=4,Mud=5,Sand=6,Path=7,Dune=8,Desert=9,Grass=10,Snow=11,Cliff=12,Sandstone=13,Cave=14,Rock=15,Noise=16;
  static readonly string[] Kinds={"sea","shore","water","bog","ice","mud","sand","path","dune","desert","grass","snow","cliff","sandstone","cave","rock"};
  // Marsh grass, and what stands in it.
  static readonly HashSet<string> OnMarsh=new HashSet<string>(StringComparer.Ordinal){"marsh_grass","marsh_tufts","reed","willow"};
  // Desert sand, and what stands in it.
  static readonly HashSet<string> OnDesert=new HashSet<string>(StringComparer.Ordinal){"dune_sand","dune_tufts","cactus"};
  // Snow, and what stands in it.
  static readonly HashSet<string> OnSnow=new HashSet<string>(StringComparer.Ordinal){"snow","snow_tufts","snow_bush","pine"};
  // Things that stand on the cave floor.
  static readonly HashSet<string> OnCave=new HashSet<string>(StringComparer.Ordinal){"cave_floor","cave_crystal","stalagmite"};
  // Objects that stand on grass: the new grass lies under them and the object is drawn anew on top.
  static readonly HashSet<string> OnGrass=new HashSet<string>(StringComparer.Ordinal){"tree","bush","rock","dead_tree","well","fence","crate"};
  /// <summary>What was laid down for one map.</summary>
  public sealed class Result
  {
   /// <summary>Ground: tiles that cover a cell. Joined: ground tiles drawn where two kinds meet. Details: flat things on the ground. Standing: things sorted by their foot, like figures.</summary>
   public GameObject Root;public int Ground,Joined,Details,Standing,Pages;
   /// <summary>True when the joined tiles came from the page cache (this map was laid before with exactly these cells).</summary>
   public bool Cached;
   internal Entry Entry;internal SpritePool Pool;internal readonly List<SpriteRenderer> Nodes=new List<SpriteRenderer>();
  }
  sealed class Sheet
  {
   public Texture2D[] Textures=new Texture2D[Noise+1];public Color32[][] Pixels=new Color32[Noise+1][];public Rect[] Area=new Rect[Noise+1];
   public IReadOnlyList<Sprite> Flowers,Tufts,Tree,DeadTree,Bush,Rock,Fence,Well,Crate,Bridge,Roof,Wall,Window,Door,StoneWall,RuinWall,RuinStairs,CaveMouth,Boardwalk,CaveCrystal,Stalagmite,SnowTufts,SnowBush,SnowRock,Pine,DuneTufts,Cactus,MarshTufts,Reed,Willow,VaultFloor,VaultWall,VaultFace,VaultCrack,VaultPillar,TempleFloor,TempleTop,TempleFace,TempleRune,TempleCarpet,TempleStairs,TempleDoor,ArenaSand,ArenaWood,ArenaTop,ArenaFace,ArenaBench,ArenaGate,ArenaArch,ArenaCounter,DeepFloor,DeepTop,DeepFace,DeepPad,DeepCrystal,TidalFloor,TidalTop,TidalFace,TidalQuay,TidalWash,IndoorParquet,IndoorTop,IndoorFace,IndoorShelf,IndoorRug,IndoorMat,IndoorBed,IndoorCounter,LakePost,LakeLily,PeakFace,PeakStairs;
   public readonly Dictionary<int,Sprite> Plain=new Dictionary<int,Sprite>();
   /// <summary>The grass of a map that has its own (marsh, oasis, coast); index 0 is the ordinary grass. A grass whose sheet is missing stays the ordinary one.</summary>
   public readonly GrassSkin[] Grasses=new GrassSkin[GrassSkinIds.Length];
   // One pixel of a kind of ground or of the edge noise; x and y run from the top left and repeat.
   public Color32 At(int kind,int x,int y)=>Pixels[kind][(Period-1-(y&(Period-1)))*Period+(x&(Period-1))];
   /// <summary>The same, with the grass of this map in place of the ordinary grass.</summary>
   public Color32 At(int kind,int x,int y,GrassSkin grass)=>kind==Grass&&grass!=null?grass.Pixels[(Period-1-(y&(Period-1)))*Period+(x&(Period-1))]:At(kind,x,y);
  }
  /// <summary>The grass picture of one kind of map, with the shade and the light of its own rim.</summary>
  sealed class GrassSkin
  {
   public string Id;public int Index;public Texture2D Texture;public Rect Area;public Color32[] Pixels;public Color32 Shade,Lit;
   /// <summary>True when Texture was blown up from a 1x sheet here (and is dropped with the sheet).</summary>
   public bool BlownUp;
  }
  static Sheet sheet;static PixelArtLibrary sheetLibrary;
  static IReadOnlyList<Sprite> Frames(string id,int count,int width,int height)
  {
   if(!PixelArtLibrary.Shared.TryFrames(id,out var frames)||frames.Count!=count||frames[0].rect.width!=width||frames[0].rect.height!=height)throw new InvalidDataException("Sheet of the new look is missing or has another size: "+id);
   return frames;
  }
  static Sheet Load()
  {
   var library=PixelArtLibrary.Shared;
   if(sheet!=null&&ReferenceEquals(sheetLibrary,library))return sheet;
   // A library loaded anew (after a failed load) has new pictures: what was cut from the old one goes.
   if(sheet!=null){Clear();foreach(var plain in sheet.Plain.Values)Drop(plain);foreach(var skin in sheet.Grasses)if(skin!=null&&skin.BlownUp)Drop(skin.Texture);sheet=null;}
   var loaded=new Sheet();var whole=new Dictionary<Texture2D,Color32[]>();
   for(int i=0;i<=Noise;i++)
   {
    var frame=Frames(i==Noise?"terrain:edge":"terrain:"+Kinds[i],1,Period,Period)[0];
    loaded.Textures[i]=frame.texture;loaded.Area[i]=frame.rect;
    if(!whole.TryGetValue(frame.texture,out var all)){all=frame.texture.GetPixels32();whole.Add(frame.texture,all);}
    // Each kind keeps its own square of pixels, rows running upward as in the picture.
    var own=new Color32[Period*Period];int left=(int)frame.rect.x,bottom=(int)frame.rect.y,stride=frame.texture.width;
    for(int y=0;y<Period;y++)Array.Copy(all,(bottom+y)*stride+left,own,y*Period,Period);
    loaded.Pixels[i]=own;
   }
   for(int i=1;i<GrassSkinIds.Length;i++)loaded.Grasses[i]=LoadGrass(i,whole);
   loaded.Flowers=Frames("terrain:flowers",8,Tile,Tile);loaded.Tufts=Frames("terrain:tufts",8,Tile,Tile);
   loaded.Tree=Frames("objects:tree",4,Tile*3/2,Tile*2);loaded.DeadTree=Frames("objects:dead_tree",2,Tile,Tile*3/2);loaded.Bush=Frames("objects:bush",4,Tile,Tile);loaded.Rock=Frames("objects:rock",4,Tile,Tile);
   loaded.Fence=Frames("objects:fence",1,Tile,Tile);loaded.Well=Frames("objects:well",1,Tile,Tile);loaded.Crate=Frames("objects:crate",2,Tile,Tile);loaded.Bridge=Frames("objects:bridge",2,Tile,Tile);
   loaded.Roof=Frames("objects:roof",9,Tile,Tile);loaded.Wall=Frames("objects:wall",9,Tile,Tile);loaded.Window=Frames("objects:window",1,Tile,Tile);loaded.Door=Frames("objects:door",1,Tile,Tile);
   loaded.StoneWall=Frames("objects:stonewall",2,Tile,Tile);
   loaded.RuinWall=Frames("objects:ruinwall",4,Tile,Tile);loaded.RuinStairs=Frames("objects:ruinstairs",1,Tile,Tile);loaded.CaveMouth=Frames("objects:cavemouth",1,Tile,Tile);
   loaded.Boardwalk=Frames("objects:boardwalk",2,Tile,Tile);
   loaded.CaveCrystal=Frames("objects:cavecrystal",2,Tile,Tile);loaded.Stalagmite=Frames("objects:stalagmite",2,Tile,Tile);
   loaded.SnowTufts=Frames("terrain:snowtufts",8,Tile,Tile);loaded.SnowBush=Frames("objects:snowbush",4,Tile,Tile);loaded.SnowRock=Frames("objects:snowrock",4,Tile,Tile);loaded.Pine=Frames("objects:pine",4,Tile*3/2,Tile*2);
   loaded.DuneTufts=Frames("terrain:dunetufts",8,Tile,Tile);loaded.Cactus=Frames("objects:cactus",2,Tile,Tile*3/2);
   loaded.MarshTufts=Frames("terrain:marshtufts",8,Tile,Tile);loaded.Reed=Frames("objects:reed",4,Tile,Tile*3/2);loaded.Willow=Frames("objects:willow",4,Tile*3/2,Tile*2);
   // The vault and the ruins: sixteen flagstone tiles in each of four states of shade (none, wall above, wall to the left, both).
   var vaultFloor=new List<Sprite>();for(int state=0;state<4;state++)vaultFloor.AddRange(Frames("objects:vaultfloor"+state,16,Tile,Tile));loaded.VaultFloor=vaultFloor;
   loaded.VaultWall=Frames("objects:vaultwall",16,Tile,Tile);loaded.VaultFace=Frames("objects:vaultface",4,Tile,Tile);loaded.VaultCrack=Frames("objects:vaultcrack",4,Tile,Tile);loaded.VaultPillar=Frames("objects:vaultpillar",2,Tile,Tile*3/2);
   // The temple hall: a chequered floor in the same four states of shade, the wall, the runner (three columns by three rows), runes, stairs and door.
   var templeFloor=new List<Sprite>();for(int state=0;state<4;state++)templeFloor.AddRange(Frames("objects:templefloor"+state,16,Tile,Tile));loaded.TempleFloor=templeFloor;
   loaded.TempleTop=Frames("objects:templetop",16,Tile,Tile);loaded.TempleFace=Frames("objects:templeface",4,Tile,Tile);loaded.TempleRune=Frames("objects:templerune",4,Tile,Tile);
   loaded.TempleCarpet=Frames("objects:templecarpet",9,Tile,Tile);loaded.TempleStairs=Frames("objects:templestairs",1,Tile,Tile);loaded.TempleDoor=Frames("objects:templedoor",1,Tile,Tile);
   // The arena and its hall: sand and planks in the four states of shade, the wall, the benches, gate, arch and counter (left end, middle, right end).
   var arenaSand=new List<Sprite>();var arenaWood=new List<Sprite>();
   for(int state=0;state<4;state++){arenaSand.AddRange(Frames("objects:arenasand"+state,16,Tile,Tile));arenaWood.AddRange(Frames("objects:arenawood"+state,16,Tile,Tile));}
   loaded.ArenaSand=arenaSand;loaded.ArenaWood=arenaWood;loaded.ArenaTop=Frames("objects:arenatop",16,Tile,Tile);loaded.ArenaFace=Frames("objects:arenaface",4,Tile,Tile);
   loaded.ArenaBench=Frames("objects:arenabench",4,Tile,Tile);loaded.ArenaGate=Frames("objects:arenagate",1,Tile,Tile);loaded.ArenaArch=Frames("objects:arenaarch",1,Tile,Tile);loaded.ArenaCounter=Frames("objects:arenacounter",3,Tile,Tile);
   // The depths: dark slabs in the four states of shade, the wall, the rune plate and the crystal that stands taller than a tile.
   var deepFloor=new List<Sprite>();for(int state=0;state<4;state++)deepFloor.AddRange(Frames("objects:deepfloor"+state,16,Tile,Tile));loaded.DeepFloor=deepFloor;
   loaded.DeepTop=Frames("objects:deeptop",16,Tile,Tile);loaded.DeepFace=Frames("objects:deepface",4,Tile,Tile);loaded.DeepPad=Frames("objects:deeppad",4,Tile,Tile);loaded.DeepCrystal=Frames("objects:deepcrystal",2,Tile,Tile*3/2);
   // The tidal hollow: wet slabs in the four states of shade, the sea wall, and the strips that lie on the sea under a floor and under a wall.
   var tidalFloor=new List<Sprite>();for(int state=0;state<4;state++)tidalFloor.AddRange(Frames("objects:tidalfloor"+state,16,Tile,Tile));loaded.TidalFloor=tidalFloor;
   loaded.TidalTop=Frames("objects:tidaltop",16,Tile,Tile);loaded.TidalFace=Frames("objects:tidalface",4,Tile,Tile);loaded.TidalQuay=Frames("objects:tidalquay",4,Tile,Tile);loaded.TidalWash=Frames("objects:tidalwash",4,Tile,Tile);
   // The rooms: parquet in the four states of shade, the timber wall, the bookcase, the green rug (three columns by three rows), and mat, bed and counter that lie on the floor.
   var parquet=new List<Sprite>();for(int state=0;state<4;state++)parquet.AddRange(Frames("objects:indoorparquet"+state,16,Tile,Tile));loaded.IndoorParquet=parquet;
   loaded.IndoorTop=Frames("objects:indoortop",16,Tile,Tile);loaded.IndoorFace=Frames("objects:indoorface",4,Tile,Tile);loaded.IndoorShelf=Frames("objects:indoorshelf",4,Tile,Tile);loaded.IndoorRug=Frames("objects:indoorrug",9,Tile,Tile);
   loaded.IndoorMat=Frames("objects:indoormat",2,Tile,Tile);loaded.IndoorBed=Frames("objects:indoorbed",2,Tile,Tile);loaded.IndoorCounter=Frames("objects:indoorcounter",3,Tile,Tile);
   // The lake: the mooring post that stands in the water, taller than a tile, and the water lily.
   loaded.LakePost=Frames("objects:lakepost",2,Tile,Tile*3/2);loaded.LakeLily=Frames("objects:lakelily",4,Tile,Tile);
   // The steam peak: the rock face under a terrace (four upper tiles, four lower ones) and the stairs in the path.
   loaded.PeakFace=Frames("objects:peakface",8,Tile,Tile);loaded.PeakStairs=Frames("objects:peakstairs",2,Tile,Tile);
   sheetLibrary=library;return sheet=loaded;
  }
  // ---- The grass of each kind of map: the marsh, the oasis in the desert and the coast each have their own grass sheet (style 2).
  /// <summary>The grass sheets by index: 0 the ordinary grass, then marsh, oasis and coast grass.</summary>
  public static readonly string[] GrassSkinIds={"terrain:grass","terrain:marshgrass","terrain:oasisgrass","terrain:coastgrass"};
  /// <summary>Which grass a map with these tiles uses: marsh grass where the marsh lies, oasis grass in the desert, coast grass on the coast, otherwise ordinary grass.</summary>
  public static int GrassSkinFor(string[] names)
  {
   if(names==null)return 0;int marsh=0,oasis=0,coast=0;
   foreach(var name in names){if(name=="marsh_grass"||name=="marsh_tufts")marsh++;else if(name=="oasis_grass")oasis++;else if(name=="ce_grass")coast++;}
   if(marsh==0&&oasis==0&&coast==0)return 0;
   return marsh>=oasis&&marsh>=coast?1:oasis>=coast?2:3;
  }
  /// <summary>The id of the grass sheet a map with these tiles shows (the ordinary grass when its own sheet is not there yet).</summary>
  public static string GrassSheetFor(string[] names){var skin=Load().Grasses[GrassSkinFor(names)];return skin==null?GrassSkinIds[0]:skin.Id;}
  static GrassSkin LoadGrass(int index,Dictionary<Texture2D,Color32[]> whole)
  {
   // Delivered by the art of 0.75 (terrain:marshgrass, terrain:oasisgrass, terrain:coastgrass: one square of 4x4 tiles). The art is stored at
   // 1x (32 pixels per tile, a square of 128), like the ground, which is laid at Period: a square of Period is used as it is. A smaller
   // square whose side divides Period is blown up by whole pixels into a picture of its own, so it lies on the same 32 grid as the
   // ordinary grass. A missing sheet, or one of another shape, leaves the ordinary style-2 grass (terrain:grass), never an original tile.
   if(!PixelArtLibrary.Shared.TryFrames(GrassSkinIds[index],out var frames)||frames.Count!=1)return null;
   var frame=frames[0];int side=(int)frame.rect.width;
   if(side<1||(int)frame.rect.height!=side||side>Period||Period%side!=0)return null;
   if(!whole.TryGetValue(frame.texture,out var all)){all=frame.texture.GetPixels32();whole.Add(frame.texture,all);}
   var own=new Color32[Period*Period];int left=(int)frame.rect.x,bottom=(int)frame.rect.y,stride=frame.texture.width,times=Period/side;
   for(int y=0;y<Period;y++)
   {
    if(times==1){Array.Copy(all,(bottom+y)*stride+left,own,y*Period,Period);continue;}
    int row=(bottom+y/times)*stride+left;for(int x=0;x<Period;x++)own[y*Period+x]=all[row+x/times];
   }
   Texture2D texture=frame.texture;Rect area=frame.rect;
   if(times>1)
   {
    // The plain grass squares are cut from this picture at Tile per cell, exactly as from the ordinary grass.
    texture=new Texture2D(Period,Period,TextureFormat.RGBA32,false){name="New look: "+GrassSkinIds[index],filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
    texture.SetPixels32(own);texture.Apply(false,true);area=new Rect(0,0,Period,Period);
   }
   // The rim where this grass grows over lower ground: a dark and a light tone of its own picture (about the darkest and lightest tenth),
   // so the edge stays in the colours of the grass itself.
   var tones=new List<Color32>(own.Length);foreach(var pixel in own)if(pixel.a>0)tones.Add(new Color32(pixel.r,pixel.g,pixel.b,255));
   if(tones.Count==0){if(times>1)Drop(texture);return null;}
   tones.Sort((a,b)=>(a.r*2+a.g*4+a.b*3).CompareTo(b.r*2+b.g*4+b.b*3));
   return new GrassSkin{Id=GrassSkinIds[index],Index=index,Texture=texture,Area=area,Pixels=own,Shade=tones[tones.Count/10],Lit=tones[tones.Count*9/10],BlownUp=times>1};
  }
  /// <summary>The whole tree of the new look (trunk and crown) for one of the original crown variants; PineVariant and up is the pine in the snow, WillowVariant and up the willow in the marsh.</summary>
  public const int PineVariant=8,WillowVariant=16;
  public static Sprite Tree(int variant){var trees=variant>=WillowVariant?Load().Willow:variant>=PineVariant?Load().Pine:Load().Tree;return trees[variant&3];}
  static int Rank(string name)=>name=="ce_sea"?Sea:name=="ce_shore"?Shore:name=="water"||name=="meer_reeds"||name=="meer_paal"||name=="meer_lelie"?Water:name=="bog_water"?Bog:name=="mud"?Mud:name=="ice"?Ice:OnSnow.Contains(name)?Snow:OnDesert.Contains(name)?Desert:name=="sandstone"?Sandstone:name=="ce_sand"||name=="meer_sand"?Sand:name=="path"?Path:name=="ce_dune"?Dune
   :name=="grass"||name=="grass_flowers"||name=="grass_tufts"||name=="ce_grass"||name=="oasis_grass"||OnMarsh.Contains(name)||OnGrass.Contains(name)?Grass:name=="ce_cliff"?Cliff:OnCave.Contains(name)?Cave:name=="cave_wall"?Rock:-1;
  static bool IsIndoorWall(string name)=>name=="wood_wall"||name=="shelf";
  static bool IsDeepWall(string name)=>name=="void_wall"||name=="cave_wall";
  static bool IsVaultFloor(string name)=>name=="ruin_floor"||name=="ruin_cracked"||name=="ruin_pillar";
  static bool IsWall(string name)=>name=="house_wall"||name=="house_window"||name=="door";
  static bool IsArenaWall(string name)=>name=="arena_wall"||name=="arena_gate"||name=="arena_arch";
  /// <summary>Lays the new ground for one map in one go (probes and the synchronous loads): the same steps as BuildRoutine, run in place.</summary>
  public static Result Build(Transform parent,FoundationWorldSnapshot snapshot,string[] tileNames,Material material)=>Build(parent,snapshot,tileNames,material,null);
  public static Result Build(Transform parent,FoundationWorldSnapshot snapshot,string[] tileNames,Material material,SpritePool pool)
  {Result result=null;LoadingRun.RunToCompletion(BuildRoutine(parent,snapshot,tileNames,material,laid=>result=laid,pool));return result;}
  /// <summary>
  /// Lays the new ground for one map over several frames: yields a float (progress between from and to) whenever the time
  /// slice is used up, which the loading stages read as "progress, then a frame". done hears the result at the end.
  /// The joined tiles and their pages come from the page cache when this map and scenario with exactly these cells were laid before.
  /// </summary>
  public static IEnumerator BuildRoutine(Transform parent,FoundationWorldSnapshot snapshot,string[] tileNames,Material material,Action<Result> done,SpritePool pool=null,float from=0,float to=1,LoadingRun.Slice slice=null)
  {
   if(snapshot==null)throw new ArgumentNullException(nameof(snapshot));if(tileNames==null)throw new ArgumentNullException(nameof(tileNames));if(done==null)throw new ArgumentNullException(nameof(done));
   slice=slice??new LoadingRun.Slice();
   // The library is normally warmed before (title screen or loading stage); if not, it is filled here over frames instead of in one go.
   float start=from;
   if(!PixelArtLibrary.Warm)
   {
    start=from+(to-from)*.4f;var warm=PixelArtLibrary.WarmupAsync();
    while(warm.MoveNext())if(warm.Current is float part){yield return from+(start-from)*part;slice.Restart();}
   }
   var art=Load();
   int width=snapshot.Width,height=snapshot.Height;var cells=Signature(snapshot,width,height);
   var entry=Find(snapshot,tileNames,cells);bool cached=entry!=null;
   float placing=start;
   if(cached)CacheHits++;
   else
   {
    CacheMisses++;entry=new Entry{Map=snapshot.MapId,Scenario=snapshot.ScenarioId,Cells=cells,Names=tileNames,Library=sheetLibrary};
    placing=start+(to-start)*.75f;
    yield return Plan(entry,art,snapshot,tileNames,slice,start,placing);
    if(entry.Placements==null)throw new InvalidOperationException("The new ground was not laid: "+snapshot.MapId);
    cache.Add(entry);
   }
   entry.Used=++useClock;
   var result=new Result{Root=new GameObject("New look: ground and objects"),Ground=entry.Ground,Joined=entry.Joined,Details=entry.Details,Standing=entry.Standing,Pages=entry.Textures.Count,Cached=cached,Entry=entry,Pool=pool};
   result.Root.transform.SetParent(parent,false);
   var owner=result.Root.AddComponent<Owned>();owner.Entry=entry;entry.Owners.Add(owner);
   Trim();
   var placements=entry.Placements;var root=result.Root.transform;
   for(int i=0;i<placements.Length;i++)
   {
    var place=placements[i];var renderer=pool!=null?pool.Take(root,"New look tile"):SpritePool.Make(root,"New look tile");
    renderer.transform.localPosition=place.At;renderer.sprite=place.Sprite;renderer.sharedMaterial=material;renderer.sortingOrder=place.Order;result.Nodes.Add(renderer);
    if(slice.Due&&i+1<placements.Length){yield return placing+(to-placing)*(i+1f)/placements.Length;slice.Restart();}
   }
   done(result);
  }
  /// <summary>Gives the nodes of a laid ground back to its pool and lets go of its cached pages; destroy the root afterwards.</summary>
  public static void Release(Result result)
  {
   if(result==null)return;
   if(result.Pool!=null)foreach(var node in result.Nodes)result.Pool.Give(node);
   result.Nodes.Clear();
   if(result.Root!=null){var owner=result.Root.GetComponent<Owned>();if(owner!=null)owner.Release();}
   Sweep();
  }
  // ---- The page cache: the joined tiles of recently laid maps, so going back (or rebuilding in place) does not compose them again.
  /// <summary>How many laid maps the cache keeps, and how many 512x512 pages (1 MB each on the GPU; 16x16 tiles of 32 pixels) at most; maps in use are never dropped.</summary>
  public static int CacheCapacity=8,PageBudget=24;
  public static int CacheHits {get;private set;}
  public static int CacheMisses {get;private set;}
  public static int CachedMaps=>cache.Count;
  public static int CachedPages{get{int pages=0;foreach(var entry in cache)pages+=entry.Textures.Count;return pages;}}
  /// <summary>Drops every cached map (pages in use stay until their ground is put away) and the counters; for probes between cases.</summary>
  public static void Clear()
  {
   foreach(var entry in cache){entry.Evicted=true;evicted.Add(entry);}
   cache.Clear();CacheHits=CacheMisses=0;Sweep();
  }
  internal struct Placement{public Sprite Sprite;public Vector2 At;public int Order;}
  internal sealed class Entry
  {
   public string Map,Scenario;public int[] Cells;public string[] Names;public PixelArtLibrary Library;public Placement[] Placements;
   public int Ground,Joined,Details,Standing;public long Used;public bool Evicted;
   public readonly List<Texture2D> Textures=new List<Texture2D>();public readonly List<Sprite> Sprites=new List<Sprite>();public readonly List<Owned> Owners=new List<Owned>();
   public bool InUse{get{Owners.RemoveAll(owner=>owner==null||owner.Released);return Owners.Count>0;}}
   public void Free(){foreach(var sprite in Sprites)Drop(sprite);foreach(var texture in Textures)Drop(texture);Sprites.Clear();Textures.Clear();Placements=Array.Empty<Placement>();}
  }
  static readonly List<Entry> cache=new List<Entry>(),evicted=new List<Entry>();static long useClock;
  static void Drop(UnityEngine.Object item){if(item==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(item);else UnityEngine.Object.DestroyImmediate(item);}
  static int[] Signature(FoundationWorldSnapshot snapshot,int width,int height)
  {
   var cells=snapshot.TerrainCells;var signature=new int[2+cells.Count*4];signature[0]=width;signature[1]=height;int at=2;
   foreach(var cell in cells){signature[at++]=cell.X;signature[at++]=cell.Y;signature[at++]=cell.AtlasX;signature[at++]=cell.AtlasY;}
   return signature;
  }
  static Entry Find(FoundationWorldSnapshot snapshot,string[] tileNames,int[] cells)
  {
   foreach(var entry in cache)
   {
    if(entry.Map!=snapshot.MapId||entry.Scenario!=snapshot.ScenarioId||!ReferenceEquals(entry.Library,sheetLibrary)||entry.Cells.Length!=cells.Length)continue;
    if(!ReferenceEquals(entry.Names,tileNames)&&(entry.Names.Length!=tileNames.Length||!SameNames(entry.Names,tileNames)))continue;
    bool same=true;for(int i=0;i<cells.Length&&same;i++)same=entry.Cells[i]==cells[i];
    if(same)return entry;
   }
   return null;
  }
  static bool SameNames(string[] a,string[] b){for(int i=0;i<a.Length;i++)if(!string.Equals(a[i],b[i],StringComparison.Ordinal))return false;return true;}
  /// <summary>Keeps the cache within its size: the least recently laid maps that nothing shows go first.</summary>
  static void Trim()
  {
   while(cache.Count>CacheCapacity||CachedPages>PageBudget)
   {
    Entry oldest=null;foreach(var entry in cache)if(!entry.InUse&&(oldest==null||entry.Used<oldest.Used))oldest=entry;
    if(oldest==null)break;
    cache.Remove(oldest);oldest.Evicted=true;evicted.Add(oldest);
   }
   Sweep();
  }
  /// <summary>Frees dropped maps once no laid ground shows them any more.</summary>
  static void Sweep(){for(int i=evicted.Count-1;i>=0;i--)if(!evicted[i].InUse){evicted[i].Free();evicted.RemoveAt(i);}}
  static IEnumerator Plan(Entry entry,Sheet art,FoundationWorldSnapshot snapshot,string[] tileNames,LoadingRun.Slice slice,float from,float to)
  {
   // A failed or abandoned plan frees the pages it made so far (the finally runs when an exception leaves MoveNext).
   bool planned=false;
   try
   {
   int width=snapshot.Width,height=snapshot.Height;var ranks=new int[width*height];var names=new string[width*height];for(int i=0;i<ranks.Length;i++){ranks[i]=-1;names[i]="";}
   foreach(var cell in snapshot.TerrainCells)if(cell.X>=0&&cell.Y>=0&&cell.X<width&&cell.Y<height){names[cell.Y*width+cell.X]=tileNames[cell.AtlasX];ranks[cell.Y*width+cell.X]=Rank(tileNames[cell.AtlasX]);}
   string NameAt(int x,int y)=>x<0||y<0||x>=width||y>=height?"":names[y*width+x];
   // On a snow map the rocks, the well and the crates stand on snow, not on grass.
   bool snowy=Array.IndexOf(names,"snow")>=0;
   if(snowy)for(int i=0;i<names.Length;i++)if(OnGrass.Contains(names[i]))ranks[i]=Snow;
   // In the desert they stand on sand.
   bool sandy=Array.IndexOf(names,"dune_sand")>=0;
   // Inside the temple, where its floor lies; the temple in the village is seen from outside and keeps its wall.
   bool hall=Array.IndexOf(names,"temple_floor")>=0;
   // The depths, and the hall of echoes in the cave: wherever their floor lies.
   bool deep=Array.IndexOf(names,"void_floor")>=0;
   // The tidal hollow: wherever its wet stone lies.
   bool tidal=Array.IndexOf(names,"ad_wetstone")>=0;
   // A room: wherever the timber wall stands. The library has parquet, the other rooms the planks of the arena hall. A crate stands on the floor here.
   bool indoor=Array.IndexOf(names,"wood_wall")>=0,study=Array.IndexOf(names,"meer_bibvloer")>=0;
   // Inside the arena and its hall: its wall without any grass. The arena in the village is seen from outside and keeps its old wall. A crate stands on the planks here.
   bool stadium=Array.IndexOf(names,"arena_wall")>=0&&Array.IndexOf(names,"grass")<0;
   if(stadium||indoor)for(int i=0;i<names.Length;i++)if(names[i]=="crate")ranks[i]=-1;
   if(sandy)for(int i=0;i<names.Length;i++)if(OnGrass.Contains(names[i]))ranks[i]=Desert;
   // A rock, crate, well or dead tree with no grass beside it (on the mud of the marsh, say) stands on the ground most common around it, never on water.
   if(!snowy&&!sandy)for(int i=0;i<names.Length;i++)if(ranks[i]==Grass&&(names[i]=="rock"||names[i]=="crate"||names[i]=="well"||names[i]=="dead_tree"))
   {
    int lx=i%width,ly=i/width;var lone=new List<int>();
    foreach(var (nx,ny) in new[]{(lx-1,ly),(lx+1,ly),(lx,ly-1),(lx,ly+1)})if(nx>=0&&ny>=0&&nx<width&&ny<height&&!OnGrass.Contains(names[ny*width+nx]))lone.Add(ranks[ny*width+nx]);
    if(lone.Count==0||lone.Contains(Grass))continue;
    int loneKind=-1,loneMost=0;foreach(int k1 in lone){if(k1<=Bog)continue;int c1=0;foreach(int k2 in lone)if(k2==k1)c1++;if(c1>loneMost){loneMost=c1;loneKind=k1;}}
    if(loneKind>=0)ranks[i]=loneKind;
   }
   // A cave mouth stands on the ground beside it: on grass in the open, on the cave floor inside a cave.
   for(int i=0;i<names.Length;i++)if(names[i]=="cave_mouth")
   {
    int x=i%width,y=i/width;bool Beside(int kind)=>Rank(NameAt(x-1,y))==kind||Rank(NameAt(x+1,y))==kind||Rank(NameAt(x,y-1))==kind||Rank(NameAt(x,y+1))==kind;
    if(Beside(Grass))ranks[i]=Grass;else if(Beside(Cave))ranks[i]=Cave;
   }
   // The grass of this map (marsh, oasis, coast), or the ordinary grass.
   var grass=art.Grasses[GrassSkinFor(names)];
   var joined=new Dictionary<long,Sprite>();var pages=entry.Textures;var placed=new List<Placement>(snapshot.TerrainCells.Count+64);Color32[] page=null;int slot=0;int done=0,total=snapshot.TerrainCells.Count;
   void Add(Sprite sprite,Vector2 point,int order)=>placed.Add(new Placement{Sprite=sprite,At=point,Order=order});
   void Flush(){if(page==null)return;pages[pages.Count-1].SetPixels32(page);pages[pages.Count-1].Apply(false,true);page=null;}
   foreach(var cell in snapshot.TerrainCells)
   {
    // Joining is the slow part: give the picture a frame whenever the time slice is used up.
    if(slice.Due){yield return from+(to-from)*done/Math.Max(1,total);slice.Restart();}done++;
    if(cell.X<0||cell.Y<0||cell.X>=width||cell.Y>=height)continue;
    int rank=ranks[cell.Y*width+cell.X];string name=tileNames[cell.AtlasX];
    Vector2 at=FoundationCoordinates.TileCenter(cell.X,cell.Y);
    if(rank<0)
    {
     // Objects that fill their whole tile.
     Sprite whole=null,front=null;
     if(name=="roof")
     {
      int column=NameAt(cell.X-1,cell.Y)!="roof"?0:NameAt(cell.X+1,cell.Y)!="roof"?2:1,row=NameAt(cell.X,cell.Y-1)!="roof"?0:NameAt(cell.X,cell.Y+1)!="roof"?2:1;
      whole=art.Roof[row*3+column];
     }
     else if(IsWall(name))
     {
      int column=!IsWall(NameAt(cell.X-1,cell.Y))?0:!IsWall(NameAt(cell.X+1,cell.Y))?2:1,row=!IsWall(NameAt(cell.X,cell.Y+1))?2:NameAt(cell.X,cell.Y-1)=="roof"?0:1;
      whole=art.Wall[row*3+column];front=name=="house_window"?art.Window[0]:name=="door"?art.Door[0]:null;
     }
     else if(name=="bridge")whole=art.Bridge[(cell.X+cell.Y)&1];
     else if(name=="temple_wall")
     {
      if(!hall)whole=art.StoneWall[(cell.X+cell.Y)&1];
      else{string under=NameAt(cell.X,cell.Y+1);whole=under=="temple_wall"||under==""?art.TempleTop[(cell.Y&3)*4+(cell.X&3)]:art.TempleFace[cell.X&3];}
     }
     else if(hall&&(name=="temple_floor"||name=="temple_rune"))
     {
      whole=art.TempleFloor[((NameAt(cell.X,cell.Y-1)=="temple_wall"?1:0)+(NameAt(cell.X-1,cell.Y)=="temple_wall"?2:0))*16+(cell.Y&3)*4+(cell.X&3)];
      if(name=="temple_rune")front=art.TempleRune[cell.AtlasY&3];
     }
     else if((hall||stadium||indoor)&&name=="carpet")
     {
      int column=NameAt(cell.X-1,cell.Y)!="carpet"?0:NameAt(cell.X+1,cell.Y)!="carpet"?2:1,row=NameAt(cell.X,cell.Y-1)!="carpet"?0:NameAt(cell.X,cell.Y+1)!="carpet"?2:1;
      whole=art.TempleCarpet[row*3+column];
     }
     else if((hall||deep)&&name=="void_stairs")whole=art.TempleStairs[0];
     else if(deep&&(name=="void_floor"||name=="rune_pad"||name=="void_crystal"))
     {
      whole=art.DeepFloor[((IsDeepWall(NameAt(cell.X,cell.Y-1))?1:0)+(IsDeepWall(NameAt(cell.X-1,cell.Y))?2:0))*16+(cell.Y&3)*4+(cell.X&3)];
      if(name=="rune_pad")front=art.DeepPad[cell.AtlasY&3];
      else if(name=="void_crystal"){Add(art.DeepCrystal[cell.AtlasY&1],at,cell.Y*32+28);entry.Standing++;}
     }
     else if(deep&&name=="void_wall"){string lower=NameAt(cell.X,cell.Y+1);whole=lower=="void_wall"||lower==""?art.DeepTop[(cell.Y&3)*4+(cell.X&3)]:art.DeepFace[cell.X&3];}
     else if(tidal&&name=="ad_wetstone")whole=art.TidalFloor[((NameAt(cell.X,cell.Y-1)=="ad_seawall"?1:0)+(NameAt(cell.X-1,cell.Y)=="ad_seawall"?2:0))*16+(cell.Y&3)*4+(cell.X&3)];
     else if(tidal&&name=="ad_seawall"){string foot=NameAt(cell.X,cell.Y+1);whole=foot=="ad_seawall"||foot==""?art.TidalTop[(cell.Y&3)*4+(cell.X&3)]:art.TidalFace[cell.X&3];}
     else if(indoor&&(name=="wood_floor"||name=="meer_bibvloer"||name=="crate"||name=="counter"||name=="bed"||name=="mat"))
     {
      int shade=(IsIndoorWall(NameAt(cell.X,cell.Y-1))?1:0)+(IsIndoorWall(NameAt(cell.X-1,cell.Y))?2:0);
      whole=(study?art.IndoorParquet:art.ArenaWood)[shade*16+(cell.Y&3)*4+(cell.X&3)];
      if(name=="crate")front=art.Crate[cell.AtlasY%art.Crate.Count];
      else if(name=="counter"){bool before=NameAt(cell.X-1,cell.Y)=="counter",after=NameAt(cell.X+1,cell.Y)=="counter";front=art.IndoorCounter[!before&&after?0:before&&!after?2:1];}
      else if(name=="bed")front=art.IndoorBed[cell.AtlasY&1];
      else if(name=="mat")front=art.IndoorMat[(cell.X+cell.Y)&1];
     }
     else if(indoor&&name=="meer_tapijt")
     {
      int column=NameAt(cell.X-1,cell.Y)!="meer_tapijt"?0:NameAt(cell.X+1,cell.Y)!="meer_tapijt"?2:1,row=NameAt(cell.X,cell.Y-1)!="meer_tapijt"?0:NameAt(cell.X,cell.Y+1)!="meer_tapijt"?2:1;
      whole=art.IndoorRug[row*3+column];
     }
     else if(indoor&&name=="wood_wall"){string sill=NameAt(cell.X,cell.Y+1);whole=IsIndoorWall(sill)||sill=="mat"||sill==""?art.IndoorTop[(cell.Y&3)*4+(cell.X&3)]:art.IndoorFace[cell.X&3];}
     else if(indoor&&name=="shelf")whole=art.IndoorShelf[cell.AtlasY&3];
     else if(hall&&name=="temple_door")whole=art.TempleDoor[0];
     else if(name=="ce_boardwalk")whole=art.Boardwalk[(cell.X+cell.Y)&1];
     // The old wall in the forest: seen from above, and from the front where nothing of the wall lies below it.
     else if(name=="stone")whole=art.RuinWall[(NameAt(cell.X,cell.Y+1)=="stone"?0:2)+((cell.X+cell.Y)&1)];
     else if(name=="ruin_stairs"&&(NameAt(cell.X-1,cell.Y)=="stone"||NameAt(cell.X+1,cell.Y)=="stone"||NameAt(cell.X,cell.Y-1)=="stone"||NameAt(cell.X,cell.Y+1)=="stone"))whole=art.RuinStairs[0];
     // The vault and the ruins are built: straight edges. The floor carries the shade of the wall above and left of it;
     // the wall shows its top, and its face where floor lies below it. A pillar is taller than its tile and sorted by its foot.
     else if(IsVaultFloor(name))
     {
      whole=art.VaultFloor[((NameAt(cell.X,cell.Y-1)=="ruin_wall"?1:0)+(NameAt(cell.X-1,cell.Y)=="ruin_wall"?2:0))*16+(cell.Y&3)*4+(cell.X&3)];
      if(name=="ruin_cracked")front=art.VaultCrack[cell.AtlasY&3];
      else if(name=="ruin_pillar"){Add(art.VaultPillar[(cell.X*7+cell.Y*3)%4==0?1:0],at,cell.Y*32+28);entry.Standing++;}
     }
     else if(name=="ruin_wall"){string below=NameAt(cell.X,cell.Y+1);whole=below=="ruin_wall"||below==""?art.VaultWall[(cell.Y&3)*4+(cell.X&3)]:art.VaultFace[cell.X&3];}
     else if(name=="ruin_stairs"&&(IsVaultFloor(NameAt(cell.X-1,cell.Y))||IsVaultFloor(NameAt(cell.X+1,cell.Y))||IsVaultFloor(NameAt(cell.X,cell.Y-1))||IsVaultFloor(NameAt(cell.X,cell.Y+1))))whole=art.RuinStairs[0];
     else if(stadium&&(name=="arena_sand"||name=="wood_floor"||name=="crate"||name=="counter"))
     {
      int shade=(IsArenaWall(NameAt(cell.X,cell.Y-1))?1:0)+(IsArenaWall(NameAt(cell.X-1,cell.Y))?2:0);
      whole=(name=="arena_sand"?art.ArenaSand:art.ArenaWood)[shade*16+(cell.Y&3)*4+(cell.X&3)];
      if(name=="crate")front=art.Crate[cell.AtlasY%art.Crate.Count];
      else if(name=="counter"){bool before=NameAt(cell.X-1,cell.Y)=="counter",after=NameAt(cell.X+1,cell.Y)=="counter";front=art.ArenaCounter[!before&&after?0:before&&!after?2:1];}
     }
     else if(stadium&&name=="arena_wall"){string beneath=NameAt(cell.X,cell.Y+1);whole=beneath=="arena_wall"||beneath==""?art.ArenaTop[(cell.Y&3)*4+(cell.X&3)]:art.ArenaFace[cell.X&3];}
     else if(stadium&&name=="arena_tribune")whole=art.ArenaBench[(cell.X*3+cell.Y)&3];
     else if(stadium&&name=="arena_gate")whole=art.ArenaGate[0];
     else if(stadium&&name=="arena_arch")whole=art.ArenaArch[0];
     if(whole==null)continue;
     Add(whole,at,GroundOrder);entry.Ground++;
     if(front!=null){Add(front,at,DetailOrder);entry.Details++;}
     continue;
    }
    // The eight neighbours that stand higher: four bits each, 0 for none, otherwise the neighbour's rank.
    long ring=0;int bit=0;
    if(rank<Rock)for(int oy=-1;oy<=1;oy++)for(int ox=-1;ox<=1;ox++)
    {
     if(ox==0&&oy==0)continue;int x=cell.X+ox,y=cell.Y+oy;
     int other=x<0||y<0||x>=width||y>=height?-1:ranks[y*width+x];if(other>rank)ring|=(long)other<<bit;bit+=4;
    }
    Sprite ground;
    if(ring==0)
    {
     var skin=rank==Grass?grass:null;int plain=(skin==null?0:skin.Index)<<8|rank<<4|(cell.Y&3)<<2|(cell.X&3);
     if(!art.Plain.TryGetValue(plain,out ground))
     {
      var area=skin==null?art.Area[rank]:skin.Area;
      ground=Sprite.Create(skin==null?art.Textures[rank]:skin.Texture,new Rect(area.x+(cell.X&3)*Tile,area.yMax-((cell.Y&3)+1)*Tile,Tile,Tile),new Vector2(.5f,.5f),Tile,0,SpriteMeshType.FullRect);
      // A map's own grass keeps the name of grass (the probes count grass by it) and says which sheet it comes from after an @.
      ground.name="terrain:"+Kinds[rank]+":"+(cell.X&3)+":"+(cell.Y&3)+(skin==null?"":"@"+skin.Id);art.Plain.Add(plain,ground);
     }
    }
    else
    {
     long key=ring<<8|(long)(uint)(rank<<4|(cell.Y&3)<<2|(cell.X&3));
     if(!joined.TryGetValue(key,out ground))
     {
      if(page==null||slot==PageTiles*PageTiles)
      {
       Flush();var texture=new Texture2D(PageTiles*Tile,PageTiles*Tile,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="New look: joined ground "+pages.Count};
       pages.Add(texture);page=new Color32[PageTiles*Tile*PageTiles*Tile];slot=0;
      }
      int column=slot%PageTiles,row=slot/PageTiles;slot++;
      Compose(art,rank,ring,cell.X,cell.Y,page,column*Tile,row*Tile,grass);
      ground=Sprite.Create(pages[pages.Count-1],new Rect(column*Tile,row*Tile,Tile,Tile),new Vector2(.5f,.5f),Tile,0,SpriteMeshType.FullRect);
      ground.name="terrain:joined:"+Kinds[rank];joined.Add(key,ground);entry.Sprites.Add(ground);
     }
     entry.Joined++;
    }
    Add(ground,at,GroundOrder);entry.Ground++;
    // On a snow map with rock the snow lies in terraces: under each terrace the rock shows its face, two tiles high, and where the path (two tiles wide) climbs through the rock lie stairs.
    if(snowy&&name=="cave_wall")
    {
     string up=NameAt(cell.X,cell.Y-1),higher=NameAt(cell.X,cell.Y-2);bool first=up!="cave_wall"&&up!="",second=up=="cave_wall"&&higher!="cave_wall"&&higher!="";
     if(first||second){Add(art.PeakFace[(first?0:4)+(cell.X&3)],at,DetailOrder);entry.Details++;}
    }
    if(snowy&&name=="path"){string west=NameAt(cell.X-1,cell.Y),east=NameAt(cell.X+1,cell.Y);if((west=="cave_wall"||east=="cave_wall")&&(west=="cave_wall"||west=="path")&&(east=="cave_wall"||east=="path")){Add(art.PeakStairs[cell.Y&1],at,DetailOrder);entry.Details++;}}
    // In the tidal hollow the sea lies lower than the stone: under a floor the edge of the quay shows, under a wall the water washes against it.
    if(tidal&&name=="ce_sea"){string over=NameAt(cell.X,cell.Y-1);if(over=="ad_wetstone"||over=="ad_seawall"){Add((over=="ad_wetstone"?art.TidalQuay:art.TidalWash)[cell.X&3],at,DetailOrder);entry.Details++;}}
    IReadOnlyList<Sprite> flat=name=="grass_flowers"?art.Flowers:name=="grass_tufts"?art.Tufts:name=="snow_tufts"?art.SnowTufts:name=="dune_tufts"?art.DuneTufts:name=="marsh_tufts"?art.MarshTufts:name=="snow_bush"?art.SnowBush:name=="bush"?art.Bush:name=="rock"?(snowy?art.SnowRock:art.Rock):name=="crate"?art.Crate:name=="fence"?art.Fence:name=="well"?art.Well:name=="cave_mouth"?art.CaveMouth:name=="cave_crystal"?art.CaveCrystal:name=="stalagmite"?art.Stalagmite:name=="meer_lelie"?art.LakeLily:null;
    if(flat!=null){Add(flat[cell.AtlasY%flat.Count],at,DetailOrder);entry.Details++;}
    // A dead tree is taller than its tile, so it is sorted by its foot like a figure. A living tree is the crown that PlayerWorld already has.
    else if(name=="dead_tree"){Add(art.DeadTree[cell.AtlasY&1],at,cell.Y*32+28);entry.Standing++;}
    else if(name=="cactus"){Add(art.Cactus[cell.AtlasY&1],at,cell.Y*32+28);entry.Standing++;}
    else if(name=="reed"){Add(art.Reed[cell.AtlasY&3],at,cell.Y*32+28);entry.Standing++;}
    // In the lake the reeds and the mooring posts stand in the water.
    else if(name=="meer_reeds"){Add(art.Reed[cell.AtlasY&3],at,cell.Y*32+28);entry.Standing++;}
    else if(name=="meer_paal"){Add(art.LakePost[cell.AtlasY&1],at,cell.Y*32+28);entry.Standing++;}
   }
   Flush();entry.Placements=placed.ToArray();planned=true;
   }
   finally{if(!planned)entry.Free();}
  }
  /// <summary>Draws one tile where a higher kind of ground grows into this one. Rows in the page run upward.
  /// Style 2: it decides per drawn pixel (one texture pixel at 1x), so no edge falls between two drawn pixels. Distances are in half drawn
  /// pixels (Fine) and each drawn pixel is measured at the top-left half of it, exactly as the blocks of 2x2 of the 2x sheets were until 0.74.</summary>
  static void Compose(Sheet art,int rank,long ring,int cellX,int cellY,Color32[] page,int left,int bottom,GrassSkin grass=null)
  {
   // The rim of this map's own grass (marsh, oasis, coast) in two tones of that grass; the ordinary grass keeps its ladder.
   Color32 grassShade=grass==null?GrassShade:grass.Shade,grassLit=grass==null?GrassLit:grass.Lit;
   int stride=PageTiles*Tile;
   for(int py=0;py<Tile;py++)for(int px=0;px<Tile;px++)
   {
    int gx=cellX*Tile+px,gy=cellY*Tile+py;float fx=px*Fine+.5f,fy=py*Fine+.5f;
    float best=1e9f,side=1e9f,level=1e9f;int other=-1;bool lit=false;int bit=0;
    for(int oy=-1;oy<=1;oy++)for(int ox=-1;ox<=1;ox++)
    {
     if(ox==0&&oy==0)continue;int neighbour=(int)(ring>>bit&15);bit+=4;if(neighbour==0)continue;
     float dx=ox<0?fx+1:ox>0?Tile*Fine-fx:0,dy=oy<0?fy+1:oy>0?Tile*Fine-fy:0,d=Mathf.Sqrt(dx*dx+dy*dy);
     if(oy==0)side=Mathf.Min(side,d);if(ox==0)level=Mathf.Min(level,d);
     if(d<best||(d==best&&neighbour>other)){best=d;other=neighbour;lit=ox<0||oy<0;}
    }
    // Two sides meet: round the corner off.
    if(side<Round&&level<Round)best=Mathf.Min(best,Round-Mathf.Sqrt((Round-side)*(Round-side)+(Round-level)*(Round-level)));
    float n=art.At(Noise,gx,gy).r/255f;Color32 colour=art.At(rank,gx,gy,grass);
    if(other>=0)
    {
     float reach=rank==Path?4+10*n:3+7*n;
     if(best<reach){colour=art.At(other,gx,gy,grass);if(best>=reach-2f){if(other==Grass)colour=lit?grassShade:grassLit;else if(other==Cliff)colour=lit?CliffDark:CliffLit;else if(other==Rock)colour=lit?RockDark:RockMid;else if(other==Sandstone)colour=lit?SandstoneDark:SandstoneLit;else if(other==Snow)colour=lit?SnowShade:SnowEdge;else if(other==Ice)colour=lit?IceShade:SnowEdge;}}
     else if(rank==Path){if(best<reach+(lit?4f:2f))colour=best<reach+2f?EarthDark:EarthDeep;}
     else if(rank==Water)
     {
      // Fresh water: a dark bank (earth, or deep water under snow and ice), then pale and clear water.
      if(best<reach+2f)colour=other==Snow||other==Ice?(n>.45f?IceDeep:IceShade):n>.45f?EarthDark:EarthDeep;
      else if(best<reach+4f)colour=n>.7f?WaterFoam:WaterPale;
      else if(best<reach+8+6*n)colour=WaterClear;
      else if(best<reach+14+10*n&&colour.r==WaterDeep.r&&colour.g==WaterDeep.g&&colour.b==WaterDeep.b)colour=WaterMid;
     }
     // Bog water: a dark bank of earth, then a rim of duckweed.
     else if(rank==Bog){if(best<reach+2f)colour=n>.45f?BogBank:BogBankDeep;else if(best<reach+4)colour=n>.6f?BogLeaf:BogMoss;}
     else if(rank<=Shore)
     {
      // The sea: only a paler seam where deep meets shallow, surf where it meets the land.
      if(other==Shore){if(best<reach+4)colour=WaterMid;}
      else if(best<reach+2f)colour=n>.3f?Surf:WaterFoam;
      else if(best<reach+4)colour=n>.6f?WaterFoam:WaterPale;
      else if(rank==Sea&&best<reach+10+6*n)colour=WaterMid;
     }
     // Sandstone stands high: a deep shade below and right of it.
     else if(other==Sandstone){if(best<reach+(lit?6f:2f))colour=best<reach+(lit?4f:2f)?SandstoneDeep:SandstoneMid;}
     // The cave floor lies in the shade of the rock above and left of it.
     else if(rank==Cave){if(best<reach+(lit?6f:2f))colour=best<reach+(lit?4f:2f)?RockDark:RockDeep;}
     // Beach, dune, grass, ice and snow: the shade of the higher ground beside them.
     else if(best<reach+(lit?4f:2f))colour=rank==Grass?grassShade:rank==Mud?MudShade:rank==Ice?IceShade:rank==Snow?SnowShade:rank==Desert?(best<reach+2f?DesertShade:DesertShadeMid):SandShade;
    }
    colour.a=255;page[(bottom+Tile-1-py)*stride+left+px]=colour;
   }
  }
  /// <summary>Holds the cached pages of one laid ground while it is shown; destroying the ground (or Release) lets go of them.</summary>
  internal sealed class Owned:MonoBehaviour
  {
   internal Entry Entry;internal bool Released;
   internal void Release(){if(Released)return;Released=true;Entry?.Owners.Remove(this);}
   void OnDestroy(){Release();Sweep();}
  }
 }
 /// <summary>
 /// Plain sprite nodes kept for the next map instead of being destroyed and made again: one inactive parent holds the free ones.
 /// A node that got extra components or children is destroyed instead of being reused, so a reused node is always a plain one.
 /// </summary>
 public sealed class SpritePool
 {
  public const int Limit=16384;
  readonly Transform root;readonly Stack<SpriteRenderer> free=new Stack<SpriteRenderer>();
  public SpritePool(Transform owner,string name="Pooled sprites"){var holder=new GameObject(name);holder.SetActive(false);holder.transform.SetParent(owner,false);root=holder.transform;}
  public int Free=>free.Count;
  public int Reused {get;private set;}
  public static SpriteRenderer Make(Transform parent,string name){var node=new GameObject(name);node.transform.SetParent(parent,false);return node.AddComponent<SpriteRenderer>();}
  /// <summary>A plain node under parent, at the origin, white, unflipped, without sprite or material (the caller sets those).</summary>
  public SpriteRenderer Take(Transform parent,string name)
  {
   while(free.Count>0)
   {
    var renderer=free.Pop();if(renderer==null)continue;
    var node=renderer.gameObject;var transform=renderer.transform;transform.SetParent(parent,false);
    if(node.name!=name)node.name=name;node.layer=0;if(!node.activeSelf)node.SetActive(true);
    transform.localPosition=Vector3.zero;transform.localRotation=Quaternion.identity;transform.localScale=Vector3.one;
    renderer.enabled=true;renderer.color=Color.white;renderer.flipX=false;renderer.flipY=false;renderer.sortingLayerID=0;renderer.drawMode=SpriteDrawMode.Simple;renderer.maskInteraction=SpriteMaskInteraction.None;
    Reused++;return renderer;
   }
   return Make(parent,name);
  }
  /// <summary>Takes a node back; it waits, inactive, for the next Take.</summary>
  public void Give(SpriteRenderer renderer)
  {
   if(renderer==null)return;var node=renderer.gameObject;
   if(root==null||free.Count>=Limit||renderer.transform.childCount>0||node.GetComponentCount()!=2){node.SetActive(false);UnityEngine.Object.Destroy(node);return;}
   renderer.sprite=null;renderer.transform.SetParent(root,false);free.Push(renderer);
  }
  /// <summary>Destroys the free nodes (the pool keeps working).</summary>
  public void Clear(){while(free.Count>0){var renderer=free.Pop();if(renderer!=null)UnityEngine.Object.Destroy(renderer.gameObject);}}
 }
}
