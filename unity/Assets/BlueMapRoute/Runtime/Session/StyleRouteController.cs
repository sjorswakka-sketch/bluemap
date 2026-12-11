using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using UnityEngine;
namespace BlueMapMigration.Route
{
 /// <summary>
 /// The look the player chose on 3 December 2026: the "warm story" picture (warm highlights, cool shadows, a soft
 /// glow and darker corners) with a thin dark line around the player, residents and enemies only.
 /// Decoration only; menus and the HUD are drawn after it and stay plain.
 /// </summary>
 public sealed partial class RouteWorldController
 {
  bool? styleEnabled;
  /// <summary>Automated proofs of earlier phases compare plain pictures; they keep the look off unless they ask for it.</summary>
  public bool StyleEnabled{get=>styleEnabled??!Automated;set{styleEnabled=value;ApplyStyle();}}
  public bool WarmStoryActive=>warmStory!=null&&warmStory.Active;public bool WarmStoryReady=>warmStory!=null&&warmStory.Ready;public int WarmStoryApplied=>warmStory==null?0:warmStory.Applied;
  /// <summary>Step 1 of the new pixel-art look: one drawn pixel covers a whole number of screen pixels.</summary>
  public bool PixelPictureActive=>World!=null&&World.PixelViewHeight>0;public int PixelScale {get;private set;}
  /// <summary>Step 2 of the new pixel-art look: the new ground laid over the original tiles, or null while it is off.</summary>
  public PixelTerrain.Result PixelGround=>World==null?null:World.PixelGround;
  /// <summary>Step 3: how many trees show the drawing of the new look right now.</summary>
  public int PixelTrees=>World==null?0:World.PixelTrees;
  /// <summary>How many loose drawings (landmarks, lanterns, signs) show the picture of the new look right now.</summary>
  public int PixelLoose=>World==null||World.RoutePresentation==null?0:World.RoutePresentation.PixelLoose;
  /// <summary>The sheet of the new hero shown right now; empty while the original hero is shown.</summary>
  public string PixelHero=>World==null?"":World.PixelHero;
  public bool OutlinesActive=>FigureOutline.Enabled;public int OutlinedFigures=>outlined.Count(row=>row.Value!=null);
  public int OutlineCopiesShown=>outlined.Values.Where(outline=>outline!=null).Sum(outline=>outline.Visible);
  WarmStoryEffect warmStory;readonly Dictionary<GameObject,FigureOutline> outlined=new Dictionary<GameObject,FigureOutline>();double outlineSearch;
  // Enemy bodies already outlined, by combat address: a living outlined body is not searched for again by name.
  readonly Dictionary<string,GameObject> outlinedBodies=new Dictionary<string,GameObject>(StringComparer.Ordinal);readonly List<GameObject> outlineGone=new List<GameObject>();readonly List<string> outlineGoneBodies=new List<string>();
  void ApplyStyle()
  {
   if(Camera==null)return;
   if(World!=null)
   {
    if(StyleEnabled&&GameSettings.PixelArt){var plan=PixelPicture.For(Screen.width,Screen.height);PixelScale=plan.Scale;World.PixelViewHeight=plan.SourceViewHeight;}
    else{PixelScale=0;World.PixelViewHeight=0;}
    World.SyncPixelGround();
   }
   bool warm=StyleEnabled&&GameSettings.Get("warm_style");FigureOutline.Enabled=StyleEnabled&&GameSettings.Get("outlines");
   // The camera is left completely alone until the look is wanted, so plain pictures stay exactly as they were.
   if(warmStory==null){if(!warm)return;warmStory=Camera.GetComponent<WarmStoryEffect>();if(warmStory==null)warmStory=Camera.gameObject.AddComponent<WarmStoryEffect>();}
   warmStory.Active=warm;warmStory.enabled=warm;
  }
  void ClearStyle(){PixelScale=0;if(World!=null){World.PixelViewHeight=0;World.SyncPixelGround();}if(warmStory!=null){warmStory.Active=false;warmStory.enabled=false;}FigureOutline.Enabled=false;outlined.Clear();outlinedBodies.Clear();outlineSearch=0;}
  void Outline(GameObject figure,bool ownOnly)
  {
   if(figure==null||outlined.ContainsKey(figure))return;var outline=figure.GetComponent<FigureOutline>();if(outline==null)outline=figure.AddComponent<FigureOutline>();outline.OwnOnly=ownOnly;outlined.Add(figure,outline);
  }
  void TickStyle(double delta)
  {
   if(World==null||Session?.Current==null)return;ApplyStyle();
   outlineSearch-=delta;if(!FigureOutline.Enabled||outlineSearch>0)return;outlineSearch=.5;
   outlineGone.Clear();foreach(var row in outlined)if(row.Key==null)outlineGone.Add(row.Key);foreach(var gone in outlineGone)outlined.Remove(gone);
   if(outlineGone.Count>0){outlineGoneBodies.Clear();foreach(var row in outlinedBodies)if(row.Value==null)outlineGoneBodies.Add(row.Key);foreach(var key in outlineGoneBodies)outlinedBodies.Remove(key);outlineGoneBodies.Clear();}outlineGone.Clear();
   // The player (all layers as one figure), residents and walking people, and every enemy.
   Outline(World.FigureVisual,false);
   if(World.RoutePresentation!=null)foreach(var figure in World.RoutePresentation.FigureObjects())Outline(figure,true);
   if(Encounter!=null)
   {
    var actors=Encounter.Actors;
    for(int i=0;i<actors.Count;i++)
    {
     string address=actors[i].Address;if(address!=null&&outlinedBodies.TryGetValue(address,out var known)&&known!=null&&known.activeInHierarchy&&outlined.ContainsKey(known))continue;
     var body=GameObject.Find("Original combat "+address);if(body!=null){Outline(body,true);if(address!=null)outlinedBodies[address]=body;}
    }
   }
  }
 }
}
