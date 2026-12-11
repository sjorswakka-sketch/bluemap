using System;
using System.Collections.Generic;
using UnityEngine;
namespace BlueMapMigration.Completion
{
    /// <summary>
    /// Lines of the new look. The game draws warnings, rings and trails as smooth lines; here they are painted on the
    /// pixel grid of style 2 (32 pixels a tile, one pixel per original pixel) in the nearest colour of the palette, so they are made
    /// of the same square pixels as everything else. A faint line (less than half opaque) is painted as a checkerboard instead of see-through.
    /// One picture lies on the floor, under everything that stands; one lies over everything.
    /// </summary>
    public sealed class PixelLines : IDisposable
    {
        public const int PixelsPerUnit=32,Largest=2048,FloorOrder=-9000,TopOrder=20500;
        static readonly string[] Codes=
        {
            "5a2f3e","8f4a46","c47a5c","e6a67c","f8cfa0","2a1a30","4c2a32","78422e","a8662f","dc9c4c","453c54","77686e","a89a88","d2c6a4","f2eaca",
            "1c2148","27397a","3662a8","4f92cc","92d2ea","2b1e30","49303c","6c4a42","8e6a50","b2906a","22182a","3e2632","5e3a34","845438","ac7a40",
            "3a3552","6a6882","a0a4b2","d8dcd8","f8f4e0","1b3330","25492e","35602f","4c7a36","6c9440","94ae52","3a2a32","584236","765a42","927652","ae9468","c8b488",
            "2c2834","463f42","625a54","827868","a49a82","c4bca0","0f2438","163c50","22586a","3c7c80","6ea494","a8c8b0","3c1c30","622a32","8c3e34","b25c3c","d4844c",
            "c0dcde","e4f0ec","fbf6dc","f4d27a","e8a44c"
        };
        static Color32[] palette;static readonly Dictionary<int,Color32> nearest=new Dictionary<int,Color32>();
        /// <summary>The colour of the palette (69 colours) nearest to this one, fully opaque.</summary>
        public static Color32 Snap(Color colour)
        {
            if(palette==null){palette=new Color32[Codes.Length];for(int i=0;i<Codes.Length;i++){ColorUtility.TryParseHtmlString("#"+Codes[i],out var parsed);palette[i]=parsed;}}
            int r=Mathf.Clamp(Mathf.RoundToInt(colour.r*255),0,255),g=Mathf.Clamp(Mathf.RoundToInt(colour.g*255),0,255),b=Mathf.Clamp(Mathf.RoundToInt(colour.b*255),0,255),key=r<<16|g<<8|b;
            if(nearest.TryGetValue(key,out var found))return found;
            float best=float.MaxValue;
            foreach(var candidate in palette){float distance=2*(candidate.r-r)*(candidate.r-r)+4*(candidate.g-g)*(candidate.g-g)+3*(candidate.b-b)*(candidate.b-b);if(distance<best){best=distance;found=candidate;}}
            nearest[key]=found;return found;
        }
        public static bool InPalette(Color32 colour){Snap(Color.white);foreach(var candidate in palette)if(candidate.r==colour.r&&candidate.g==colour.g&&candidate.b==colour.b)return true;return false;}
        sealed class Stroke
        {
            public Vector2[] Points;public Color32 Colour;public float Half;public bool Faint;
            public bool Same(Stroke o)
            {
                if(o==null||o.Half!=Half||o.Faint!=Faint||o.Colour.r!=Colour.r||o.Colour.g!=Colour.g||o.Colour.b!=Colour.b||o.Points.Length!=Points.Length)return false;
                for(int i=0;i<Points.Length;i++)if(Points[i]!=o.Points[i])return false;return true;
            }
        }
        sealed class Layer
        {
            public GameObject Node;public SpriteRenderer Renderer;public Texture2D Texture;public Sprite Sprite;public Color32[] Pixels;public int Width,Height;
            /// <summary>Lines added since Begin; Ended holds those of the last End, which the next paint shows.</summary>
            public readonly List<Stroke> Strokes=new List<Stroke>(),Ended=new List<Stroke>(),Shown=new List<Stroke>();
            /// <summary>The corner of the part the last paint used (everything outside it is clear), its pixel count and where it lies.</summary>
            public int UsedWidth,UsedHeight,Count,Left,Bottom;public bool Valid;
            /// <summary>Paints in a row that would fit a picture of half the size.</summary>
            public int Small;
        }
        readonly Layer floor=new Layer(),top=new Layer();readonly Transform parent;readonly string name;bool dirty;int pixels;
        /// <summary>How many lines and how many pixels the last picture holds.</summary>
        public int Strokes {get;private set;} public int Pixels{get{Flush();return pixels;}}
        public Texture2D TopPicture{get{Flush();return top.Texture;}}public bool TopShown{get{Flush();return top.Node!=null&&top.Node.activeSelf;}}
        /// <summary>Pictures painted (not skipped as unchanged) since the start; for the frame-budget probe.</summary>
        public static long Paints {get;private set;}
        public PixelLines(Transform parent,string name){this.parent=parent;this.name=name;}
        /// <summary>Starts a new picture: forget the lines of the last one.</summary>
        public void Begin(){floor.Strokes.Clear();top.Strokes.Clear();}
        /// <summary>A line through these points, in the units of the parent (a tile is one unit); width in the same units.</summary>
        public void Add(Vector2[] points,Color colour,float width,bool onFloor)
        {
            if(points==null||points.Length<2||colour.a<.12f)return;
            var copy=new Vector2[points.Length];for(int i=0;i<copy.Length;i++)copy[i]=points[i]*PixelsPerUnit;
            (onFloor?floor:top).Strokes.Add(new Stroke{Points=copy,Colour=Snap(colour),Half=Mathf.Max(1,Mathf.Round(width*PixelsPerUnit))*.5f,Faint=colour.a<.5f});
        }
        /// <summary>
        /// Takes the lines added since Begin as the picture. It is painted once per rendered frame (after every update, so the fixed-step
        /// catch-up after a long frame paints once instead of up to twenty times), or at once when Pixels, TopPicture or TopShown is read.
        /// Outside play mode it is painted at once.
        /// </summary>
        public void End()
        {
            Strokes=floor.Strokes.Count+top.Strokes.Count;floor.Ended.Clear();floor.Ended.AddRange(floor.Strokes);top.Ended.Clear();top.Ended.AddRange(top.Strokes);
            if(dirty)return;dirty=true;if(!PixelLinesPainter.Queue(this))Flush();
        }
        /// <summary>Paints the picture of the last End now when it is not painted yet (nothing when its parent was destroyed meanwhile, e.g. by a travel in the same frame).</summary>
        public void Flush(){if(!dirty)return;dirty=false;if(!ReferenceEquals(parent,null)&&parent==null)return;pixels=Paint(floor,FloorOrder,"floor")+Paint(top,TopOrder,"top");}
        static int Round256(int size)=>Mathf.Min(Largest,(size+255)/256*256);
        int Paint(Layer layer,int order,string label)
        {
            // A node destroyed with its parent's scene (the parent lives on): drop the old picture and build a new node below.
            if(!ReferenceEquals(layer.Node,null)&&layer.Node==null){layer.Node=null;layer.Renderer=null;Release(layer);}
            if(layer.Ended.Count==0){if(layer.Node!=null)layer.Node.SetActive(false);return 0;}
            float minX=float.MaxValue,minY=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue;
            foreach(var stroke in layer.Ended)foreach(var point in stroke.Points)
            {minX=Mathf.Min(minX,point.x-stroke.Half-1);minY=Mathf.Min(minY,point.y-stroke.Half-1);maxX=Mathf.Max(maxX,point.x+stroke.Half+1);maxY=Mathf.Max(maxY,point.y+stroke.Half+1);}
            int left=Mathf.FloorToInt(minX),bottom=Mathf.FloorToInt(minY),width=Mathf.CeilToInt(maxX)-left+1,height=Mathf.CeilToInt(maxY)-bottom+1;
            // Lines that reach further than the largest picture are cut off around their middle.
            if(width>Largest){left+=(width-Largest)/2;width=Largest;}
            if(height>Largest){bottom+=(height-Largest)/2;height=Largest;}
            // The same lines as the picture already holds (a warning that stands still): show it again without painting or uploading.
            if(layer.Valid&&layer.Texture!=null&&layer.Left==left&&layer.Bottom==bottom&&SameLines(layer.Ended,layer.Shown))
            {layer.Node.SetActive(true);layer.Renderer.sortingOrder=order;layer.Node.transform.localPosition=new Vector3((float)left/PixelsPerUnit,(float)bottom/PixelsPerUnit,0);return layer.Count;}
            // The picture grows to fit (in steps of 256 pixels) and shrinks again after 30 paints in a row that would fit half of it,
            // so one large warning does not make every later small trail clear and upload the largest picture.
            bool shrink=layer.Texture!=null&&(Round256(width)*2<=layer.Width||Round256(height)*2<=layer.Height);layer.Small=shrink?layer.Small+1:0;
            if(layer.Texture==null||layer.Width<width||layer.Height<height||layer.Small>=30)
            {
                bool smaller=layer.Small>=30;Release(layer);
                layer.Width=smaller?Round256(width):Round256(Mathf.Max(width,layer.Width));layer.Height=smaller?Round256(height):Round256(Mathf.Max(height,layer.Height));layer.Small=0;
                layer.Texture=new Texture2D(layer.Width,layer.Height,TextureFormat.RGBA32,false){name="pixel-lines",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                layer.Sprite=Sprite.Create(layer.Texture,new Rect(0,0,layer.Width,layer.Height),Vector2.zero,PixelsPerUnit,0,SpriteMeshType.FullRect);layer.Sprite.name="lines:"+name+":"+label;
                layer.Pixels=new Color32[layer.Width*layer.Height];layer.UsedWidth=layer.UsedHeight=0;
                if(layer.Node==null){layer.Node=new GameObject("Pixel lines "+name+" "+label);layer.Node.transform.SetParent(parent,false);layer.Renderer=layer.Node.AddComponent<SpriteRenderer>();}
                layer.Renderer.sprite=layer.Sprite;
            }
            else for(int y=0;y<layer.UsedHeight;y++)Array.Clear(layer.Pixels,y*layer.Width,layer.UsedWidth);
            int count=0;
            foreach(var stroke in layer.Ended)for(int i=1;i<stroke.Points.Length;i++)count+=Segment(layer,stroke,stroke.Points[i-1],stroke.Points[i],left,bottom);
            layer.Texture.SetPixels32(layer.Pixels);layer.Texture.Apply(false,false);Paints++;
            layer.UsedWidth=Mathf.Min(width,layer.Width);layer.UsedHeight=Mathf.Min(height,layer.Height);layer.Count=count;layer.Left=left;layer.Bottom=bottom;layer.Shown.Clear();layer.Shown.AddRange(layer.Ended);layer.Valid=true;
            layer.Node.SetActive(true);layer.Renderer.sortingOrder=order;layer.Node.transform.localPosition=new Vector3((float)left/PixelsPerUnit,(float)bottom/PixelsPerUnit,0);
            return count;
        }
        static bool SameLines(List<Stroke> a,List<Stroke> b){if(a.Count!=b.Count)return false;for(int i=0;i<a.Count;i++)if(!ReferenceEquals(a[i],b[i])&&!a[i].Same(b[i]))return false;return true;}
        static int Segment(Layer layer,Stroke stroke,Vector2 a,Vector2 b,int left,int bottom)
        {
            float half=stroke.Half;Vector2 d=b-a;float length=d.sqrMagnitude;int count=0;
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)-half)-left),x1=Mathf.Min(layer.Width-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x)+half)-left);
            int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)-half)-bottom),y1=Mathf.Min(layer.Height-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y)+half)-bottom);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
            {
                // The checkerboard of a faint line keeps its place in the world, so it does not flicker when the picture moves.
                if(stroke.Faint&&((x+left+y+bottom)&1)!=0)continue;
                float px=x+left+.5f-a.x,py=y+bottom+.5f-a.y,along=length>0?Mathf.Clamp01((px*d.x+py*d.y)/length):0,ex=px-along*d.x,ey=py-along*d.y;
                if(ex*ex+ey*ey>half*half)continue;
                int at=y*layer.Width+x;if(layer.Pixels[at].a==0)count++;layer.Pixels[at]=stroke.Colour;
            }
            return count;
        }
        static void Release(Layer layer)
        {
            if(layer.Sprite!=null)UnityEngine.Object.Destroy(layer.Sprite);if(layer.Texture!=null)UnityEngine.Object.Destroy(layer.Texture);layer.Sprite=null;layer.Texture=null;layer.Valid=false;layer.Shown.Clear();
        }
        public void Dispose()
        {
            dirty=false;foreach(var layer in new[]{floor,top}){Release(layer);if(layer.Node!=null)UnityEngine.Object.Destroy(layer.Node);layer.Node=null;layer.Strokes.Clear();layer.Ended.Clear();}
        }
    }
    /// <summary>Paints the pixel-line pictures ended in a frame once, after every other LateUpdate (hidden; lives across scenes).</summary>
    [DefaultExecutionOrder(32000)]
    sealed class PixelLinesPainter : MonoBehaviour
    {
        static PixelLinesPainter instance;static readonly List<PixelLines> queue=new List<PixelLines>();
        /// <summary>Queues a picture for this frame's paint; false outside play mode (the caller paints at once).</summary>
        internal static bool Queue(PixelLines lines)
        {
            if(!Application.isPlaying)return false;
            if(instance==null){var go=new GameObject("Pixel lines painter"){hideFlags=HideFlags.HideInHierarchy};DontDestroyOnLoad(go);instance=go.AddComponent<PixelLinesPainter>();}
            queue.Add(lines);return true;
        }
        void LateUpdate()
        {
            // A picture that fails to paint is logged and the others still paint; the queue is always emptied.
            for(int i=0;i<queue.Count;i++){try{queue[i].Flush();}catch(Exception error){Debug.LogException(error);}}
            queue.Clear();
        }
        void OnDestroy(){if(instance==this){instance=null;for(int i=0;i<queue.Count;i++){try{queue[i].Flush();}catch(Exception error){Debug.LogException(error);}}queue.Clear();}}
    }
}
