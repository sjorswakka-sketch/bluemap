using System;
using System.Collections;
using System.Collections.Generic;
using BlueMapMigration.Foundation;
using UnityEngine;
namespace BlueMapMigration.Route
{
    /// <summary>
    /// The hero of the new look in what the player wears. A sheet in Resources/BlueMapHeroLooks holds no colours but,
    /// per pixel, which material it is (red) and how light (green). The hero is laid together from three sheets: a body
    /// without hair (what is worn below and on the back), the hair in one of thirteen shapes, and the hat;
    /// tunic, trousers, hair, cloak, scarf and hat are painted in the five colours of the palette nearest to the dye
    /// or hair colour the player chose. A player who wears nothing keeps the hero's own suit.
    /// </summary>
    public sealed class HeroWardrobe : IDisposable
    {
        private const string Folder="BlueMapHeroLooks/";
        private static readonly string[] Views={"down","up","left"},Parts={"idle","walk","run","act"};
        private static readonly int[] Starts={0,6,14,22},Counts={6,8,8,6};
        // Per hair style of the original (without the m_ or v_ in front) the shape that shows it; a hat that covers more pixels than `covers` hides the hair above its rim.
        private readonly Dictionary<string,string> styles=new Dictionary<string,string>(StringComparer.Ordinal);private readonly int covers;
        private readonly Color32[][] materials,own;private readonly Color32[] palette;private readonly float[] levels;private readonly int tones,frameWidth,frameHeight,pixelsPerUnit=64;private readonly float pivotY=.0625f;
        private readonly Dictionary<string,Vector2> shoulders=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        private readonly Sprite[][] frames=new Sprite[12][];private Texture2D texture;
        /// <summary>The sheet and the colours shown now, such as hero-1013|c04040|...; a slot without a choice shows a dash.</summary>
        public string Look {get;private set;}="";
        /// <summary>How often a sheet was painted: once per change of clothing.</summary>
        public int Painted {get;private set;}
        public Texture2D Picture=>texture;
        public HeroWardrobe()
        {
            var data=Resources.Load<TextAsset>(Folder+"index");if(data==null)throw new FormatException("Hero looks index is missing");
            var index=FoundationJson.ParsePlain(data.text);var ramps=index.Require("ramps");var names=index.Require("materials").Items;var slots=index.Require("slots").Items;
            tones=(int)index.Require("tones").AsInt64();frameWidth=(int)index.Require("frameWidth").AsInt64();frameHeight=(int)index.Require("frameHeight").AsInt64();
            materials=new Color32[names.Count+slots.Count][];own=new Color32[slots.Count][];
            for(int i=0;i<names.Count;i++)materials[i]=Colours(ramps.Require(names[i].AsString()).Items);
            for(int i=0;i<slots.Count;i++)own[i]=Colours(ramps.Require(index.Require("defaults").Require(slots[i].AsString()).AsString()).Items);
            palette=Colours(index.Require("palette").Items);var steps=index.Require("levels").Items;levels=new float[steps.Count];
            for(int i=0;i<levels.Length;i++)levels[i]=(float)steps[i].AsDouble();
            foreach(var row in index.Require("styles").Entries)styles[row.Key.AsString()]=row.Value.AsString();covers=(int)index.Require("covers").AsInt64();
            // Style 2 draws 32 pixels per tile; the index says how dense the sheets are, where the feet stand and where the shoulders are.
            if(index.TryGet("pixelsPerUnit",out var density))pixelsPerUnit=(int)density.AsInt64();
            if(index.TryGet("pivotY",out var feet))pivotY=(float)feet.AsDouble();
            if(index.TryGet("shoulders",out var points))foreach(var row in points.Entries){var xy=row.Value.Items;shoulders[row.Key.AsString()]=new Vector2((float)xy[0].AsDouble(),(float)xy[1].AsDouble());}
            if(slots.Count!=6||tones<2||tones>254||frameWidth<16||frameHeight<16||pixelsPerUnit<8)throw new FormatException("Hero looks index does not fit");
        }
        private static Color32[] Colours(IReadOnlyList<FoundationValue> codes)
        {
            var result=new Color32[codes.Count];
            for(int i=0;i<result.Length;i++){if(!ColorUtility.TryParseHtmlString("#"+codes[i].AsString(),out var colour))throw new FormatException("Hero looks colour: "+codes[i].AsString());result[i]=colour;}
            return result;
        }
        /// <summary>Five colours of the palette for a dye or hair colour: per lightness the nearest one.</summary>
        private Color32[] Ramp(Color colour)
        {
            var result=new Color32[levels.Length];
            for(int level=0;level<levels.Length;level++)
            {
                float r=Mathf.Min(colour.r*255*levels[level],255),g=Mathf.Min(colour.g*255*levels[level],255),b=Mathf.Min(colour.b*255*levels[level],255),best=float.MaxValue;
                foreach(var candidate in palette)
                {float distance=2*(candidate.r-r)*(candidate.r-r)+4*(candidate.g-g)*(candidate.g-g)+3*(candidate.b-b)*(candidate.b-b);if(distance<best){best=distance;result[level]=candidate;}}
            }
            return result;
        }
        private static int Hat(string hat,string helmet)=>hat=="cloth_straw_hat"||hat=="cloth_felt_hat"?1:hat=="cloth_nightcap"?3:hat=="cloth_headband"?4:hat!=""||helmet!=""?2:0;
        private static int Back(string back)=>back=="cloth_cape"||back=="cloth_cloak"?1:back=="cloth_backpack"?2:back=="cloth_scarf"?3:0;
        /// <summary>The shape that shows a hair style of the original: kort when the style is not known.</summary>
        public string Shape(string hair)
        {string name=hair.Length>2&&hair[1]=='_'?hair.Substring(2):hair;return styles.TryGetValue(name,out var shape)?shape:"kort";}
        // Decoded layers, shared by every wardrobe: a sheet is decoded once and handed out as a copy (painting changes the copy).
        // At most LayerCacheSize sheets (about 2 MB each) are kept; the one used longest ago goes first.
        private const int LayerCacheSize=8;
        private static readonly Dictionary<string,Color32[]> layers=new Dictionary<string,Color32[]>(StringComparer.Ordinal);
        private static readonly LinkedList<string> layerOrder=new LinkedList<string>();
        private static Texture2D scratch;
        /// <summary>How often a layer sheet was decoded from its PNG data (cache misses), for the measurements.</summary>
        public static int Decoded {get;private set;}
        /// <summary>Forgets the decoded layers (between probe cases, or to free memory); the next paint decodes again.</summary>
        public static void ClearCache()
        {
            layers.Clear();layerOrder.Clear();
            if(scratch!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(scratch);else UnityEngine.Object.DestroyImmediate(scratch);}scratch=null;
        }
        private Color32[] Layer(string sheet)=>(Color32[])Source(sheet).Clone();
        // The decoded pixels of one sheet, from the cache or from its PNG data; never handed out without a copy.
        private Color32[] Source(string sheet)
        {
            int size=frameWidth*28*frameHeight*3;
            if(layers.TryGetValue(sheet,out var known)&&known.Length==size){layerOrder.Remove(sheet);layerOrder.AddFirst(sheet);return known;}
            var data=Resources.Load<TextAsset>(Folder+sheet);if(data==null)throw new FormatException("Hero look is missing: "+sheet);
            if(scratch==null)scratch=new Texture2D(2,2,TextureFormat.RGBA32,false){name="hero-wardrobe-layer"};
            if(!ImageConversion.LoadImage(scratch,data.bytes,false)||scratch.width!=frameWidth*28||scratch.height!=frameHeight*3)throw new FormatException("Hero look is not a sheet: "+sheet);
            var pixels=scratch.GetPixels32();Decoded++;
            // Keep the scratch picture small between decodes.
            scratch.Reinitialize(2,2);
            layers[sheet]=pixels;layerOrder.Remove(sheet);layerOrder.AddFirst(sheet);
            while(layerOrder.Count>LayerCacheSize){layers.Remove(layerOrder.Last.Value);layerOrder.RemoveLast();}
            return pixels;
        }
        // The sheets a look is laid together from: body, hair shape (or none when bald) and hat (or none).
        private void LookSheets(RouteAvatarAppearance.Outfit worn,out string body,out string hair,out string cover)
        {
            bool bare=worn.Hat==""&&worn.Top==""&&worn.Bottom==""&&worn.Feet==""&&worn.Back==""&&worn.Head=="";int back=Back(worn.Back),hat=Hat(worn.Hat,worn.Head);
            int low=worn.Top=="cloth_dress"?1:worn.Bottom=="cloth_skirt"?2:worn.Bottom=="cloth_shorts"?3:0;string shape=Shape(worn.Hair);
            body=bare?"body-own":"body-"+low+back;hair=shape=="kaal"?null:"hair-"+shape;cover=hat==0?null:"hat-"+hat;
        }
        /// <summary>
        /// Show for a loading screen: decodes the layer sheets that are not cached yet one per frame (yielding null between them),
        /// then paints exactly as Show does. Run to completion in place it is the same as Show.
        /// </summary>
        public IEnumerator ShowAsync(RouteAvatarAppearance.Outfit worn)
        {
            LookSheets(worn,out var body,out var hair,out var cover);
            foreach(var sheet in new[]{body,hair,cover})
            {
                if(sheet==null||layers.ContainsKey(sheet))continue;
                Source(sheet);yield return null;
            }
            Show(worn);
        }
        /// <summary>Shows what is worn; paints only when it changed.</summary>
        public void Show(RouteAvatarAppearance.Outfit worn)
        {
            bool bare=worn.Hat==""&&worn.Top==""&&worn.Bottom==""&&worn.Feet==""&&worn.Back==""&&worn.Head=="";int back=Back(worn.Back),hat=Hat(worn.Hat,worn.Head);
            int low=worn.Top=="cloth_dress"?1:worn.Bottom=="cloth_skirt"?2:worn.Bottom=="cloth_shorts"?3:0;string shape=Shape(worn.Hair),body=bare?"body-own":"body-"+low+back;
            string sheet=body+"+hair-"+shape+"+hat-"+hat;
            // Tunic, trousers, hair, cloak, scarf, hat: the order of the slots in the index.
            var chosen=new Color?[]
            {
                worn.Top!=""?worn.TopColor:worn.Chest!=""?worn.ChestColor:(Color?)null,worn.Bottom!=""?worn.BottomColor:(Color?)null,worn.OwnHair?(Color?)null:worn.HairColor,
                back==1?worn.BackColor:(Color?)null,back==3?worn.BackColor:(Color?)null,worn.Hat!=""?worn.HatColor:worn.Head!=""?worn.HeadColor:(Color?)null
            };
            string look=sheet;foreach(var colour in chosen)look+="|"+(colour.HasValue?ColorUtility.ToHtmlStringRGB(colour.Value).ToLowerInvariant():"-");
            if(look==Look&&texture!=null)return;
            int width=frameWidth*28,height=frameHeight*3;LookSheets(worn,out var bodySheet,out var hairSheet,out var hatSheet);
            var pixels=Layer(bodySheet);var locks=hairSheet==null?null:Layer(hairSheet);var cover=hatSheet==null?null:Layer(hatSheet);
            // A hat that covers the head hides the hair above its rim: per frame the lowest row of the hat (rows count from the bottom).
            if(cover!=null&&locks!=null)for(int cell=0;cell<3*28;cell++)
            {
                int first=(cell/28)*frameHeight*width+(cell%28)*frameWidth,count=0,rim=-1;
                for(int y=0;y<frameHeight;y++)for(int x=0;x<frameWidth;x++)if(cover[first+y*width+x].a!=0){count++;if(rim<0)rim=y;}
                if(count<=covers)continue;
                for(int y=rim+1;y<frameHeight;y++)for(int x=0;x<frameWidth;x++)locks[first+y*width+x].a=0;
            }
            for(int i=0;i<pixels.Length;i++){if(cover!=null&&cover[i].a!=0)pixels[i]=cover[i];else if(locks!=null&&locks[i].a!=0)pixels[i]=locks[i];}
            for(int slot=0;slot<own.Length;slot++)materials[materials.Length-own.Length+slot]=chosen[slot].HasValue?Ramp(chosen[slot].Value):own[slot];
            for(int i=0;i<pixels.Length;i++)
            {
                var pixel=pixels[i];if(pixel.a==0){pixels[i]=new Color32(0,0,0,0);continue;}
                if(pixel.r>=materials.Length||pixel.g>tones+1)throw new FormatException("Hero look holds an unknown material: "+sheet);
                var ramp=materials[pixel.r];
                // Tone `tones` is the dark outline, one more the lit one; below that the lightness picks the colour of the ramp.
                if(pixel.g==tones)pixels[i]=new Color32((byte)(ramp[0].r*.8f),(byte)(ramp[0].g*.8f),(byte)(ramp[0].b*.8f),255);
                else if(pixel.g==tones+1)pixels[i]=new Color32((byte)(ramp[1].r*.92f),(byte)(ramp[1].g*.92f),(byte)(ramp[1].b*.92f),255);
                else {var colour=ramp[pixel.g*ramp.Length/tones];colour.a=255;pixels[i]=colour;}
            }
            if(texture==null)
            {
                texture=new Texture2D(width,height,TextureFormat.RGBA32,false){name="hero-wardrobe",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                for(int view=0;view<3;view++)for(int part=0;part<4;part++)
                {
                    var list=frames[view*4+part]=new Sprite[Counts[part]];
                    for(int i=0;i<list.Length;i++)
                    {
                        list[i]=Sprite.Create(texture,new Rect((Starts[part]+i)*frameWidth,texture.height-(view+1)*frameHeight,frameWidth,frameHeight),new Vector2(.5f,pivotY),pixelsPerUnit,0,SpriteMeshType.FullRect);
                        list[i].name="hero:"+Views[view]+":"+Parts[part]+":"+i;
                    }
                }
            }
            texture.SetPixels32(pixels);texture.Apply(false,false);Look=look;Painted++;
        }
        /// <summary>Pixels per tile of the sheets and the size of one frame.</summary>
        public int PixelsPerUnit=>pixelsPerUnit;public int FrameWidth=>frameWidth;public int FeetRow=>Mathf.RoundToInt(frameHeight*(1-pivotY));
        /// <summary>Where the shoulder of the arm that strikes sits in a frame of one direction (pixels from the top left), if the index says so.</summary>
        public bool TryShoulder(string view,out Vector2 at)=>shoulders.TryGetValue(view,out at);
        /// <summary>The pictures of one direction (down, up, left) and movement (idle, walk, run, act): direction times four plus movement.</summary>
        public IReadOnlyList<Sprite> Frames(int key)=>frames[key];
        public void Dispose()
        {
            foreach(var list in frames)if(list!=null)foreach(var sprite in list)if(sprite!=null)UnityEngine.Object.Destroy(sprite);
            if(texture!=null)UnityEngine.Object.Destroy(texture);texture=null;
        }
    }
}
