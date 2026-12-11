using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// A thin dark line around a figure: four dark copies of its picture, one pixel up, down, left and right, drawn
 /// just behind it. For a figure made of layers the copies sit behind the lowest layer, so no line shows inside.
 /// Part of style 2 since 0.75: there is no setting for it.
 /// </summary>
 public sealed class FigureOutline : MonoBehaviour
 {
  /// <summary>True while an adventure runs (the route sets it on every tick); only the end of an adventure sets it off, and then no copy is drawn.</summary>
  public static bool Enabled;
  public static readonly Color Ink=new Color(.08f,.07f,.12f,.7f);
  const string CopyName="outline";
  static readonly Vector2[] Offsets={new Vector2(1,0),new Vector2(-1,0),new Vector2(0,1),new Vector2(0,-1)};
  /// <summary>Only the picture on this object itself, not those of its children (a resident's tools and steam stay plain).</summary>
  public bool OwnOnly;
  public int Visible {get;private set;}
  /// <summary>Sheets of style 2 drawn at 32 pixels per tile, like the originals, but with their own lines: the hero's wardrobe and the fixed hero,
  /// the villagers, and every picture file of 0.75 (the memory residents and their tools, supper, home, garden, yard, coast stamps and the rest).
  /// Since the restore to 1x (0.75) every picture file of the art library is at 32 per tile too; OwnLines knows those by their texture.</summary>
  public static readonly HashSet<string> OwnLineSheets=new HashSet<string>{"hero-wardrobe","hero","people","people-memory","supper","home","garden","yard","coast-stamps","objects-clean","loose-clean","grass-region"};
  /// <summary>True for a picture of the new look: any picture of the art library (all style 2, stored at 1x since 0.75), a sheet named in
  /// OwnLineSheets (the hero's wardrobe is made in the game), or a picture at 64 pixels per tile or more (the retained pixel_ sheets of the
  /// original drawn twice as large, and the creatures, shown at twice the density).</summary>
  public static bool OwnLines(Sprite sprite)=>sprite.pixelsPerUnit>=64||(sprite.texture!=null&&(PixelArtLibrary.Holds(sprite.texture)||OwnLineSheets.Contains(sprite.texture.name)));
  readonly List<SpriteRenderer> sources=new List<SpriteRenderer>();readonly Dictionary<SpriteRenderer,SpriteRenderer[]> copies=new Dictionary<SpriteRenderer,SpriteRenderer[]>();int refreshIn;
  void Refresh()
  {
   sources.Clear();
   if(OwnOnly){var own=GetComponent<SpriteRenderer>();if(own!=null)sources.Add(own);}
   else foreach(var renderer in GetComponentsInChildren<SpriteRenderer>(true))if(renderer.gameObject.name!=CopyName)sources.Add(renderer);
  }
  SpriteRenderer[] CopiesOf(SpriteRenderer source)
  {
   if(copies.TryGetValue(source,out var known))return known;var made=new SpriteRenderer[Offsets.Length];
   for(int i=0;i<made.Length;i++){var node=new GameObject(CopyName);node.transform.SetParent(source.transform,false);made[i]=node.AddComponent<SpriteRenderer>();made[i].enabled=false;}
   copies.Add(source,made);return made;
  }
  void LateUpdate()
  {
   if(refreshIn--<=0){Refresh();refreshIn=30;}
   int lowest=int.MaxValue,shown=0;
   foreach(var source in sources)if(source!=null&&source.enabled&&source.gameObject.activeInHierarchy&&source.sprite!=null)lowest=Mathf.Min(lowest,source.sortingOrder);
   foreach(var source in sources)
   {
    if(source==null)continue;var made=CopiesOf(source);
    // A picture of the new look carries its own coloured lines and gets no dark copies.
    bool show=Enabled&&source.enabled&&source.gameObject.activeInHierarchy&&source.sprite!=null&&source.color.a>.5f&&!OwnLines(source.sprite);
    var scale=source.transform.lossyScale;float unitX=1f/32f/Mathf.Max(.0001f,Mathf.Abs(scale.x)),unitY=1f/32f/Mathf.Max(.0001f,Mathf.Abs(scale.y));
    for(int i=0;i<made.Length;i++)
    {
     var copy=made[i];copy.enabled=show;if(!show)continue;
     copy.sprite=source.sprite;copy.flipX=source.flipX;copy.flipY=source.flipY;copy.sharedMaterial=source.sharedMaterial;copy.sortingLayerID=source.sortingLayerID;copy.sortingOrder=lowest-1;
     copy.color=new Color(Ink.r,Ink.g,Ink.b,Ink.a*source.color.a);copy.transform.localPosition=new Vector3(Offsets[i].x*unitX,Offsets[i].y*unitY,0);copy.transform.localRotation=Quaternion.identity;copy.transform.localScale=Vector3.one;shown++;
    }
   }
   Visible=shown;
  }
 }
}
