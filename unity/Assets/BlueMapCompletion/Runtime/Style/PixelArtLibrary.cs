using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The drawings of the new look: ordinary PNG sprite sheets in Resources/BlueMapPixelArt with one list (index.json)
 /// that names the frames. A sheet can be replaced by hand-made art without touching code, as long as the frame
 /// size stays the same. The original Godot drawings are never changed; this is a layer of the Unity version.
 /// </summary>
 public sealed class PixelArtLibrary
 {
  [Serializable] sealed class Index{public int pixelsPerUnit=64;public Sheet[] sheets=new Sheet[0];}
  [Serializable] sealed class Sheet{public string id="",file="";public int x=0,y=0,width=0,height=0,frames=1;public float pivotX=.5f,pivotY=0;}
  public const string Folder="BlueMapPixelArt/";
  readonly Dictionary<string,Sprite[]> sheets=new Dictionary<string,Sprite[]>(StringComparer.Ordinal);
  static PixelArtLibrary shared;
  public static PixelArtLibrary Shared=>shared??(shared=new PixelArtLibrary());
  public int Sheets=>sheets.Count;public int Sprites {get;private set;}
  /// <summary>True when every sheet is shown pixel for pixel: no smoothing and no smaller copies.</summary>
  public bool Crisp {get;private set;}=true;
  PixelArtLibrary()
  {
   var list=Resources.Load<TextAsset>(Folder+"index");if(list==null)return;
   var index=JsonUtility.FromJson<Index>(list.text);if(index?.sheets==null)return;
   foreach(var sheet in index.sheets)
   {
    var texture=Resources.Load<Texture2D>(Folder+sheet.file);
    if(texture==null){var sprite=Resources.Load<Sprite>(Folder+sheet.file);if(sprite!=null)texture=sprite.texture;}
    if(texture==null){var found=Resources.LoadAll(Folder+sheet.file);throw new InvalidDataException("Pixel art sheet is missing: "+sheet.file+" (found "+found.Length+": "+string.Join(",",Array.ConvertAll(found,item=>item==null?"null":item.GetType().Name))+")");}
    if(string.IsNullOrEmpty(sheet.id)||sheets.ContainsKey(sheet.id)||sheet.frames<1||sheet.width<1||sheet.height<1||sheet.x<0||sheet.y<0||sheet.x+sheet.width*sheet.frames>texture.width||sheet.y+sheet.height>texture.height)
     throw new InvalidDataException("Pixel art sheet does not fit its picture: "+sheet.id);
    Crisp&=texture.filterMode==FilterMode.Point&&texture.mipmapCount==1;
    var frames=new Sprite[sheet.frames];
    for(int i=0;i<frames.Length;i++)
    {
     frames[i]=Sprite.Create(texture,new Rect(sheet.x+i*sheet.width,texture.height-sheet.y-sheet.height,sheet.width,sheet.height),new Vector2(sheet.pivotX,sheet.pivotY),index.pixelsPerUnit,0,SpriteMeshType.FullRect);
     frames[i].name=sheet.id+":"+i;
    }
    sheets.Add(sheet.id,frames);Sprites+=frames.Length;
   }
  }
  public bool TryFrames(string id,out IReadOnlyList<Sprite> frames)
  {
   bool found=sheets.TryGetValue(id,out var known);frames=known;return found;
  }
 }
}
