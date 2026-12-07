using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The BlueMap look (style 2): the size of the picture. One drawn pixel always covers a whole number of screen
 /// pixels, so pixels are never blurred or uneven. Drawings use 32 pixels per tile, the same as the original
 /// drawings, so everything that is not yet drawn anew fits the same grid.
 /// </summary>
 public static class PixelPicture
 {
  public const int ArtPixelsPerTile=32,BaseHeight=360;
  public readonly struct Plan
  {
   /// <summary>Screen pixels per drawn pixel.</summary>
   public readonly int Scale;
   /// <summary>The picture in drawn pixels.</summary>
   public readonly int Width,Height;
   readonly int screenHeight;
   public Plan(int scale,int screenWidth,int screenHeight){Scale=scale;this.screenHeight=screenHeight;Width=Mathf.CeilToInt(screenWidth/(float)scale);Height=Mathf.CeilToInt(screenHeight/(float)scale);}
   /// <summary>Height of the view in drawn pixels (32 per tile).</summary>
   public float SourceViewHeight=>screenHeight/(float)Scale;
   public float OrthographicSize=>screenHeight/(2f*ArtPixelsPerTile*Scale);
  }
  /// <summary>About 640 x 360 drawn pixels: three times on 1080p, four on 1440p, six on 4K, twice on 720p and 648p.</summary>
  public static Plan For(int screenWidth,int screenHeight)
  {
   screenWidth=Mathf.Max(1,screenWidth);screenHeight=Mathf.Max(1,screenHeight);
   return new Plan(Mathf.Max(1,Mathf.RoundToInt(screenHeight/(float)BaseHeight)),screenWidth,screenHeight);
  }
  /// <summary>Move a camera position onto the grid of drawn pixels, so the picture does not shimmer while walking.</summary>
  public static Vector2 Snap(Vector2 unity)=>new Vector2(Mathf.Round(unity.x*ArtPixelsPerTile)/ArtPixelsPerTile,Mathf.Round(unity.y*ArtPixelsPerTile)/ArtPixelsPerTile);
 }
}
