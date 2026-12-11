using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The drawings of the new look: ordinary PNG sprite sheets in Resources/BlueMapPixelArt with one list (index.json)
 /// that names the frames. Every sheet is stored at 1x, 32 pixels per unit like the original tiles (style 2 draws 32 per tile;
 /// until 0.74 most sheets were stored twice as large at 64, see restore_1x.py of phase 79). A sheet can be replaced by hand-made art without touching code, as long as the frame
 /// size stays the same. The original Godot drawings are never changed; this is a layer of the Unity version.
 /// Loading: Shared loads whatever is still missing in place (probes and the synchronous APIs). WarmupAsync loads the same
 /// list one picture file per frame for the loading screen and the idle title screen; both drive the same steps, so the
 /// result (Sheets, Sprites, Packed, Crisp, TryFrames) is identical whichever way the library was filled.
 /// </summary>
 public sealed class PixelArtLibrary
 {
  [Serializable] sealed class Index{public int pixelsPerUnit=32;public Sheet[] sheets=new Sheet[0];}
  [Serializable] sealed class Sheet{public string id="",file="";public int x=0,y=0,width=0,height=0,frames=1,pixelsPerUnit=0;public float pivotX=.5f,pivotY=0;}
  public const string Folder="BlueMapPixelArt/";
  /// <summary>Sheets whose pixels code reads back (PixelTerrain copies the ground squares with GetPixels32): their files stay readable.
  /// Every other packed picture drops its CPU copy after the upload, which halves the memory of the decoded art.</summary>
  public const string ReadablePrefix="terrain:";
  readonly Dictionary<string,Sprite[]> sheets=new Dictionary<string,Sprite[]>(StringComparer.Ordinal);
  static PixelArtLibrary instance;
  /// <summary>The library, loaded completely; a warm-up still under way is finished in place.</summary>
  public static PixelArtLibrary Shared
  {
   get
   {
    var art=instance??(instance=new PixelArtLibrary());
    if(art.done)return art;
    try{while(!art.done)art.Step();}catch{Discard(art);throw;}
    return art;
   }
  }
  /// <summary>True once every sheet is loaded (by Shared or by WarmupAsync).</summary>
  public static bool Warm=>instance!=null&&instance.done;
  /// <summary>How far loading got, 0..1, by picture files decoded; 1 once warm.</summary>
  public static float WarmupProgress=>instance==null?0:instance.Progress;
  public int Sheets=>sheets.Count;public int Sprites {get;private set;}
  // One texture per picture file, however many sheets point into it: each file is looked up and decoded once.
  readonly Dictionary<string,Texture2D> files=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
  readonly HashSet<Texture> pictures=new HashSet<Texture>();
  /// <summary>True when this texture is one of the picture files of the loaded library (whatever sprite was cut from it).</summary>
  public static bool Holds(Texture texture)=>texture!=null&&instance!=null&&instance.pictures.Contains(texture);
  readonly List<UnityEngine.Object> made=new List<UnityEngine.Object>();
  readonly HashSet<string> readable=new HashSet<string>(StringComparer.Ordinal);
  readonly Index index;readonly int fileCount;int next;bool done;
  /// <summary>How many pictures were shipped as PNG data and decoded when the game started.</summary>
  public int Packed {get;private set;}
  /// <summary>True when every sheet is shown pixel for pixel: no smoothing and no smaller copies.</summary>
  public bool Crisp {get;private set;}=true;
  float Progress=>done?1:fileCount==0?0:Math.Min(.99f,(float)files.Count/fileCount);
  PixelArtLibrary()
  {
   var list=Resources.Load<TextAsset>(Folder+"index");if(list==null){done=true;return;}
   index=JsonUtility.FromJson<Index>(list.text);if(index?.sheets==null){done=true;return;}
   var seen=new HashSet<string>(StringComparer.Ordinal);
   foreach(var sheet in index.sheets)
   {
    if(sheet==null)continue;seen.Add(sheet.file??"");
    if(sheet.id!=null&&sheet.id.StartsWith(ReadablePrefix,StringComparison.Ordinal))readable.Add(sheet.file??"");
   }
   fileCount=seen.Count;done=index.sheets.Length==0;
  }
  /// <summary>Loads one sheet of the list; true when that needed a new picture file (the expensive part).</summary>
  bool Step()
  {
   var sheet=index.sheets[next];bool fresh=!files.TryGetValue(sheet.file,out var texture);
   if(fresh){texture=Picture(sheet.file);files.Add(sheet.file,texture);pictures.Add(texture);}
   if(string.IsNullOrEmpty(sheet.id)||sheets.ContainsKey(sheet.id)||sheet.frames<1||sheet.width<1||sheet.height<1||sheet.x<0||sheet.y<0||sheet.x+sheet.width*sheet.frames>texture.width||sheet.y+sheet.height>texture.height)
    throw new InvalidDataException("Pixel art sheet does not fit its picture: "+sheet.id);
   Crisp&=texture.filterMode==FilterMode.Point&&texture.mipmapCount==1;
   var frames=new Sprite[sheet.frames];
   for(int i=0;i<frames.Length;i++)
   {
    frames[i]=Sprite.Create(texture,new Rect(sheet.x+i*sheet.width,texture.height-sheet.y-sheet.height,sheet.width,sheet.height),new Vector2(sheet.pivotX,sheet.pivotY),sheet.pixelsPerUnit>0?sheet.pixelsPerUnit:index.pixelsPerUnit,0,SpriteMeshType.FullRect);
    frames[i].name=sheet.id+":"+i;made.Add(frames[i]);
   }
   sheets.Add(sheet.id,frames);Sprites+=frames.Length;
   if(++next>=index.sheets.Length)done=true;
   return fresh;
  }
  /// <summary>The picture of one file: an imported texture or sprite, or PNG data (the PNG file with the ending .bytes).</summary>
  Texture2D Picture(string file)
  {
   var texture=Resources.Load<Texture2D>(Folder+file);
   if(texture==null){var sprite=Resources.Load<Sprite>(Folder+file);if(sprite!=null)texture=sprite.texture;}
   // A large picture can be shipped as PNG data: it then takes its packed size in the game instead of its unpacked size.
   if(texture==null)
   {
    var data=Resources.Load<TextAsset>(Folder+file);
    if(data!=null)
    {
     texture=new Texture2D(2,2,TextureFormat.RGBA32,false){name=file,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};made.Add(texture);
     if(!ImageConversion.LoadImage(texture,data.bytes,!readable.Contains(file)))throw new InvalidDataException("Pixel art data is not a picture: "+file);
     texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;Packed++;
    }
   }
   if(texture==null){var found=Resources.LoadAll(Folder+file);throw new InvalidDataException("Pixel art sheet is missing: "+file+" (found "+found.Length+": "+string.Join(",",Array.ConvertAll(found,item=>item==null?"null":item.GetType().Name))+")");}
   return texture;
  }
  // A load that failed is thrown away whole, so the next attempt starts again from the list (as before, when the constructor threw).
  static void Discard(PixelArtLibrary art)
  {
   if(instance==art)instance=null;art.done=true;
   foreach(var item in art.made)if(item!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(item);else UnityEngine.Object.DestroyImmediate(item);}
   art.made.Clear();
  }
  /// <summary>
  /// Fills the library over several frames: after every new picture file (or after budgetMilliseconds of cheap sheets) it
  /// yields its progress as a float 0..1, which the loading stages read as "progress, then a frame" and a plain
  /// StartCoroutine reads as "next frame". progress (optional) hears the same values, for a title screen that warms up while idle.
  /// Safe to start twice or to mix with Shared: all drive one shared list, and whatever is done is never done again.
  /// Errors are thrown from MoveNext, exactly as Shared would throw them.
  /// </summary>
  public static IEnumerator WarmupAsync(Action<float> progress=null,double budgetMilliseconds=6)
  {
   var clock=Stopwatch.StartNew();
   while(true)
   {
    var art=instance??(instance=new PixelArtLibrary());
    if(art.done)break;
    bool fresh;try{fresh=art.Step();}catch{Discard(art);throw;}
    if(art.done)break;
    if(fresh||clock.Elapsed.TotalMilliseconds>=budgetMilliseconds)
    {
     float fraction=art.Progress;progress?.Invoke(fraction);
     yield return fraction;
     clock.Restart();
    }
   }
   progress?.Invoke(1f);
  }
  public bool TryFrames(string id,out IReadOnlyList<Sprite> frames)
  {
   bool found=sheets.TryGetValue(id,out var known);frames=known;return found;
  }
 }
}
