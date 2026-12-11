using System;
using System.Collections.Generic;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using UnityEngine;
namespace BlueMapMigration.Route
{
    // Same native mask order and source palettes as character_layers.gd.
    public sealed class RouteAvatarAppearance : IDisposable
    {
        private readonly Phase6Catalog catalog;
        private readonly Transform parent;
        private readonly SpriteRenderer[] layers=new SpriteRenderer[12];
        private readonly FoundationValue palettes,gear;
        public bool Visible { set{foreach(var renderer in layers)renderer.gameObject.SetActive(value&&renderer.sprite!=null);} }
        public RouteAvatarAppearance(Phase6Catalog catalog,Transform parent)
        {
            this.catalog=catalog;this.parent=parent;
            palettes=RouteSourcePresentation.Manifest.Require("palettes");
            gear=(FoundationOracleCache.Plain(FoundationOracleCache.Progression)??throw new FormatException("Missing original progression oracle")).Require("catalogs").Require("gear");
            for(int i=0;i<layers.Length;i++){var node=new GameObject("Original appearance layer "+i);node.transform.SetParent(parent,false);layers[i]=node.AddComponent<SpriteRenderer>();}
        }
        private Color Palette(string id,long index)
        {var values=palettes.Require(id).Items;var v=values[Mathf.Clamp((int)index,0,values.Count-1)].Items;return Color.Lerp(new Color((float)v[0].AsDouble(),(float)v[1].AsDouble(),(float)v[2].AsDouble(),(float)v[3].AsDouble()),Color.white,.12f);}
        private static string Text(FoundationValue v,string field,string fallback="")=>v.TryGet(field,out var value)?value.AsString():fallback;
        private static long Int(FoundationValue v,string field,long fallback=0)=>v.TryGet(field,out var value)?value.AsInt64():fallback;
        private static Color GearColor(string item)
        {string value=item.Contains("crystal")||item.Contains("focus")?"91c4ca":item.Contains("iron")||item.Contains("plate")?"a9bbc3":item.Contains("copper")?"ca9b69":item.Contains("cap")||item.Contains("scout")?"87957a":"ac8a63";ColorUtility.TryParseHtmlString("#"+value,out var color);return Color.Lerp(color,Color.white,.12f);}
        public sealed class VisualLayer
        {
            public string Id {get;} public Color Tint {get;} public int Depth {get;}
            public VisualLayer(string id,Color tint,int depth){Id=id;Tint=tint;Depth=depth;}
        }
        /// <summary>What the hero wears, for the hero of the new look: per slot the item (empty when nothing) and its colour.</summary>
        public sealed class Outfit
        {
            public string Hair="",Hat="",Top="",Bottom="",Feet="",Back="",Chest="",Head="";public bool OwnHair;
            public Color HairColor,HatColor,TopColor,BottomColor,BackColor,ChestColor,HeadColor;
        }
        /// <summary>The same choices as Compose: clothing with its dye, hair with its colour, and the gear on chest and head.</summary>
        public Outfit Wears(FoundationGameState state)
        {
            var clothes=state.Get("clothing");var appearance=state.Get("appearance");var equipment=state.Get("equipment");
            Func<string,string> worn=slot=>clothes.TryGet(slot,out var c)?Text(c,"item"):"";
            Func<string,Color> dye=slot=>clothes.TryGet(slot,out var c)?Palette("dye",Int(c,"dye")):Color.white;
            Func<string,string> equipped=slot=>
            {
                if(!equipment.TryGet(slot,out var selected)||selected.Kind!="string")return "";string item=selected.AsString();
                if(!gear.TryGet(item,out var info)||Text(info,"slot")!=slot||!state.Get("inventory").TryGet(item,out var count)||(count.Kind!="int"&&count.Kind!="float")||count.AsDouble()<1)return "";
                return item;
            };
            var result=new Outfit{Hair=Text(appearance,"hair","m_kort"),Hat=worn("hat"),Top=worn("top"),Bottom=worn("bottom"),Feet=worn("feet"),Back=worn("back"),Chest=equipped("chest"),Head=equipped("head")};
            long hairColor=Int(appearance,"hair_color",2);result.OwnHair=hairColor==2;result.HairColor=Palette("hair",hairColor);
            result.HatColor=dye("hat");result.TopColor=dye("top");result.BottomColor=dye("bottom");result.BackColor=dye("back");
            if(result.Chest!="")result.ChestColor=GearColor(result.Chest);if(result.Head!="")result.HeadColor=GearColor(result.Head);
            return result;
        }
        // One composition is shared by the world avatar and all read-only menu views.
        public IReadOnlyList<VisualLayer> Compose(FoundationGameState state,string row,string pose="idle",int order=0,float alpha=1)
        {
            var composed=new List<VisualLayer>();int layer=0;var clothes=state.Get("clothing");var appearance=state.Get("appearance");var equipment=state.Get("equipment");
            Action<string,Color,int> show=(id,color,depth)=>{color.a*=alpha;composed.Add(new VisualLayer(id,color,depth));layer++;};
            Func<string,string> equipped=slot=>
            {
                if(!equipment.TryGet(slot,out var selected)||selected.Kind!="string")return "";string item=selected.AsString();
                if(!gear.TryGet(item,out var info)||Text(info,"slot")!=slot||!state.Get("inventory").TryGet(item,out var count)||(count.Kind!="int"&&count.Kind!="float")||count.AsDouble()<1)return "";
                return item;
            };
            Func<string,string> worn=slot=>clothes.TryGet(slot,out var c)?Text(c,"item"):"";
            Func<string,Color> dye=slot=>clothes.TryGet(slot,out var c)?Palette("dye",Int(c,"dye")):Color.white;
            string back=worn("back");if(back=="cloth_cape"||back=="cloth_cloak"||back=="cloth_backpack")show("clothes:"+back+":"+row+":idle",dye("back"),order-1);
            foreach(var slots in new[]{new[]{"chest","top","gear_chest"},new[]{"hands","","gear_gloves"},new[]{"feet","feet","gear_boots"}})
            {string item=equipped(slots[0]);if(item!=""&&(slots[1]==""||worn(slots[1])==""))show("clothes:"+slots[2]+":"+row+":"+pose,GearColor(item),order+1+layer);}
            foreach(string slot in new[]{"back","top","bottom","feet"})
            {string item=worn(slot);if(item!=""&&(slot!="back"||item=="cloth_scarf"||item=="cloth_backpack"))show("clothes:"+item+":"+row+":"+pose,dye(slot),order+1+layer);}
            show("hair:"+Text(appearance,"hair","m_kort")+":"+row,Palette("hair",Int(appearance,"hair_color",2)),order+1+layer);
            show("generated:eyes:"+Text(appearance,"eyes","rond")+":"+Int(appearance,"eye_color")+":"+row,Color.white,order+1+layer);
            string hat=worn("hat"),head=equipped("head");
            if(head!=""&&hat=="")show("clothes:gear_helmet:"+row+":"+pose,GearColor(head),order+1+layer);
            if(hat!="")show("clothes:"+hat+":"+row+":"+pose,dye("hat"),order+1+layer);
            return composed;
        }
        public void Update(FoundationGameState state,string row,string pose,int order,float alpha)
        {
            int index=0;
            foreach(var layer in Compose(state,row,pose,order,alpha))
            {if(index>=layers.Length)break;var renderer=layers[index++];var sprite=catalog.GetSprite(layer.Id);renderer.gameObject.SetActive(sprite!=null);if(sprite!=null)catalog.Apply(renderer,sprite);renderer.color=layer.Tint;renderer.sortingOrder=layer.Depth;}
            while(index<layers.Length)layers[index++].gameObject.SetActive(false);
        }
        // The menus show the same layered style-2 hero as the world: the wardrobe paints its sheet only when the clothing changes.
        private HeroWardrobe wardrobe;private bool ownsWardrobe;
        /// <summary>The wardrobe the previews draw from. The world may hand in its own so both share one painted sheet;
        /// without one the previews make their own on first use.</summary>
        public HeroWardrobe Wardrobe
        {
            get{if(wardrobe==null){wardrobe=new HeroWardrobe();ownsWardrobe=true;}return wardrobe;}
            set{if(ReferenceEquals(value,wardrobe))return;if(ownsWardrobe)wardrobe?.Dispose();wardrobe=value;ownsWardrobe=false;}
        }
        /// <summary>The sprite the last preview drew (hero:&lt;view&gt;:idle:0), its place in screen px, and whether it lay fully inside its bounds, for the checks.</summary>
        public string LastPreview {get;private set;}="";public Rect LastPreviewScreen {get;private set;}public bool LastPreviewInside {get;private set;}=true;
        /// <summary>The part of a 64x96 wardrobe frame the figure covers (texture px from the frame's bottom left), the same for the
        /// three views so the previews line up; worked out once per painted look.</summary>
        public RectInt PreviewCrop=>crop;
        private RectInt crop;private string cropLook;private int cropPainted=-1,shownFrame=-1;
        /// <summary>Draws the hero as dressed by the player, standing still, facing the row (right is the left view mirrored, as in the world).
        /// Only the figure is drawn (the empty room of the frame is cropped), at the largest whole multiple of its style-2 pixels
        /// that fits the bounds on the ui-px grid, or smaller on the screen-px grid when even that does not fit: it never leaves the bounds.</summary>
        public void DrawPreview(FoundationGameState state,Rect bounds,string row)
        {
            if(row!="down"&&row!="up"&&row!="left"&&row!="right")throw new ArgumentException("Original actor direction required",nameof(row));
            // Only a repaint draws; dress the hero at most once per frame (a menu shows up to three previews).
            if(Event.current!=null&&Event.current.type!=EventType.Repaint)return;
            var hero=Wardrobe;if(shownFrame!=Time.frameCount||hero.Picture==null){hero.Show(Wears(state));shownFrame=Time.frameCount;}
            int view=row=="down"?0:row=="up"?1:2;var frames=hero.Frames(view*4);
            if(frames==null||frames.Count==0)return;var sprite=frames[0];
            if(cropPainted!=hero.Painted||cropLook!=hero.Look)Crop(hero);
            var cell=new Rect(sprite.rect.x+crop.x,sprite.rect.y+crop.y,crop.width,crop.height);
            // The wardrobe sheets hold PixelsPerUnit px per tile; style 2 draws 32 px per tile.
            LastPreviewScreen=BlueMapMigration.Completion.PixelIcons.DrawPicture(sprite.texture,cell,bounds,Mathf.Max(1,hero.PixelsPerUnit/32),row=="right");
            LastPreviewInside=BlueMapMigration.Completion.PixelIcons.LastPictureInside;LastPreview=sprite.name;
        }
        // The union of the opaque pixels of the idle frames of the three views; the whole frame when nothing is opaque.
        private void Crop(HeroWardrobe hero)
        {
            int minX=int.MaxValue,minY=int.MaxValue,maxX=-1,maxY=-1;var texture=hero.Picture;
            for(int view=0;view<3&&texture!=null;view++)
            {
                var frames=hero.Frames(view*4);if(frames==null||frames.Count==0)continue;var r=frames[0].rect;int w=(int)r.width,h=(int)r.height;
                var pixels=texture.GetPixels((int)r.x,(int)r.y,w,h);
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(pixels[y*w+x].a>0){if(x<minX)minX=x;if(x>maxX)maxX=x;if(y<minY)minY=y;if(y>maxY)maxY=y;}
            }
            if(maxX<0){var r=hero.Frames(0)[0].rect;crop=new RectInt(0,0,(int)r.width,(int)r.height);}
            else crop=new RectInt(minX,minY,maxX-minX+1,maxY-minY+1);
            cropLook=hero.Look;cropPainted=hero.Painted;
        }
        public void Dispose()
        {
            foreach(var renderer in layers)if(renderer!=null)UnityEngine.Object.Destroy(renderer.gameObject);
            if(ownsWardrobe)wardrobe?.Dispose();wardrobe=null;ownsWardrobe=false;
        }
    }
}
