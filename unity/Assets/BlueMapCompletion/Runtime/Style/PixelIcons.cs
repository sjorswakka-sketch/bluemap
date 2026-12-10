using UnityEngine;
namespace BlueMapMigration.Completion
{
    /// <summary>
    /// The icons of the things one can carry, in the new look. An icon is the original one in the colours of the palette at
    /// twice the size (32 pixels); the art library holds a row per original sheet, named icon:&lt;sheet&gt;. A menu shows an
    /// icon a whole number of times enlarged, in the middle of the place the original icon had, on the ui-px grid of the screen
    /// (one drawn pixel = PixelUi.U screen px), so every pixel stays square and lines up with the UI frames.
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
        /// <summary>The last place drawn in screen px: its edges lie on the ui-px grid (multiples of PixelUi.U), its width is a multiple of 16*U.</summary>
        public static Rect LastScreenPlace {get;private set;}
        /// <summary>Draws the new icon in the middle of the place of the original one; false when the new look is off or the icon does not exist.
        /// The icon is 16 drawn px (32 sheet px at 2x), shown at the largest whole multiple of 16 ui px that fits, on the screen-px grid.</summary>
        public static bool Draw(string sheet,int icon,Rect rect)
        {
            if(!On)return false;var sprite=Sprite(sheet,icon);if(sprite==null)return false;
            var texture=sprite.texture;var cell=sprite.rect;
            var place=Place(rect,cell.width/PixelUi.SheetScale,cell.height/PixelUi.SheetScale,out var screen);
            if(Event.current==null||Event.current.type==EventType.Repaint)
            {
                GUI.DrawTextureWithTexCoords(place,texture,new Rect(cell.x/texture.width,cell.y/texture.height,cell.width/texture.width,cell.height/texture.height));
                PixelUi.CountQuad();
            }
            Drawn++;LastName=sprite.name;LastPlace=place;LastScreenPlace=screen;return true;
        }
        /// <summary>Where an icon of w x h drawn px lands in a rect: the largest whole multiple that fits (at least 1), centred, snapped to the ui-px grid.</summary>
        static Rect Place(Rect rect,float w,float h,out Rect screen)
        {
            PixelUi.Map();float u=PixelUi.Unit;var px=PixelUi.SnapPx(rect);
            int times=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(px.width/(w*u),px.height/(h*u))+.001f));
            float x=px.x+Mathf.Floor((px.width/u-w*times)/2)*u,y=px.y+Mathf.Floor((px.height/u-h*times)/2)*u;
            screen=new Rect(x,y,w*times*u,h*times*u);return PixelUi.FromPx(screen.x,screen.y,screen.width,screen.height);
        }
    }
}
