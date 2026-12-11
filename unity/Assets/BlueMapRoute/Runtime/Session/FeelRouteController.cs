using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Combat;
using BlueMapMigration.Completion;
using BlueMapMigration.Foundation;
using UnityEngine;
using UnityEngine.InputSystem;
namespace BlueMapMigration.Route
{
 /// <summary>
 /// How a hit feels: sparks and shock rings as in scripts/entities/fx.gd, a camera that looks a little ahead of
 /// where you walk, and a short rumble in the controller. Decoration only; it changes no rule of the game.
 /// </summary>
 public sealed partial class RouteWorldController
 {
  public const float CameraLeadPixels=30,CameraLeadRate=3;public const double BurstLife=.6,RingLife=.4;
  sealed class Spark{public Vector2 At,Velocity;public float Size;}
  sealed class Effect{public bool Ring;public Vector2 At;public Color Colour;public double Age,Life;public float Radius;public List<Spark> Sparks;}
  bool? feelEffectsEnabled;
  /// <summary>Automated proofs of earlier phases compare plain pictures; they keep these effects off unless they ask for them.</summary>
  public bool FeelEffectsEnabled{get=>feelEffectsEnabled??!Automated;set{feelEffectsEnabled=value;if(!value){effects.Clear();CameraLead=Vector2.zero;if(World!=null)World.CameraLead=Vector2.zero;StopRumble();DrawEffects();}}}
  public int ActiveEffects=>effects.Count;public int BurstsStarted {get;private set;} public int RingsStarted {get;private set;}
  public Vector2 CameraLead {get;private set;} public float RumbleStrength {get;private set;} public double RumbleTime {get;private set;}
  readonly List<Effect> effects=new List<Effect>();GameObject fxRoot;Sprite fxPixel;readonly List<SpriteRenderer> fxPool=new List<SpriteRenderer>();int fxUsed;float rumbleLow;
  void ClearFeel(){effects.Clear();if(fxRoot!=null)UnityEngine.Object.Destroy(fxRoot);fxRoot=null;fxPool.Clear();fxUsed=0;CameraLead=Vector2.zero;if(World!=null)World.CameraLead=Vector2.zero;StopRumble();}
  /// <summary>Small squares flying apart and slowing down, fading in six tenths of a second.</summary>
  public void Burst(Vector2 at,Color colour,int amount)
  {
   if(!Running||!FeelEffectsEnabled||!GameSettings.Sparks||amount<=0)return;var sparks=new List<Spark>(amount);
   for(int i=0;i<amount;i++){float angle=UnityEngine.Random.value*Mathf.PI*2,speed=Mathf.Lerp(30,110,UnityEngine.Random.value);sparks.Add(new Spark{Velocity=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*speed,Size=Mathf.Lerp(1.5f,3.5f,UnityEngine.Random.value)});}
   effects.Add(new Effect{At=at,Colour=colour,Life=BurstLife,Sparks=sparks});BurstsStarted++;
  }
  /// <summary>A shock ring growing to its radius in four tenths of a second.</summary>
  public void Ring(Vector2 at,float radius,Color colour){if(!Running||!FeelEffectsEnabled||!GameSettings.Sparks||radius<=0)return;effects.Add(new Effect{Ring=true,At=at,Colour=colour,Life=RingLife,Radius=radius});RingsStarted++;}
  static Color DeathColour(FoundationValue data)
  {
   if(data!=null&&data.TryGet("death_color",out var value)&&value.Kind=="array"&&value.Items.Count>=3)return new Color((float)value.Items[0].AsDouble(),(float)value.Items[1].AsDouble(),(float)value.Items[2].AsDouble(),1);
   return new Color(.7f,1,.7f,1);
  }
  /// <summary>An enemy is hit: five white sparks and a light tick in the controller.</summary>
  public void OnEnemyHit(Vector2 at){Burst(at,Color.white,5);Rumble(.12f,.3f,.08);}
  /// <summary>An enemy falls: sixteen sparks in its own colour.</summary>
  public void OnEnemyFell(Vector2 at,Color colour){Burst(at,colour,16);Rumble(.3f,.45f,.14);}
  /// <summary>You are hurt: a firmer rumble, longer when it costs more.</summary>
  public void OnPlayerHurt(int applied){if(applied>0)Rumble(.55f,.75f,Math.Min(.3,.14+.04*applied));}
  /// <summary>Something is picked up: eight warm sparks.</summary>
  public void OnPickedUp(Vector2 at){Burst(at,new Color(1,.95f,.6f),8);}
  void FeelHit(EncounterActor actor,int damage){OnEnemyHit(actor.Position);}
  void FeelEnemyDied(EncounterActor actor){OnEnemyFell(actor.Position,DeathColour(actor.Data));}
  void FeelPlayerDamaged(CombatDamage damage){OnPlayerHurt(damage.Applied);}
  void Rumble(float low,float high,double seconds)
  {
   if(!FeelEffectsEnabled||!GameSettings.Rumble)return;rumbleLow=Math.Max(rumbleLow,low);RumbleStrength=Math.Max(RumbleStrength,high);RumbleTime=Math.Max(RumbleTime,seconds);ApplyRumble(rumbleLow,RumbleStrength);
  }
  // Only a real controller in ordinary play is touched; automated runs use virtual devices.
  Gamepad RumblePad=>Automated||World==null||!ControllerActive?null:InputSystem.GetDeviceById(World.InputSource.ControllerDeviceId) as Gamepad;
  void ApplyRumble(float low,float high){var pad=RumblePad;if(pad!=null)pad.SetMotorSpeeds(low,high);}
  void StopRumble(){if(RumbleTime>0||RumbleStrength>0)ApplyRumble(0,0);RumbleTime=0;RumbleStrength=0;rumbleLow=0;}
  /// <summary>The camera drifts toward a point a little ahead of where you walk and settles back when you stand still.</summary>
  public static Vector2 LeadToward(Vector2 current,Vector2 velocity,double delta)
  {
   Vector2 target=velocity.sqrMagnitude>1?velocity.normalized*CameraLeadPixels:Vector2.zero;
   return Vector2.Lerp(current,target,Mathf.Clamp01((float)(CameraLeadRate*delta)));
  }
  void FxRect(float x,float y,float size,Color colour)
  {
   // In the new look a spark is a square of whole pixels on the 32 grid, in a colour of the palette; it does not fade but goes out.
   if(PixelPictureActive){if(colour.a<.2f)return;colour=PixelLines.Snap(colour);size=Mathf.Max(1,Mathf.Round(size));x=Mathf.Round(x-size/2)+size/2;y=Mathf.Round(y-size/2)+size/2;}
   SpriteRenderer renderer;
   if(fxUsed<fxPool.Count)renderer=fxPool[fxUsed];
   else{var node=new GameObject("spark");node.transform.SetParent(fxRoot.transform,false);renderer=node.AddComponent<SpriteRenderer>();renderer.sprite=fxPixel;renderer.sortingOrder=21000;fxPool.Add(renderer);}
   fxUsed++;renderer.enabled=true;renderer.color=colour;var centre=FoundationCoordinates.ToUnity(new Vector2(x,y));renderer.transform.position=new Vector3(centre.x,centre.y,0);renderer.transform.localScale=new Vector3(size/32f,size/32f,1);
  }
  void DrawEffects()
  {
   fxUsed=0;
   if(effects.Count>0)
   {
    if(fxRoot==null){fxRoot=new GameObject("Hit effects");fxRoot.transform.SetParent(World.transform,false);}
    if(fxPixel==null){var texture=new Texture2D(1,1,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,hideFlags=HideFlags.HideAndDontSave};texture.SetPixel(0,0,Color.white);texture.Apply(false,true);fxPixel=Sprite.Create(texture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);fxPixel.hideFlags=HideFlags.HideAndDontSave;}
    foreach(var effect in effects)
    {
     float fade=Mathf.Clamp01(1-(float)(effect.Age/effect.Life));var colour=effect.Colour;
     if(!effect.Ring){colour.a*=fade;foreach(var spark in effect.Sparks)FxRect(effect.At.x+spark.At.x,effect.At.y+spark.At.y,spark.Size*(.5f+fade*.5f),colour);continue;}
     float radius=effect.Radius*(float)(effect.Age/effect.Life);
     for(int i=0;i<28;i++){float angle=i/28f*Mathf.PI*2;FxRect(effect.At.x+Mathf.Cos(angle)*radius,effect.At.y+Mathf.Sin(angle)*radius,3,new Color(colour.r,colour.g,colour.b,colour.a*fade*.8f));}
     for(int i=0;i<14;i++){float angle=i/14f*Mathf.PI*2;FxRect(effect.At.x+Mathf.Cos(angle)*radius*.8f,effect.At.y+Mathf.Sin(angle)*radius*.8f,2,new Color(colour.r,colour.g,colour.b,colour.a*fade*.4f));}
    }
   }
   for(int i=fxUsed;i<fxPool.Count;i++)fxPool[i].enabled=false;
  }
  void TickFeel(double delta)
  {
   if(World==null)return;
   if(!FeelEffectsEnabled){if(World.CameraLead!=Vector2.zero)World.CameraLead=Vector2.zero;return;}
   foreach(var effect in effects)
   {
    effect.Age+=delta;if(effect.Ring)continue;
    foreach(var spark in effect.Sparks){spark.Velocity*=Mathf.Max(0,1-3*(float)delta);spark.At+=spark.Velocity*(float)delta;}
   }
   effects.RemoveAll(effect=>effect.Age>=effect.Life);DrawEffects();
   bool still=Gameplay.State.InputLocked||Modal!="";CameraLead=LeadToward(CameraLead,still||!GameSettings.CameraLead?Vector2.zero:World.Motor.Velocity,delta);World.CameraLead=CameraLead;
   if(RumbleTime>0){RumbleTime-=delta;if(RumbleTime<=0||still)StopRumble();}
  }
 }
}
