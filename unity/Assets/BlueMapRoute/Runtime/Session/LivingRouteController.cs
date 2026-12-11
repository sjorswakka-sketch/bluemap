using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Foundation;
using BlueMapMigration.Home;
using UnityEngine;
namespace BlueMapMigration.Route
{
 /// <summary>
 /// A world that moves a little by itself: fireflies at night, butterflies by day, leaves falling in the forest,
 /// footprints in snow and sand, and now and then a fish leaping from the lake (scripts/entities/meer_water.gd).
 /// Decoration only; it changes no rule of the game.
 /// </summary>
 public sealed partial class RouteWorldController
 {
  public const int FireflyCount=14,ButterflyCount=6,LeafCount=10,FootprintLimit=40;public const double FootprintLife=6,FishJumpTime=.75;public const float FootprintStep=16,FishJumpHeight=26;
  sealed class Critter{public Vector2 Anchor;public float Phase,Rate,Hue;}
  sealed class Footprint{public Vector2 At;public double Age;}
  bool? livingWorldEnabled;
  /// <summary>Automated proofs of earlier phases compare plain pictures; they keep these off unless they ask for them.</summary>
  public bool LivingWorldEnabled{get=>(livingWorldEnabled??!Automated)&&GameSettings.LivingWorld;set{livingWorldEnabled=value;if(!value){footprints.Clear();fishJumping=false;DrawLiving(0,0,0);}}}
  public int Fireflies {get;private set;} public int Butterflies {get;private set;} public int FallingLeaves {get;private set;} public int Footprints=>footprints.Count;
  public bool FishJumping=>fishJumping;public int FishJumps {get;private set;} public double NextFishJump=>nextFishJump;
  readonly List<Critter> critters=new List<Critter>();readonly List<Footprint> footprints=new List<Footprint>();GameObject livingRoot;Sprite livingPixel,fishSprite;bool fishIcon,fishIconAsked;SpriteRenderer fishRenderer;
  readonly List<SpriteRenderer> livingPool=new List<SpriteRenderer>();int livingUsed;FoundationWorldSnapshot livingBuiltFor;double livingTime,nextFishJump=3,fishAge;bool fishJumping,forestMap,footLeft;Vector2 lastFootAt,fishFrom,fishTo;
  void ClearLiving(){if(livingRoot!=null)UnityEngine.Object.Destroy(livingRoot);livingRoot=null;livingPool.Clear();livingUsed=0;fishRenderer=null;windPennants.Clear();windStreaks.Clear();footprints.Clear();critters.Clear();livingBuiltFor=null;fishJumping=false;Fireflies=Butterflies=FallingLeaves=0;}
  void BuildLiving()
  {
   ClearLiving();livingBuiltFor=Session.Current;lastFootAt=World.Position+new Vector2(0,12);nextFishJump=3;
   forestMap=Session.Current.MapData.TryGet("music",out var music)&&music.Kind=="string"&&music.AsString()=="forest";
   livingRoot=new GameObject("Living world");livingRoot.transform.SetParent(World.transform,false);
   if(livingPixel==null){var texture=new Texture2D(1,1,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,hideFlags=HideFlags.HideAndDontSave};texture.SetPixel(0,0,Color.white);texture.Apply(false,true);livingPixel=Sprite.Create(texture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);livingPixel.hideFlags=HideFlags.HideAndDontSave;}
   for(int i=0;i<FireflyCount+ButterflyCount+LeafCount;i++)critters.Add(new Critter{Anchor=World.Position+new Vector2(UnityEngine.Random.Range(-560f,560f),UnityEngine.Random.Range(-320f,320f)),Phase=UnityEngine.Random.value*6.28f,Rate=.6f+UnityEngine.Random.value*.8f,Hue=UnityEngine.Random.value});
  }
  void LivingRect(float x,float y,float width,float height,Color colour,int order)
  {
   SpriteRenderer renderer;
   if(livingUsed<livingPool.Count)renderer=livingPool[livingUsed];
   else{var node=new GameObject("life");node.transform.SetParent(livingRoot.transform,false);renderer=node.AddComponent<SpriteRenderer>();renderer.sprite=livingPixel;livingPool.Add(renderer);}
   livingUsed++;renderer.enabled=true;renderer.color=colour;renderer.sortingOrder=order;var centre=FoundationCoordinates.ToUnity(new Vector2(x,y));renderer.transform.position=new Vector3(centre.x,centre.y,0);renderer.transform.localScale=new Vector3(width/32f,height/32f,1);
  }
  /// <summary>Which small life belongs to this place and hour: fireflies when it is dark outside, butterflies on a dry day, leaves in the forest.</summary>
  public static void LifeFor(bool outdoor,string weather,double lightNeed,double rain,bool forest,out bool fireflies,out bool butterflies,out bool leaves)
  {
   bool mild=weather!="snow"&&weather!="heat";
   fireflies=outdoor&&mild&&lightNeed>.5&&rain<.5;butterflies=outdoor&&mild&&lightNeed<.2&&rain<.2;leaves=outdoor&&forest;
  }
  /// <summary>Keeps a wandering creature in the picture around the player.</summary>
  static Vector2 Rehome(Vector2 anchor,Vector2 player)
  {
   if(Mathf.Abs(anchor.x-player.x)>620)anchor.x=player.x-Mathf.Sign(anchor.x-player.x)*600;if(Mathf.Abs(anchor.y-player.y)>380)anchor.y=player.y-Mathf.Sign(anchor.y-player.y)*360;return anchor;
  }
  void DrawLiving(int fireflies,int butterflies,int leaves)
  {
   livingUsed=0;float time=(float)livingTime;var player=World!=null?World.Position:Vector2.zero;
   if(livingRoot!=null)
   {
    foreach(var print in footprints)
    {float fade=Mathf.Clamp01(1-(float)(print.Age/FootprintLife));var colour=weather=="snow"?new Color(.55f,.62f,.72f,.5f*fade):new Color(.6f,.48f,.3f,.45f*fade);LivingRect(print.At.x-2,print.At.y-1.5f,4,3,colour,5);}
    for(int i=0;i<fireflies;i++)
    {
     var c=critters[i];c.Anchor=Rehome(c.Anchor,player);float glow=.35f+.65f*Mathf.Max(0,Mathf.Sin(time*c.Rate*2+c.Phase));
     var at=c.Anchor+new Vector2(Mathf.Sin(time*c.Rate+c.Phase)*22,Mathf.Cos(time*c.Rate*.7f+c.Phase*1.3f)*14);
     LivingRect(at.x-1,at.y-1,2,2,new Color(.85f,1,.5f,glow),28002);LivingRect(at.x-2.5f,at.y-2.5f,5,5,new Color(.85f,1,.5f,glow*.25f),28002);
    }
    for(int i=0;i<butterflies;i++)
    {
     var c=critters[FireflyCount+i];c.Anchor=Rehome(c.Anchor+new Vector2(Mathf.Sin(time*.2f+c.Phase)*.25f,Mathf.Cos(time*.17f+c.Phase)*.2f),player);
     var at=c.Anchor+new Vector2(Mathf.Sin(time*c.Rate*1.4f+c.Phase)*30,Mathf.Sin(time*c.Rate*2.3f+c.Phase)*12);float flap=1+2*Mathf.Abs(Mathf.Sin(time*14*c.Rate+c.Phase));
     var colour=Color.HSVToRGB(c.Hue<.5f?.12f+c.Hue*.1f:.55f+c.Hue*.3f,.55f,1);LivingRect(at.x-flap,at.y-1.5f,flap,3,colour,20500);LivingRect(at.x,at.y-1.5f,flap,3,colour,20500);LivingRect(at.x-.5f,at.y-1.5f,1,3,new Color(.2f,.18f,.2f),20501);
    }
    for(int i=0;i<leaves;i++)
    {
     var c=critters[FireflyCount+ButterflyCount+i];float fall=(time*18*c.Rate+c.Phase*60)%760;
     var at=new Vector2(player.x-600+((c.Phase*190+i*120)%1200)+Mathf.Sin(time*1.3f*c.Rate+c.Phase)*18+fall*.25f,player.y-380+fall);
     var colour=c.Hue<.5f?new Color(.55f,.72f,.35f,.85f):new Color(.86f,.62f,.25f,.85f);bool turned=Mathf.Sin(time*3*c.Rate+c.Phase)>0;LivingRect(at.x-(turned?2:1),at.y-(turned?1:2),turned?4:2,turned?2:4,colour,20400);
    }
   }
   for(int i=livingUsed;i<livingPool.Count;i++)livingPool[i].enabled=false;
   if(fishRenderer!=null)fishRenderer.enabled=fishJumping;
   Fireflies=fireflies;Butterflies=butterflies;FallingLeaves=leaves;
  }
  /// <summary>Where a leaping fish is, a moment into its jump.</summary>
  public static Vector2 FishAt(Vector2 from,Vector2 to,double age){float progress=Mathf.Clamp01((float)(age/FishJumpTime));var at=Vector2.Lerp(from,to,progress);at.y-=Mathf.Sin(progress*Mathf.PI)*FishJumpHeight;return at;}
  void Splash(Vector2 at){Ring(at,16,new Color(1,1,1,.8f));Burst(at,new Color(.8f,.92f,1),5);OnSound("meer_plons");}
  bool StartFishJump()
  {
   var player=World.Position;int cx=Mathf.FloorToInt(player.x/32),cy=Mathf.FloorToInt(player.y/32);
   for(int attempt=0;attempt<12;attempt++)
   {
    int dx=UnityEngine.Random.Range(-GlintTilesX,GlintTilesX+1),dy=UnityEngine.Random.Range(-GlintTilesY,GlintTilesY+1);
    if(!waterCells.Contains(new HomeCell(cx+dx,cy+dy))||new Vector2(dx,dy).magnitude<=3)continue;
    fishFrom=new Vector2((cx+dx)*32+16,(cy+dy)*32+16);fishTo=fishFrom+new Vector2(UnityEngine.Random.Range(-28f,28f),UnityEngine.Random.Range(-8f,8f));fishAge=0;fishJumping=true;FishJumps++;Splash(fishFrom);return true;
   }
   return false;
  }
  void TickFish(double delta)
  {
   if(!waterSparkles){fishJumping=false;return;}
   if(fishJumping){fishAge+=delta;if(fishAge>=FishJumpTime){fishJumping=false;Splash(fishTo);}}
   else{nextFishJump-=delta;if(nextFishJump<=0){nextFishJump=UnityEngine.Random.Range(3f,8f);StartFishJump();}}
   if(!fishJumping)return;
   // The fish of the lake in style 2: icon 1 of icon:items_meer (16 px like the original, stored at 1x since 0.75), shown 24 world px large like the original.
   // The icon is only asked for once the art library is warm (asking a cold library would load every sheet at once inside this frame);
   // until then the original frame stands in, and the jumping fish switches to the icon as soon as the library is warm.
   bool artWarm=BlueMapMigration.Completion.PixelArtLibrary.Warm;
   if(fishRenderer!=null&&!fishIcon&&!fishIconAsked&&artWarm){UnityEngine.Object.Destroy(fishRenderer.gameObject);fishRenderer=null;}
   if(fishRenderer==null)
   {
    if(artWarm)fishIconAsked=true;var icon=artWarm?BlueMapMigration.Completion.PixelIcons.Sprite("items_meer",1):null;
    if(icon!=null&&fishSprite!=null&&!fishIcon){UnityEngine.Object.Destroy(fishSprite);fishSprite=null;}
    if(icon!=null&&fishSprite==null){var cell=icon.rect;fishSprite=Sprite.Create(icon.texture,cell,new Vector2(.5f,.5f),cell.width*32f/24f);fishSprite.hideFlags=HideFlags.HideAndDontSave;fishIcon=true;}
    var sheet=fishSprite==null?Catalog.GetSprite("image:assets/items_meer.png"):null;
    if(sheet!=null&&fishSprite==null){var source=sheet.textureRect;fishSprite=Sprite.Create(sheet.texture,new Rect(source.x+16,source.yMax-16,16,16),new Vector2(.5f,.5f),32*16f/24f);fishSprite.hideFlags=HideFlags.HideAndDontSave;fishIcon=false;}
    var node=new GameObject("leaping fish");node.transform.SetParent(livingRoot.transform,false);fishRenderer=node.AddComponent<SpriteRenderer>();fishRenderer.sprite=fishSprite??livingPixel;fishRenderer.sortingOrder=20600;
    if(fishSprite==null){fishRenderer.color=new Color(.75f,.85f,.95f);node.transform.localScale=new Vector3(10/32f,5/32f,1);}
   }
   var at=FoundationCoordinates.ToUnity(FishAt(fishFrom,fishTo,fishAge));fishRenderer.transform.position=new Vector3(at.x,at.y,0);
   fishRenderer.transform.rotation=Quaternion.Euler(0,0,-(float)(fishAge/FishJumpTime-.5)*1.8f*Mathf.Rad2Deg);
  }
  // ---- The wind of the ridge pass (regional_adventures.gd, "ridgepass"): two pennants and, while a gust comes and no rope is fixed, 22 streaks. ----
  public const int WindStreakCount=22;
  readonly List<SpriteRenderer> windPennants=new List<SpriteRenderer>(),windStreaks=new List<SpriteRenderer>();
  /// <summary>How many wind pennants and streaks of style 2 show now (ridge pass only).</summary>
  public int WindPennantsShown {get;private set;} public int WindStreaksShown {get;private set;}
  static readonly float[] PennantPoles={9.5f,18.5f};
  /// <summary>
  /// The pennants show the wind: frame 0 calm (blue, limp), 1-4 the warning (yellow) and 5-8 the gust (white), swaying in four steps
  /// like sin(time*18)*3; the streaks (frame 0 yellow, 1 white) blow while the wind is up and no rope is fixed. Part of the game, so drawn
  /// whatever the living-world setting, just above the shelter picture of the pass.
  /// </summary>
  void DrawWind()
  {
   WindPennantsShown=WindStreaksShown=0;
   bool ridge=livingRoot!=null&&Session?.Current!=null&&Session.Current.MapId=="ridgepass";
   var art=ridge?BlueMapMigration.Completion.PixelArtLibrary.Shared:null;
   IReadOnlyList<Sprite> pennant=null,streak=null;
   if(art!=null){if(!art.TryFrames("objects:ra_pennant",out pennant)||pennant.Count<9)pennant=null;if(!art.TryFrames("objects:ra_windstreak",out streak)||streak.Count<2)streak=null;}
   int phase=ridge?WindPhase:0;int order=ridge?(World.RoutePresentation?.CaptureOrder("/regional_adventures.gd",Mathf.RoundToInt(4.5f*32))??Mathf.RoundToInt(4.5f*32))+1:0;
   for(int i=0;i<PennantPoles.Length;i++)
   {
    if(pennant==null){if(i<windPennants.Count)windPennants[i].enabled=false;continue;}
    var renderer=WindRenderer(windPennants,i,"wind pennant");int sway=Mathf.FloorToInt((float)RegionTime*18f/(Mathf.PI/2f))&3;
    renderer.sprite=pennant[phase==0?0:1+(phase-1)*4+sway];renderer.sortingOrder=order;
    var at=FoundationCoordinates.ToUnity(new Vector2(PennantPoles[i]*32,4.5f*32));renderer.transform.position=new Vector3(at.x,at.y,0);WindPennantsShown++;
   }
   bool blowing=streak!=null&&phase>0&&!Gameplay.State.Flag("ra_rope");
   for(int i=0;i<WindStreakCount;i++)
   {
    if(!blowing){if(i<windStreaks.Count)windStreaks[i].enabled=false;continue;}
    var renderer=WindRenderer(windStreaks,i,"wind streak");renderer.sprite=streak[phase-1];renderer.sortingOrder=order+1;
    var source=new Vector2(10*32+Mathf.Repeat((float)RegionTime*140+i*39,256),5*32+Mathf.Repeat(i*17,64));
    var at=FoundationCoordinates.ToUnity(new Vector2(Mathf.Round(source.x),Mathf.Round(source.y)));renderer.transform.position=new Vector3(at.x,at.y,0);WindStreaksShown++;
   }
  }
  SpriteRenderer WindRenderer(List<SpriteRenderer> pool,int index,string name)
  {
   while(pool.Count<=index){var node=new GameObject(name);node.transform.SetParent(livingRoot.transform,false);var made=node.AddComponent<SpriteRenderer>();made.sharedMaterial=Catalog.straightMaterial;pool.Add(made);}
   var renderer=pool[index];renderer.enabled=true;return renderer;
  }
  /// <summary>Loading stage: places the small life of the current map now instead of on the first frame after arrival (same build as TickLiving).</summary>
  public System.Collections.IEnumerator BuildLivingStage(){if(Session?.Current!=null&&World!=null&&!ReferenceEquals(livingBuiltFor,Session.Current))BuildLiving();yield break;}
  void TickLiving(double delta)
  {
   if(Session?.Current==null||World==null)return;if(!ReferenceEquals(livingBuiltFor,Session.Current))BuildLiving();
   livingTime+=delta;DrawWind();if(!LivingWorldEnabled){if(livingUsed>0||fishJumping){fishJumping=false;DrawLiving(0,0,0);}return;}
   foreach(var print in footprints)print.Age+=delta;footprints.RemoveAll(print=>print.Age>=FootprintLife);
   // Footprints stay behind in snow and sand, one for every step.
   var feet=World.Position+new Vector2(0,12);float moved=Vector2.Distance(feet,lastFootAt);
   if(moved>48)lastFootAt=feet;
   else if(moved>=FootprintStep&&outdoor&&(weather=="snow"||weather=="heat")&&!Gameplay.State.InputLocked)
   {
    var along=(feet-lastFootAt).normalized;var side=new Vector2(-along.y,along.x)*(footLeft?3:-3);footLeft=!footLeft;lastFootAt=feet;
    footprints.Add(new Footprint{At=feet+side});if(footprints.Count>FootprintLimit)footprints.RemoveAt(0);
   }
   else if(moved>=FootprintStep)lastFootAt=feet;
   LifeFor(outdoor,weather,LightNeed,RainLevel,forestMap,out bool fireflies,out bool butterflies,out bool leaves);
   TickFish(delta);DrawLiving(fireflies?FireflyCount:0,butterflies?ButterflyCount:0,leaves?LeafCount:0);
  }
 }
}
