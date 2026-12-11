using UnityEngine;
namespace BlueMapMigration.Completion
{
    /// <summary>
    /// The icons of the things one can carry, in the new look. An icon is the original one in the colours of the palette, as
    /// large as the original (16 pixels, stored at 1x since 0.75; twice as large until 0.74); the art library holds a row per original sheet, named icon:&lt;sheet&gt;. A menu shows an
    /// icon a whole number of times enlarged, in the middle of the place the original icon had, on the ui-px grid of the screen
    /// (one drawn pixel = PixelUi.U screen px), so every pixel stays square and lines up with the UI frames.
    /// </summary>
    public static class PixelIcons
    {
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
        /// <summary>Draws the new icon in the middle of the place of the original one; false only when style 2 has no such icon
        /// (the caller then shows its source icon as the fallback).
        /// The icon is 16 drawn px (16 sheet px at 1x, PixelUi.SheetScale 1), shown at the largest whole multiple of 16 ui px that fits, on the screen-px grid.</summary>
        public static bool Draw(string sheet,int icon,Rect rect)
        {
            var sprite=Sprite(sheet,icon);if(sprite==null)return false;
            var texture=sprite.texture;var cell=sprite.rect;
            var place=Place(rect,cell.width/PixelUi.SheetScale,cell.height/PixelUi.SheetScale,out var screen);
            if(Event.current==null||Event.current.type==EventType.Repaint)
            {
                GUI.DrawTextureWithTexCoords(place,texture,new Rect(cell.x/texture.width,cell.y/texture.height,cell.width/texture.width,cell.height/texture.height));
                PixelUi.CountQuad();
            }
            Drawn++;LastName=sprite.name;LastPlace=place;LastScreenPlace=screen;return true;
        }
        /// <summary>
        /// Draws any style-2 picture (a frame of the art library or of the hero wardrobe) like an icon: the largest whole multiple
        /// that fits the rect, centred, on the ui-px grid, so its pixels stay square (smaller than one ui px per drawn px only when
        /// it would not fit otherwise; see the texture overload). sheetScale is how many sheet px
        /// make one drawn px (PixelUi.SheetScale for the library sheets); flip mirrors it left to right. Does not count as an icon.
        /// Returns the place in screen px (zero when there is no picture).
        /// </summary>
        public static Rect DrawPicture(Sprite sprite,Rect rect,int sheetScale,bool flip=false)
        {
            if(sprite==null||sprite.texture==null){LastPictureInside=true;return Rect.zero;}
            return DrawPicture(sprite.texture,sprite.rect,rect,sheetScale,flip);
        }
        /// <summary>
        /// Draws a part of a texture (cell in texture px, origin bottom left, as Sprite.rect) like DrawPicture. When the picture does
        /// not fit even once enlarged on the ui-px grid, it is drawn at the largest whole number of screen px per drawn px that fits
        /// (at least 1), centred on the screen-px grid: the pixels stay square and the picture stays inside the rect.
        /// </summary>
        public static Rect DrawPicture(Texture2D texture,Rect cell,Rect rect,int sheetScale,bool flip=false)
        {
            if(texture==null||cell.width<=0||cell.height<=0){LastPictureInside=true;return Rect.zero;}sheetScale=Mathf.Max(1,sheetScale);
            var place=PlacePicture(rect,cell.width/sheetScale,cell.height/sheetScale,out var screen,out var inside);LastPictureInside=inside;
            if(Event.current==null||Event.current.type==EventType.Repaint)
            {
                var uv=new Rect(cell.x/texture.width,cell.y/texture.height,cell.width/texture.width,cell.height/texture.height);
                if(flip)uv=new Rect(uv.xMax,uv.y,-uv.width,uv.height);
                GUI.DrawTextureWithTexCoords(place,texture,uv);PixelUi.CountQuad();
            }
            return screen;
        }
        /// <summary>Whether the last DrawPicture landed fully inside its rect (in screen px), for the checks.</summary>
        public static bool LastPictureInside {get;private set;}=true;
        /// <summary>Like Place, but when even one ui px per drawn px is too big it steps down to whole screen px per drawn px.</summary>
        static Rect PlacePicture(Rect rect,float w,float h,out Rect screen,out bool inside)
        {
            PixelUi.Map();float u=PixelUi.Unit;var px=PixelUi.SnapPx(rect);
            int times=Mathf.FloorToInt(Mathf.Min(px.width/(w*u),px.height/(h*u))+.001f);
            float step=times>=1?times*u:Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(px.width/w,px.height/h)+.001f));
            float x=times>=1?px.x+Mathf.Floor((px.width/u-w*times)/2)*u:px.x+Mathf.Floor((px.width-w*step)/2);
            float y=times>=1?px.y+Mathf.Floor((px.height/u-h*times)/2)*u:px.y+Mathf.Floor((px.height-h*step)/2);
            screen=new Rect(x,y,w*step,h*step);
            inside=screen.xMin>=px.xMin-.01f&&screen.yMin>=px.yMin-.01f&&screen.xMax<=px.xMax+.01f&&screen.yMax<=px.yMax+.01f;
            return PixelUi.FromPx(screen.x,screen.y,screen.width,screen.height);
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
