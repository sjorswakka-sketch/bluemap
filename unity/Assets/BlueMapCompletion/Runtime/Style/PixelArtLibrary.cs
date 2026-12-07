using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The drawings of the new look: ordinary PNG sprite sheets in Resources/BlueMapPixelArt with one list (index.json)
 /// that names the frames. A sheet may set its own pixelsPerUnit (style 2 draws 32 per tile). A sheet can be replaced by hand-made art without touching code, as long as the frame
 /// size stays the same. The original Godot drawings are never changed; this is a layer of the Unity version.
 /// </summary>
 public sealed class PixelArtLibrary
 {
  [Serializable] sealed class Index{public int pixelsPerUnit=64;public Sheet[] sheets=new Sheet[0];}
  [Serializable] sealed class Sheet{public string id="",file="";public int x=0,y=0,width=0,height=0,frames=1,pixelsPerUnit=0;public float pivotX=.5f,pivotY=0;}
  public const string Folder="BlueMapPixelArt/";
  readonly Dictionary<string,Sprite[]> sheets=new Dictionary<string,Sprite[]>(StringComparer.Ordinal);
  static PixelArtLibrary shared;
  public static PixelArtLibrary Shared=>shared??(shared=new PixelArtLibrary());
  public int Sheets=>sheets.Count;public int Sprites {get;private set;}
  readonly Dictionary<string,Texture2D> packed=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
  /// <summary>How many pictures were shipped as PNG data and decoded when the game started.</summary>
  public int Packed {get;private set;}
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
    // A large picture can be shipped as PNG data (the PNG file with the ending .bytes): it then takes its packed size in the game instead of its unpacked size.
    if(texture==null&&!packed.TryGetValue(sheet.file,out texture))
    {
     var data=Resources.Load<TextAsset>(Folder+sheet.file);
     if(data!=null)
     {
      texture=new Texture2D(2,2,TextureFormat.RGBA32,false){name=sheet.file,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
      if(!ImageConversion.LoadImage(texture,data.bytes,false))throw new InvalidDataException("Pixel art data is not a picture: "+sheet.file);
      texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;packed.Add(sheet.file,texture);Packed++;
     }
    }
    if(texture==null){var found=Resources.LoadAll(Folder+sheet.file);throw new InvalidDataException("Pixel art sheet is missing: "+sheet.file+" (found "+found.Length+": "+string.Join(",",Array.ConvertAll(found,item=>item==null?"null":item.GetType().Name))+")");}
    if(string.IsNullOrEmpty(sheet.id)||sheets.ContainsKey(sheet.id)||sheet.frames<1||sheet.width<1||sheet.height<1||sheet.x<0||sheet.y<0||sheet.x+sheet.width*sheet.frames>texture.width||sheet.y+sheet.height>texture.height)
     throw new InvalidDataException("Pixel art sheet does not fit its picture: "+sheet.id);
    Crisp&=texture.filterMode==FilterMode.Point&&texture.mipmapCount==1;
    var frames=new Sprite[sheet.frames];
    for(int i=0;i<frames.Length;i++)
    {
     frames[i]=Sprite.Create(texture,new Rect(sheet.x+i*sheet.width,texture.height-sheet.y-sheet.height,sheet.width,sheet.height),new Vector2(sheet.pivotX,sheet.pivotY),sheet.pixelsPerUnit>0?sheet.pixelsPerUnit:index.pixelsPerUnit,0,SpriteMeshType.FullRect);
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
