using UnityEngine;
namespace BlueMapMigration.Completion
{
    /// <summary>
    /// The icons of the things one can carry, in the new look. An icon is the original one in the colours of the palette at
    /// twice the size (32 pixels); the art library holds a row per original sheet, named icon:&lt;sheet&gt;. A menu shows an
    /// icon a whole number of times enlarged, in the middle of the place the original icon had, so every pixel stays square.
    /// </summary>
    public static class PixelIcons
    {
        /// <summary>True while the new look is on: menus then draw the new icons.</summary>
        public static bool On {get;set;}
        /// <summary>How many icons menus drew in the new look, and the last one drawn with where it came.</summary>
        public static int Drawn {get;private set;}
        public static string LastName {get;private set;}="";
        public static Rect LastPlace {get;private set;}
        /// <summary>The new icon at a place in an original sheet, or null when there is none.</summary>
        public static Sprite Sprite(string sheet,int icon)
        {
            if(string.IsNullOrEmpty(sheet)||icon<0||!PixelArtLibrary.Shared.TryFrames("icon:"+sheet,out var frames)||icon>=frames.Count)return null;
            return frames[icon];
        }
        /// <summary>Draws the new icon in the middle of the place of the original one; false when the new look is off or the icon does not exist.</summary>
        public static bool Draw(string sheet,int icon,Rect rect)
        {
            if(!On)return false;var sprite=Sprite(sheet,icon);if(sprite==null)return false;
            var texture=sprite.texture;var cell=sprite.rect;int times=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(rect.width,rect.height)/cell.width));
            var place=new Rect(Mathf.Round(rect.x+(rect.width-cell.width*times)/2),Mathf.Round(rect.y+(rect.height-cell.height*times)/2),cell.width*times,cell.height*times);
            GUI.DrawTextureWithTexCoords(place,texture,new Rect(cell.x/texture.width,cell.y/texture.height,cell.width/texture.width,cell.height/texture.height));
            Drawn++;LastName=sprite.name;LastPlace=place;return true;
        }
    }
}
