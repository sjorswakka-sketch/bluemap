using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Farm
{
 /// <summary>
 /// The garden's overlay marks: the aim corners of the hoe and the water overview. They are interface marks, painted here once
 /// and kept as small sprites. Since 0.75 the soil, channels, crops, fertilizer and wild flowers are style-2 pictures (garden:*
 /// in the pixel-art library) drawn by the route; their old painted versions are gone.
 /// </summary>
 public static class GardenArt
 {
  static readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
  public static int Painted=>sprites.Count;
  sealed class Canvas
  {
   public readonly Color32[] Pixels=new Color32[32*32];
   public void Set(int x,int y,Color c){if(x<0||y<0||x>=32||y>=32)return;int i=(31-y)*32+x;Color under=Pixels[i];float a=c.a+under.a*(1-c.a);Pixels[i]=a<=0?new Color(0,0,0,0):new Color((c.r*c.a+under.r*under.a*(1-c.a))/a,(c.g*c.a+under.g*under.a*(1-c.a))/a,(c.b*c.a+under.b*under.a*(1-c.a))/a,a);}
   public void Rect(float x,float y,float w,float h,Color c){for(int py=Mathf.RoundToInt(y);py<Mathf.RoundToInt(y+h);py++)for(int px=Mathf.RoundToInt(x);px<Mathf.RoundToInt(x+w);px++)Set(px,py,c);}
   public void Outline(float x,float y,float w,float h,Color c){Rect(x,y,w,1,c);Rect(x,y+h-1,w,1,c);Rect(x,y+1,1,h-2,c);Rect(x+w-1,y+1,1,h-2,c);}
   /// <summary>A straight stroke of the given width; every garden stroke is horizontal, vertical or a short lean.</summary>
   public void Line(Vector2 a,Vector2 b,Color c,float width)
   {
    var touched=new HashSet<int>();float length=Vector2.Distance(a,b);int steps=Mathf.Max(1,Mathf.CeilToInt(length*2));float half=width/2f;
    for(int i=0;i<=steps;i++)
    {
     Vector2 p=Vector2.Lerp(a,b,i/(float)steps);
     for(int py=Mathf.RoundToInt(p.y-half);py<Mathf.RoundToInt(p.y+half);py++)for(int px=Mathf.RoundToInt(p.x-half);px<Mathf.RoundToInt(p.x+half);px++)if(touched.Add(py*64+px+2048))Set(px,py,c);
     if(width<=1&&touched.Add(Mathf.FloorToInt(p.y)*64+Mathf.FloorToInt(p.x)+2048))Set(Mathf.FloorToInt(p.x),Mathf.FloorToInt(p.y),c);
    }
   }
  }
  static Color Hex(string hex,float alpha=1){ColorUtility.TryParseHtmlString("#"+hex,out var color);color.a=alpha;return color;}
  static Sprite Keep(string key,Action<Canvas> paint)
  {
   if(sprites.TryGetValue(key,out var known)&&known!=null)return known;
   var canvas=new Canvas();paint(canvas);var texture=new Texture2D(32,32,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="garden "+key,hideFlags=HideFlags.HideAndDontSave};
   texture.SetPixels32(canvas.Pixels);texture.Apply(false,true);var sprite=Sprite.Create(texture,new Rect(0,0,32,32),new Vector2(.5f,.5f),32);sprite.name=key;sprite.hideFlags=HideFlags.HideAndDontSave;sprites[key]=sprite;return sprite;
  }
  /// <summary>The corner marks on the tile the hoe is aimed at; green when the tool can work there.</summary>
  public static Sprite Preview(bool ok,bool channel,bool connected)=>Keep("preview:"+ok+":"+channel+":"+connected,c=>
  {
   Color color=Hex(ok?"b6d9ad":"e1b776");c.Rect(1,1,30,30,new Color(color.r,color.g,color.b,.10f));
   foreach(var corner in new[]{new Vector2(2,2),new Vector2(30,2),new Vector2(2,30),new Vector2(30,30)})
   {float dx=corner.x<16?5:-5,dy=corner.y<16?5:-5;c.Line(corner,corner+new Vector2(dx,0),color,2);c.Line(corner,corner+new Vector2(0,dy),color,2);}
   if(channel&&ok)c.Rect(8,8,16,16,Hex(connected?"7dbfd1":"c4a675",.45f));
  });
  /// <summary>The water overview: blue where water reaches, sand where it does not.</summary>
  public static Sprite WaterOutline(bool watered,bool channel)=>Keep("outline:"+watered+":"+channel,c=>
  {
   if(channel)c.Outline(4,4,24,24,Hex(watered?"8ac7d6":"d4b379"));else c.Outline(2,2,28,28,Hex(watered?"78b8cb":"d6ac73"));
  });
  /// <summary>The texture of a painted mark (null for none).</summary>
  public static Texture2D Texture(Sprite sprite)=>sprite==null?null:sprite.texture;
 }
}
