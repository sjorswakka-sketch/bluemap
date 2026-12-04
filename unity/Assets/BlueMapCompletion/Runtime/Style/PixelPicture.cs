using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// The new pixel-art look, step 1: the size of the picture. One drawn pixel always covers a whole number of screen
 /// pixels, so pixels are never blurred or uneven. New drawings use 64 pixels per tile; the original ones use 32
 /// and are then shown at exactly twice that whole number.
 /// </summary>
 public static class PixelPicture
 {
  public const int ArtPixelsPerTile=64,BaseHeight=540;
  public readonly struct Plan
  {
   /// <summary>Screen pixels per drawn pixel of the new art.</summary>
   public readonly int Scale;
   /// <summary>The picture in drawn pixels.</summary>
   public readonly int Width,Height;
   readonly int screenHeight;
   public Plan(int scale,int screenWidth,int screenHeight){Scale=scale;this.screenHeight=screenHeight;Width=Mathf.CeilToInt(screenWidth/(float)scale);Height=Mathf.CeilToInt(screenHeight/(float)scale);}
   /// <summary>Height of the view in pixels of the original (32 per tile) drawings.</summary>
   public float SourceViewHeight=>screenHeight/(2f*Scale);
   public float OrthographicSize=>screenHeight/(2f*ArtPixelsPerTile*Scale);
  }
  /// <summary>960 x 540 drawn pixels at twice the size on 1080p and four times on 4K; a smaller window shows them once.</summary>
  public static Plan For(int screenWidth,int screenHeight)
  {
   screenWidth=Mathf.Max(1,screenWidth);screenHeight=Mathf.Max(1,screenHeight);
   return new Plan(Mathf.Max(1,screenHeight/BaseHeight),screenWidth,screenHeight);
  }
  /// <summary>Move a camera position onto the grid of drawn pixels, so the picture does not shimmer while walking.</summary>
  public static Vector2 Snap(Vector2 unity)=>new Vector2(Mathf.Round(unity.x*ArtPixelsPerTile)/ArtPixelsPerTile,Mathf.Round(unity.y*ArtPixelsPerTile)/ArtPixelsPerTile);
 }
}
