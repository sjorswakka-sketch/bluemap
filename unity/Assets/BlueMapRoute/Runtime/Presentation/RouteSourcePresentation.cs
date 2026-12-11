using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using BlueMapMigration.WorldAccess;
using UnityEngine;

namespace BlueMapMigration.Route
{
    // Original source draw commands were rendered in two isolated Godot GPU processes.
    // One source node stays one independently depth-sorted visual; the terrain and actors
    // remain native Unity sprites and collision geometry, never a flattened map picture.
    public sealed class RouteSourcePresentation : IDisposable
    {
        public const string ResourcePath="BlueMapRouteArt/index";
        public int CapturedNodes { get; private set; }
        public int NativeActors { get; private set; }
        public int NativePickups { get; private set; }
        public int FurniturePieces { get; private set; }
        public bool HomeStorageOpen { get; private set; }
        public int HomeStorageVisualCount => homeStorage.Count;
        public bool HomeStorageVisualOpen => homeStorage.Count > 0 && HomeStorageOpen && homeStorage.All(item => item.Renderer != null && item.Renderer.sprite == openHomeStorageSprite);
        public IReadOnlyDictionary<string,GameObject> Objects=>objects;
        private readonly Phase6Catalog catalog;
        private readonly FoundationWorldSnapshot snapshot;
        private readonly Transform parent;
        private readonly Dictionary<string,GameObject> objects=new Dictionary<string,GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<string,bool> overrides=new Dictionary<string,bool>(StringComparer.Ordinal);
        private readonly List<Sprite> owned=new List<Sprite>();
        private readonly List<MovingArt> moving=new List<MovingArt>();
        private readonly List<HomeStorageArt> homeStorage=new List<HomeStorageArt>();
        // The loose drawings captured from the original: the capture is the lookup key of the picture of the new look that replaces it.
        private sealed class CapturedArt{public SpriteRenderer Renderer;public string File,Script;public Sprite Sprite,Left;public Material Material;public bool LeftNew;}
        private readonly List<CapturedArt> capturedArt=new List<CapturedArt>();
        /// <summary>
        /// How many loose drawings show the picture of the new look right now: the captures that show their loose picture,
        /// plus the chests and the waterfall that show their style-2 loose picture (they are loose: nodes on the map too).
        /// </summary>
        public int PixelLoose=>capturedLoose+MovingLoose();
        private int capturedLoose;
        private int MovingLoose()
        {
            int count=0;
            foreach(var item in moving)
                if((item.Kind=="chest"||item.Kind=="waterfall")&&item.Renderer!=null&&item.Renderer.gameObject.activeInHierarchy&&item.Renderer.sprite!=null&&item.Renderer.sprite.name.StartsWith("loose:",StringComparison.Ordinal))count++;
            return count;
        }
        private double peopleClock;
        /// <summary>A villager who only stands: breathing and blinking in the new look. One with a day routine is drawn by UpsertResident.</summary>
        private void StandingPerson(MovingArt item,double clock)
        {
            peopleClock=clock;
            if(!item.Humanoid||item.Renderer==null||!item.Renderer.enabled)return;
            if(PixelPerson(item.Renderer,item.Sheet,0,false,clock+item.Position.x*.013,item.Scale,item.Position))item.Pixel=true;
        }
        /// <summary>Shows every villager in the look that is on now, without waiting for the next update of each.</summary>
        private void RefreshPeople()
        {
            foreach(var item in moving)if(item.Kind=="npc"||item.Kind=="captured-person")StandingPerson(item,peopleClock);
            foreach(var item in moving)if(item.Kind=="npc"||item.Kind=="passive-enemy"||item.Kind=="creature")PixelCreature(item);
            foreach(var r in residents.Values)
            {
                if(r.Creature&&r.Body!=null){ResidentCreature(r);continue;}
                if(!r.Person||r.Body==null)continue;
                int row=r.Walking?Mathf.Clamp(r.Direction,0,3):0;
                if(PixelPerson(r.Body,r.PixelSheet??r.Sheet,row,r.Walking,r.Time,r.PixelScale,r.Centre))continue;
                bool memory=r.PixelSheet!=null&&r.PixelSheet!=r.Sheet;
                catalog.Apply(r.Body,ResidentSheet(memory?"wm_people":r.Sheet,r.Frame,row));r.Body.transform.localScale=Vector3.one*r.PixelScale;r.Body.transform.localPosition=FoundationCoordinates.ToUnity(r.Centre);
            }
        }
        /// <summary>
        /// Style 2 is the only look of the game. On: shows the pictures of the new look for the loose drawings that have one,
        /// and the new drawings of people, creatures, things on the ground, chests and the waterfall. The look stays on once it is on:
        /// off (the route stopping and putting its map away) gives no old picture back, the map goes away with it. A presentation
        /// that was never turned on (the isolated proofs of the original captures) keeps showing the captures.
        /// </summary>
        public void SetPixelLook(bool on)
        {
            if(!on)return;
            if(!pixelLook){pixelLook=true;RefreshPeople();foreach(var item in moving)if(item.Kind=="pickup")PickupLook(item);}
            int count=0;
            foreach(var art in capturedArt)
            {
                if(art.Renderer==null)continue;
                var current=art.Renderer.sprite;
                // Nothing changed since the last frame: this runs every frame, so it must cost nothing then.
                if(current==art.Left){if(art.LeftNew)count++;continue;}
                // The opened home storage chest is its own picture (SetHomeStorageOpen), not a capture to replace.
                if(current!=null&&HomeStorageOpen&&current==openHomeStorageSprite){art.Left=current;art.LeftNew=current.name.StartsWith("loose:",StringComparison.Ordinal);if(art.LeftNew)count++;continue;}
                art.Left=current;art.LeftNew=false;
                if(current==null)continue;
                // Another part of the game may have put a different original picture here (the fountain starts to run): that is the picture to replace.
                if(!current.name.StartsWith("loose:",StringComparison.Ordinal)){art.Sprite=current;art.Material=art.Renderer.sharedMaterial;}
                if(art.Sprite.texture!=null&&BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames("loose:"+art.Sprite.texture.name,out var frames))
                {
                    // A new picture is as large as its original (stored at 1x, 32 per unit, since 0.75), larger (a figure is taller) or smaller (cut out of a large ground picture, or empty where new tiles took its place): its pivot marks where the corner of the original lies.
                    art.Renderer.sprite=frames[0];art.Renderer.sharedMaterial=catalog.straightMaterial;art.LeftNew=true;count++;
                }
                // The coast overlays move: they become style-2 stamps (with or without an empty loose entry for the capture).
                if(CoastScript(art.Script))CoastStamp(art);
                art.Left=art.Renderer.sprite;
            }
            capturedLoose=count;
        }
        // ---- The style-2 art of 0.75 (BOUWPLAN-V2 step 8) for what was still drawn with the original pictures. ----
        // Every id below is a sheet of PixelArtLibrary (the new ones at 32 pixels per unit, 1x). Where an id is missing, the nearest
        // style-2 picture stands in; only where style 2 has nothing at all does the original stay (it is then reported in the log once).
        /// <summary>One frame of a style-2 sheet, or null when the sheet (or that frame) is not there.</summary>
        private static Sprite Frame(string id,int frame)=>frame>=0&&BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames(id,out var frames)&&frame<frames.Count?frames[frame]:null;
        /// <summary>All frames of a style-2 sheet when it has at least least frames, or null.</summary>
        private static IReadOnlyList<Sprite> Frames(string id,int least=1)=>BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames(id,out var frames)&&frames.Count>=least?frames:null;
        private static readonly HashSet<string> missingArtLogged=new HashSet<string>(StringComparer.Ordinal);
        private static void MissingArt(string what){if(missingArtLogged.Add(what))Debug.LogWarning("Style-2 art missing, nearest picture shown instead: "+what);}
        // The opened home storage chest: its own style-2 picture, laid on the place of the closed one (same corner, same scale).
        private const string StockChestOpenLoose="loose:stock_chest_open";
        /// <summary>The opened home storage chest in style 2: loose:stock_chest_open, else the opened chest of the maps (ChestOpenLoose).</summary>
        private Sprite OpenHomeStorageLoose(out bool own)
        {
            var fresh=Loose(StockChestOpenLoose);own=fresh!=null;if(own)return fresh;
            MissingArt(StockChestOpenLoose);return Loose(ChestOpenLoose);
        }
        /// <summary>
        /// One tile of gate bars in style 2 (objects:gatebars, 32 world px, pivot in the centre) for a gate drawn by AddGate, with the
        /// transform scale that makes it 32 world px. The crystal gates of the depths (diepte_gate.gd) take the same bars in their
        /// violet (OPEN_COLOR of diepte_gate.gd): style 2 has no crystal gate of its own. Null only when the sheet is missing.
        /// </summary>
        private Sprite GateTile(FoundationValue node,string sheet,int frame,out float scale)
        {
            scale=2;var tile=Frame("objects:gatebars",0);
            if(tile==null){MissingArt("objects:gatebars");return null;}
            float width=tile.rect.width/tile.pixelsPerUnit;scale=width>0?1f/width:1;return tile;
        }
        private static readonly Color DiepteGateColour=new Color(.8f,.6f,1f);
        /// <summary>
        /// A floor or wall tile of the player home in style 2. Floors: home:floor&lt;kind&gt;:&lt;shade&gt;, shade 1 with a wall above,
        /// 2 with a wall to the left, 3 both; walls: home:wallface&lt;kind&gt; where a floor lies below, home:walltop&lt;kind&gt; elsewhere.
        /// The 4x4 frames repeat by cell (frame (y&amp;3)*4+(x&amp;3), faces x&amp;3). Kind 0 of the same part stands in for a missing kind.
        /// </summary>
        private Sprite HomeSurface(bool wall,int kind,int x,int y,Func<int,int,bool> floorAt)
        {
            int tile=(y&3)*4+(x&3);
            if(wall)
            {
                if(floorAt(x,y+1))return Frame("home:wallface"+kind,x&3)??Frame("home:wallface0",x&3)??Frame("home:walltop"+kind,tile);
                return Frame("home:walltop"+kind,tile)??Frame("home:walltop0",tile);
            }
            int shade=(floorAt(x,y-1)?0:1)+(floorAt(x-1,y)?0:2);
            return Frame("home:floor"+kind+":"+shade,tile)??Frame("home:floor"+kind+":0",tile)??Frame("home:floor0:"+shade,tile);
        }
        /// <summary>One furniture piece of the player home in style 2: home:&lt;kind&gt;, frame = tint 0-2 (64x64, pivot 0.5/0.25 like furniture:kind:tint).</summary>
        private Sprite HomeFurniture(string kind,int tint)=>Frame("home:"+kind,tint)??Frame("home:"+kind,0);
        /// <summary>A woven rug of the player home in style 2: home:rug, frame = tint (128x64, pivot in the centre).</summary>
        private Sprite HomeRug(int tint)=>Frame("home:rug",tint)??Frame("home:rug",0);
        // The memory residents of world_memory.gd PLACES, by their frame: each has its own style-2 figure people:wm_<role>.
        private static readonly string[] MemoryRoles={"miner","gardener","hearth","lamplighter","carrier","caravan","reader","courier"};
        /// <summary>The style-2 figure of a memory resident: people:wm_&lt;role&gt;, or a village worker of style 2 when that figure is missing.</summary>
        private string MemorySheet(int roleFrame)
        {
            string own="wm_"+MemoryRoles[Mathf.Clamp(roleFrame,0,MemoryRoles.Length-1)];
            if(PeopleSheets(own)!=null)return own;
            MissingArt("people:"+own);return "op_courier";
        }
        /// <summary>The work tool of a memory resident in style 2: a hand layer with its own work loop, frame k = the body's idle frame.</summary>
        private static Sprite MemoryTool(string sheet,string view,bool restBowl,int k)
        {
            var tool=restBowl?Frame("people:"+sheet+":"+view+":tool_rest",k):null;
            return tool??Frame("people:"+sheet+":"+view+":tool",k)??Frame("people:"+sheet+":down:tool",k);
        }
        // Where steam and water leave the style-2 tools, measured per idle frame from the down view (frame px; feet on row 90, middle x 32):
        // the soup surface of the hearth (x from, x to, y) and the rose of the gardener's can (x, y).
        private static readonly Vector3Int[] HearthSoup={new Vector3Int(41,50,78),new Vector3Int(42,50,77),new Vector3Int(41,50,77),new Vector3Int(43,48,77)};
        private static readonly Vector2Int[] GardenerSpout={new Vector2Int(54,75),new Vector2Int(55,78),new Vector2Int(55,82),new Vector2Int(55,78)};
        /// <summary>
        /// The transform scale that shows a style-2 frame from a hook exactly as wide as the original frame it replaces (shown at
        /// originalScale), derived from both sprites' rect and pixels per unit: the same for the 2x sheets at 64 ppu of 0.74 and for the sheets
        /// stored again at 1x (D3, 0.75).
        /// </summary>
        private static float FitScale(Sprite fresh,Sprite original,float originalScale)
        {
            if(fresh==null||original==null)return originalScale;
            float freshWidth=fresh.rect.width/fresh.pixelsPerUnit,originalWidth=original.rect.width/original.pixelsPerUnit;
            return freshWidth>0&&originalWidth>0?originalScale*originalWidth/freshWidth:originalScale;
        }
        /// <summary>
        /// One frame of a supper prop in style 2: ls_table to supper:table, ls_net to supper:net, ls_stove to supper:stove,
        /// ls_items to supper:items (the 16-px icon:ls_items stands in) and ls_notice to supper:notice. Any density: the caller scales it with FitScale.
        /// </summary>
        private Sprite SupperProp(string sheet,int frame)
        {
            string id=sheet=="ls_table"?"supper:table":sheet=="ls_net"?"supper:net":sheet=="ls_stove"?"supper:stove":sheet=="ls_items"?"supper:items":sheet=="ls_notice"?"supper:notice":null;
            if(id==null)return null;
            var fresh=Frame(id,sheet=="ls_notice"?0:frame);if(fresh!=null)return fresh;
            if(sheet=="ls_items"&&(fresh=BlueMapMigration.Completion.PixelIcons.Sprite("ls_items",frame))!=null)return fresh;
            MissingArt(id);return null;
        }
        // ---- The coast in motion (coast_scenery.gd, coastal_region_scenery.gd): the captured overlay is replaced by style-2 stamps that move. ----
        private sealed class CoastMark{public SpriteRenderer Renderer;public IReadOnlyList<Sprite> Frames;public char Kind;public Vector2 At;public float Seed;public int Shown=-1;}
        private readonly List<CoastMark> coastMarks=new List<CoastMark>();
        private readonly HashSet<CapturedArt> coastStamped=new HashSet<CapturedArt>();
        /// <summary>How many style-2 coast stamps stand on this map (waves, wind grass, gulls, reeds, rails, buoys, ripples, details).</summary>
        public int CoastStamps=>coastMarks.Count;
        private static bool CoastScript(string script)=>script!=null&&(script.EndsWith("/coast_scenery.gd",StringComparison.Ordinal)||script.EndsWith("/coastal_region_scenery.gd",StringComparison.Ordinal));
        private static readonly Dictionary<string,int[]> CoastDetails=new Dictionary<string,int[]>(StringComparer.Ordinal)
        {
            {"river_mouth",new[]{9,8,13,23,8,31,54,11,63,26,51,32}},
            {"harbor",new[]{9,9,20,25,26,7,62,9,62,28}},
            {"headland",new[]{14,15,22,23,28,12,39,16,46,30,52,27}},
        };
        private char MapCell(int x,int y)
        {
            var rows=snapshot.MapData.Require("rows").Items;if(y<0||y>=rows.Count)return ' ';
            string row=rows[y].AsString();return x>=0&&x<row.Length?row[x]:' ';
        }
        private SpriteRenderer CoastRenderer(Transform root,string name,int order)
        {
            var node=new GameObject(name);node.transform.SetParent(root,false);
            var renderer=node.AddComponent<SpriteRenderer>();renderer.sharedMaterial=catalog.straightMaterial;renderer.sortingOrder=order;return renderer;
        }
        private void AddCoastMark(Transform root,int order,char kind,IReadOnlyList<Sprite> frames,Vector2 at,float seed,float turn=0)
        {
            var renderer=CoastRenderer(root,"Coast stamp "+kind,order);renderer.sprite=frames[0];
            renderer.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(Mathf.Round(at.x),Mathf.Round(at.y)));
            if(turn!=0)renderer.transform.localRotation=Quaternion.Euler(0,0,turn);
            coastMarks.Add(new CoastMark{Renderer=renderer,Frames=frames,Kind=kind,At=at,Seed=seed});
        }
        /// <summary>
        /// A captured coast overlay is replaced by animated style-2 stamps, placed by the rules of coast_scenery.gd and
        /// coastal_region_scenery.gd from the rows of this map (tide_cove: the rows of its tide). The stamps hang under the capture node,
        /// so they show and hide with it; the capture itself is hidden unless it already shows an (empty) loose picture.
        /// True when this took the capture over; false (the capture stays) only when a coast sheet is missing.
        /// </summary>
        private bool CoastStamp(CapturedArt art)
        {
            bool shore=art.Script.EndsWith("/coast_scenery.gd",StringComparison.Ordinal),region=art.Script.EndsWith("/coastal_region_scenery.gd",StringComparison.Ordinal);
            if(!shore&&!region)return false;
            if(!coastStamped.Contains(art))
            {
                string map=snapshot.MapId;var rows=snapshot.MapData.Require("rows").Items;
                IReadOnlyList<Sprite> side=null,corner=null,grass=null,gull=null,detail=null,reed=null,rope=null,post=null,buoy=null,ripple=null;
                if(shore){side=Frames("coast:wave_side",8);corner=Frames("coast:wave_corner",8);grass=Frames("coast:windgrass",5);gull=Frames("coast:gull",4);if(side==null||corner==null||grass==null||gull==null){MissingArt("coast:wave_side/wave_corner/windgrass/gull");return false;}}
                else
                {
                    string kind=map=="river_mouth"?"coast:rg_flowers":map=="harbor"?"coast:rg_driftwood":map=="headland"?"coast:rg_tufts":null;
                    if(kind!=null&&(detail=Frames(kind))==null){MissingArt(kind);return false;}
                    if(map=="river_mouth"&&((reed=Frames("coast:rg_reeds",5))==null||(rope=Frames("coast:rail_rope"))==null||(post=Frames("coast:rail_post"))==null)){MissingArt("coast:rg_reeds/rail_rope/rail_post");return false;}
                    if(map=="headland"&&(buoy=Frames("coast:buoy",8))==null){MissingArt("coast:buoy");return false;}
                    if(map=="harbor"&&(ripple=Frames("coast:ripple",4))==null){MissingArt("coast:ripple");return false;}
                }
                coastStamped.Add(art);
                var root=new GameObject(shore?"Coast stamps":"Coastal region stamps").transform;root.SetParent(art.Renderer.transform,false);
                // The capture node stands on the corner of its picture; the stamps use map pixels, so their root is the map's top-left corner.
                root.localPosition=-art.Renderer.transform.localPosition;int order=art.Renderer.sortingOrder;
                if(shore)
                {
                    int waves=0;
                    for(int y=0;y<rows.Count;y++)
                    {
                        string row=rows[y].AsString();
                        for(int x=0;x<row.Length;x++)
                        {
                            if(row[x]=='8')
                            {
                                int ix=0,iy=0;
                                foreach(var step in new[]{new Vector2Int(-1,0),new Vector2Int(1,0),new Vector2Int(0,-1),new Vector2Int(0,1)})
                                {char next=MapCell(x+step.x,y+step.y);if(next=='4'||next=='5'||next=='6'){ix+=step.x;iy+=step.y;}}
                                if((ix==0&&iy==0)||(x+y)%2!=0)continue;
                                ix=Math.Sign(ix);iy=Math.Sign(iy);bool diagonal=ix!=0&&iy!=0;
                                // Inward drawn UP (side) or UP-LEFT (corner); clockwise quarter turns for the other ways (y down).
                                int quarter=diagonal?(ix<0&&iy<0?0:ix>0&&iy<0?1:ix>0&&iy>0?2:3):(iy<0?0:ix>0?1:iy>0?2:3);
                                AddCoastMark(root,order,'w',diagonal?corner:side,new Vector2((x+.5f)*32,(y+.5f)*32),waves++,-90*quarter);
                            }
                            else if(row[x]=='6'&&(x*3+y)%13==0)AddCoastMark(root,order,'g',grass,new Vector2((x+.5f)*32,(y+.5f)*32),0);
                        }
                    }
                    for(int i=0;i<3;i++)AddCoastMark(root,order,'u',gull,Vector2.zero,i);
                }
                else
                {
                    if(detail!=null&&CoastDetails.TryGetValue(map,out var points))
                        for(int i=0;i+1<points.Length;i+=2){char cell=MapCell(points[i],points[i+1]);if(cell=='6'||cell=='5')AddCoastMark(root,order,'d',detail,new Vector2((points[i]+.5f)*32,(points[i+1]+.5f)*32),0);}
                    if(map=="river_mouth")
                    {
                        for(int y=4;y<snapshot.Height-4;y+=3)for(int x=3;x<snapshot.Width-3;x++)
                            if(MapCell(x,y)=='6'&&MapCell(x+1,y)=='8'&&(x+y)%3==0)AddCoastMark(root,order,'r',reed,new Vector2((x+.5f)*32,(y+.5f)*32-5),0);
                        foreach(float y in new[]{18f*32,20f*32})
                        {
                            for(int x=22;x<41;x++)AddCoastMark(root,order,'s',rope,new Vector2(x*32,y),0);
                            for(int x=22;x<42;x+=3)AddCoastMark(root,order,'s',post,new Vector2(x*32,y),0);
                        }
                    }
                    if(map=="headland")foreach(var tile in new[]{new Vector2(67,20),new Vector2(65,29)})AddCoastMark(root,order,'b',buoy,tile*32+new Vector2(16,0),tile.y);
                    if(map=="harbor")for(int i=0;i<5;i++)AddCoastMark(root,order,'p',ripple,Vector2.zero,i);
                }
            }
            // An (empty) loose picture already took the capture's place; otherwise the capture is hidden behind its stamps.
            if(art.Renderer.sprite==null||!art.Renderer.sprite.name.StartsWith("loose:",StringComparison.Ordinal))art.Renderer.enabled=false;
            return true;
        }
        /// <summary>Moves the coast stamps: the same clock and formulas as coast_scenery.gd and coastal_region_scenery.gd, in whole pixels.</summary>
        private void TickCoast(double clock)
        {
            if(coastMarks.Count==0)return;float t=(float)clock;
            foreach(var mark in coastMarks)
            {
                if(mark.Renderer==null)continue;int frame=0;
                switch(mark.Kind)
                {
                    case 'w':{float phase=Mathf.Repeat(t*.15f+mark.Seed*.21f,1);frame=Mathf.FloorToInt(phase*8);break;}
                    case 'g':frame=Mathf.Clamp(Mathf.RoundToInt(Mathf.Sin(t*1.3f+mark.At.x*.02f)*2),-2,2)+2;break;
                    case 'r':frame=Mathf.Clamp(Mathf.RoundToInt(Mathf.Sin(t+mark.At.y)*1.5f),-2,2)+2;break;
                    case 'b':frame=Mathf.FloorToInt(Mathf.Repeat((t*1.2f+mark.Seed)/(2*Mathf.PI),1)*8);break;
                    case 'u':
                    {
                        int i=(int)mark.Seed;frame=((Mathf.FloorToInt(t*6+i*1.3f))%4+4)%4;
                        var at=new Vector2(snapshot.Width*32-190+i*30+Mathf.Sin(t*.25f+i)*46,120+i*42+Mathf.Sin(t*.9f+i)*5);
                        mark.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(Mathf.Round(at.x),Mathf.Round(at.y)));break;
                    }
                    case 'p':
                    {
                        int i=(int)mark.Seed;frame=Mathf.Clamp(Mathf.FloorToInt((Mathf.Sin(t+i)+1)*2),0,3);
                        var at=new Vector2((41+i*2)*32,(35+Mathf.Sin(t*.5f+i)*.15f)*32);
                        mark.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(Mathf.Round(at.x),Mathf.Round(at.y)));break;
                    }
                }
                frame=Mathf.Clamp(frame,0,mark.Frames.Count-1);
                if(frame!=mark.Shown){mark.Shown=frame;mark.Renderer.sprite=mark.Frames[frame];}
            }
        }
        /// <summary>The sorting order of the first capture drawn by this script (for drawings that belong just above it), or fallback.</summary>
        public int CaptureOrder(string scriptEnd,int fallback)
        {
            foreach(var item in capturedArt)if(item.Renderer!=null&&item.Script!=null&&item.Script.EndsWith(scriptEnd,StringComparison.Ordinal))return item.Renderer.sortingOrder;
            return fallback;
        }
        // ---- The waterfall: 8 style-2 frames (objects:waterfall, node in the middle of each frame) with the foam in them. ----
        private const string WaterfallFrames="objects:waterfall";
        // Stand-in when those frames are missing: the style-2 still with the moving foam of water_art.gd fall() on it.
        private readonly List<RouteWorldController.FoamMark> foamMarks=new List<RouteWorldController.FoamMark>();
        private readonly Dictionary<MovingArt,List<SpriteRenderer>> foamPools=new Dictionary<MovingArt,List<SpriteRenderer>>();
        private Sprite foamPixel;private Texture2D foamTexture;
        /// <summary>Moves the foam over the still waterfall picture of the new look (only while the 8 frames are missing); clock in seconds.</summary>
        private void WaterfallFoam(MovingArt item,double clock)
        {
            if(foamPixel==null){foamTexture=new Texture2D(1,1,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};foamTexture.SetPixel(0,0,Color.white);foamTexture.Apply(false,true);foamPixel=Sprite.Create(foamTexture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);owned.Add(foamPixel);}
            if(!foamPools.TryGetValue(item,out var pool)){pool=new List<SpriteRenderer>();foamPools[item]=pool;}
            int count=RouteWorldController.WaterfallFoam(clock,foamMarks);
            for(int i=0;i<count;i++)
            {
                if(i==pool.Count){var go=new GameObject("Waterfall foam");go.transform.SetParent(item.Renderer.transform,false);var made=go.AddComponent<SpriteRenderer>();made.sprite=foamPixel;made.sharedMaterial=catalog.straightMaterial;pool.Add(made);}
                var mark=foamMarks[i];var r=pool[i];r.enabled=true;r.color=mark.Colour;r.sortingLayerID=item.Renderer.sortingLayerID;r.sortingOrder=item.Renderer.sortingOrder+1;
                // The parent is the still: its corner lies at node+WaterfallCorner and its scale is 1; the marks are relative to the node.
                r.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(mark.Rect.x+mark.Rect.width/2f,mark.Rect.y+mark.Rect.height/2f)-WaterfallCorner);
                r.transform.localScale=new Vector3(mark.Rect.width/32f,mark.Rect.height/32f,1);
            }
            for(int i=count;i<pool.Count;i++)pool[i].enabled=false;
        }
        private void HideFoam(MovingArt item){if(foamPools.TryGetValue(item,out var pool))foreach(var r in pool)if(r!=null)r.enabled=false;}
        // ---- The lamp of the player home: its warm (light 0) or sea (light 1) glow and the light it throws (house_furniture.gd); nothing at light 2. ----
        private sealed class HomeLamp{public SpriteRenderer Glow,Light;public IReadOnlyList<Sprite> GlowFrames;}
        private readonly List<HomeLamp> homeLamps=new List<HomeLamp>();
        private Texture2D lampLightTexture;private Sprite lampLightSprite;private Material lampLightWarm,lampLightSea;private int homeLightDefault;
        private void AddHomeLamp(SpriteRenderer lamp,bool fresh)
        {
            var made=new HomeLamp();
            var glowFrames=fresh?Frames("home:lampglow",2):null;
            if(glowFrames!=null)
            {
                var glow=new GameObject("Home lamp glow");glow.transform.SetParent(lamp.transform,false);
                made.Glow=glow.AddComponent<SpriteRenderer>();made.Glow.sharedMaterial=catalog.straightMaterial;made.Glow.sortingOrder=lamp.sortingOrder+1;made.GlowFrames=glowFrames;
            }
            else if(fresh)MissingArt("home:lampglow");
            var shader=Resources.Load<Shader>("BlueMapAdditive");
            if(shader!=null)
            {
                if(lampLightSprite==null)
                {
                    // The point light of house_furniture.gd (texture_scale 1.8) as hard rings, one texel per pixel, like the lamps of the atmosphere.
                    int size=RouteWorldController.LampPixels(1.8f);float half=size/2f;
                    lampLightTexture=new Texture2D(size,size,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};var pixels=new Color32[size*size];
                    for(int y=0;y<size;y++)for(int x=0;x<size;x++)pixels[y*size+x]=new Color(1,1,1,RouteWorldController.LampRingLevel(Vector2.Distance(new Vector2(x+.5f,y+.5f),new Vector2(half,half))/half));
                    lampLightTexture.SetPixels32(pixels);lampLightTexture.Apply(false,true);
                    lampLightSprite=Sprite.Create(lampLightTexture,new Rect(0,0,size,size),new Vector2(.5f,.5f),32);owned.Add(lampLightSprite);
                    lampLightWarm=new Material(shader){color=new Color32(0xef,0xd3,0x9a,255)};lampLightSea=new Material(shader){color=new Color32(0x9d,0xd0,0xd0,255)};
                }
                var light=new GameObject("Home lamp light");light.transform.SetParent(lamp.transform,false);
                light.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(0,-30))/Mathf.Max(.0001f,lamp.transform.localScale.x);
                made.Light=light.AddComponent<SpriteRenderer>();made.Light.sprite=lampLightSprite;made.Light.sharedMaterial=lampLightWarm;made.Light.sortingOrder=28001;
            }
            homeLamps.Add(made);
        }
        private void TickHomeLamps(double clock,FoundationGameState state)
        {
            if(homeLamps.Count==0)return;
            int light=homeLightDefault;
            try{if(state.Get("personal_home").TryGet("light",out var value))light=checked((int)value.AsInt64());}catch(Exception){}
            float energy=.22f+Mathf.Sin((float)clock*.9f)*.012f;
            foreach(var lamp in homeLamps)
            {
                if(lamp.Glow!=null){lamp.Glow.enabled=light<2;if(light<2)lamp.Glow.sprite=lamp.GlowFrames[Mathf.Clamp(light,0,1)];}
                if(lamp.Light!=null)
                {
                    lamp.Light.enabled=light<2;var material=light==1?lampLightSea:lampLightWarm;if(lamp.Light.sharedMaterial!=material)lamp.Light.sharedMaterial=material;
                    var colour=material.color;colour.a=Mathf.Clamp01(energy)*.55f;material.color=colour;
                }
            }
        }
        // The style-2 chest pictures (loose, 1x at 32 ppu since 0.75, pivot at the top left corner) and where that corner lies from the chest node,
        // from the original closed (32x30) and opened (32x36) captures: both stand on the same bottom line, 18 px under the node.
        private const string ChestClosedLoose="loose:node-e3ad993aacf823a162a0",ChestOpenLoose="loose:node-87b868425e29af784b41";
        private static readonly Vector2 ChestClosedCorner=new Vector2(-16,-12),ChestOpenCorner=new Vector2(-16,-18);
        // The style-2 waterfall still (198x212, pivot at the top left corner) and where that corner lies from the node, from its original capture.
        private const string WaterfallLoose="loose:node-98a87084c9ac15767fb3";
        private static readonly Vector2 WaterfallCorner=new Vector2(-48,-58);
        private static Sprite Loose(string id)=>BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames(id,out var frames)&&frames.Count>0?frames[0]:null;
        // Which maps already said which nodes take the AddGate path, so the log says it once per map.
        private static readonly HashSet<string> gateMapsLogged=new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> gateNodes=new List<string>();
        private Sprite openHomeStorageSprite;private bool openHomeStorageNew,openHomeStorageOwn;
        private readonly Dictionary<string,FoundationValue> sourceNodes;
        private readonly FoundationValue art,sourceItems,sourceNpcs;
        public WorldAccessModel Access { get; set; }
        private readonly List<PortalArt> portals=new List<PortalArt>();
        private Sprite whitePixel,circlePixel;
        private Texture2D circleTexture;
        private readonly WorldHeatWindows heatWindows;
        public BlueMapMigration.Story.StorySourceVisuals StoryVisuals {get;private set;}
        private sealed class PortalArt {public FoundationValue Fields;public SpriteRenderer Fill;public SpriteRenderer[] Border,Sparkles;public Vector2 Origin,Size;}
        private readonly Dictionary<string,Sprite> capturedSprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string,ResidentArt> residents=new Dictionary<string,ResidentArt>(StringComparer.Ordinal);
        private readonly Dictionary<string,ResidentObjectArt> residentObjects=new Dictionary<string,ResidentObjectArt>(StringComparer.Ordinal);
        private readonly List<Texture2D> residentPrimitiveTextures=new List<Texture2D>();
        private readonly Dictionary<string,Vector2> sourceVisualOffsets=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        private readonly Dictionary<string,Sprite> residentFrames=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        private Sprite residentShadow;
        private Texture2D residentShadowTexture;
        private Sprite residentDot;
        private readonly FoundationGameState residentState;
        private sealed class ResidentArt
        { public GameObject Root;public UnityEngine.Rendering.SortingGroup Group;public SpriteRenderer Body,Shadow,Tool;public SpriteRenderer[] Effects;public Vector2 Position,Velocity;public int Frame,RoleFrame,Direction;public double Time;public float Scale=2;public bool Ghost;public string Sheet;
          // What the new look needs to draw this resident again: a figure with an own sheet, walking or not, and where the body stands.
          public bool Person,Walking;public Vector2 Centre;
          // The style-2 figure drawn for it (a memory resident: people:wm_<role>) and the scale PixelPerson shows it at.
          public string PixelSheet;public float PixelScale=2;
          // An animal driven as a resident (the forest cat Muis): its drawing of the new look, like a creature standing on the map.
          public bool Creature; }
        private sealed class ResidentObjectArt
        {public GameObject Root;public UnityEngine.Rendering.SortingGroup Group;public SpriteRenderer Body,Water,Line,Progress;public SpriteRenderer[] Steam;public Sprite FrameSprite;public int Frame;}
        /// <summary>People and creatures that stand or walk in the world, for looks that set figures apart from the scenery.</summary>
        public IEnumerable<GameObject> FigureObjects()
        {
            foreach(var item in moving)if((item.Kind=="npc"||item.Kind=="passive-enemy")&&item.Renderer!=null)yield return item.Renderer.gameObject;
            foreach(var resident in residents.Values)if(resident.Body!=null)yield return resident.Body.gameObject;
        }
        private sealed class MovingArt { public SpriteRenderer Renderer;public string Address,Sheet,Kind; public Vector2 Position,VisualOffset;public Vector2Int Cell;public float Scale;public bool Humanoid;public string UniqueKey;public int Icon;
            // True once it shows its drawing of the new look.
            public bool Pixel; }
        private bool pixelLook;
        /// <summary>How many animals and resting enemies on the map show their drawing of the new look.</summary>
        public int PixelCreatures {get;private set;}
        /// <summary>An animal or resting enemy: its drawing of the new look once the look is on and it has one.</summary>
        private void PixelCreature(MovingArt item)
        {
            if(item.Humanoid||item.Renderer==null||!pixelLook)return;
            var fresh=BlueMapMigration.Combat.EncounterPresentation.PixelFrame(item.Sheet,0);if(fresh==null)return;
            if(!item.Pixel){item.Pixel=true;PixelCreatures++;}
            if(item.Renderer.sprite!=fresh){item.Renderer.sprite=fresh;item.Renderer.sharedMaterial=catalog.straightMaterial;}
        }
        /// <summary>An animal driven as a resident (the forest cat Muis, npc_muis): its drawing of the new look for the current frame, at the same place and scale.</summary>
        private void ResidentCreature(ResidentArt r)
        {
            if(!pixelLook||r.Body==null)return;
            var fresh=BlueMapMigration.Combat.EncounterPresentation.PixelFrame(r.Sheet,r.Frame);if(fresh==null)return;
            if(r.Body.sprite!=fresh){r.Body.sprite=fresh;r.Body.sharedMaterial=catalog.straightMaterial;}
        }
        private static readonly string[] PeopleViews={"down","up","left"};
        private readonly Dictionary<string,IReadOnlyList<Sprite>[]> pixelPeople=new Dictionary<string,IReadOnlyList<Sprite>[]>(StringComparer.Ordinal);
        /// <summary>The sheets of one villager in the new look (per direction standing and walking), or null when that figure has none.</summary>
        private IReadOnlyList<Sprite>[] PeopleSheets(string sheet)
        {
            if(pixelPeople.TryGetValue(sheet,out var lists))return lists;
            var art=BlueMapMigration.Completion.PixelArtLibrary.Shared;
            if(art.TryFrames("people:"+sheet+":down:idle",out _))
            {
                lists=new IReadOnlyList<Sprite>[6];
                for(int view=0;view<3;view++)for(int part=0;part<2;part++)
                    if(!art.TryFrames("people:"+sheet+":"+PeopleViews[view]+":"+(part==0?"idle":"walk"),out lists[view*2+part]))throw new FormatException("Villager sheet is incomplete: "+sheet);
            }
            pixelPeople.Add(sheet,lists);return lists;
        }
        /// <summary>
        /// Shows a villager in the new look: direction 0 down, 1 up, 2 right (the left view mirrored), 3 left, as CharacterDraw.direction and
        /// ResidentMotionModel.Direction count them (2 when moving to larger x); the left views of style 2 face left. The new picture stands on its feet,
        /// the original is centred, so it is placed half an original figure lower. False when the original picture stays.
        /// </summary>
        private bool PixelPerson(SpriteRenderer body,string sheet,int direction,bool walking,double time,float scale,Vector2 centre)
        {
            var lists=pixelLook?PeopleSheets(sheet):null;
            if(lists==null){if(body.flipX)body.flipX=false;return false;}
            var frames=lists[(direction==1?1:direction>=2?2:0)*2+(walking?1:0)];
            body.sprite=frames[(int)(Math.Abs(time)*(walking?9:3))%frames.Count];body.sharedMaterial=catalog.straightMaterial;body.flipX=direction==2;
            body.transform.localScale=Vector3.one*(scale*.5f);body.transform.localPosition=FoundationCoordinates.ToUnity(centre+new Vector2(0,8*scale));
            return true;
        }
        private sealed class HomeStorageArt
        {
            public SpriteRenderer Renderer;
            public Sprite ClosedSprite;
            public Material ClosedMaterial;
            public Vector3 ClosedPosition,ClosedScale;
            public Vector2 SourcePosition;
            public int ClosedOrder;
        }
        // Parsed once: these values cannot be changed, and every map change used to read both files again.
        private static FoundationValue manifest,oracleData;
        public static FoundationValue Manifest {get{if(manifest==null){var file=Resources.Load<TextAsset>(ResourcePath);if(file==null)throw new FormatException("Original route art manifest is missing.");manifest=FoundationJson.ParsePlain(file.text);}return manifest;}}
        private static FoundationValue Oracle=>oracleData??(oracleData=FoundationOracleCache.Plain(FoundationOracleCache.Route)??throw new FormatException("Missing original route reference."));
        // The captured pictures loaded ahead (PreloadRoutine), by resource path; Unity keeps one copy of each, this only holds on to it.
        private static readonly Dictionary<string,Texture2D> preloaded=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
        /// <summary>How many captured pictures were loaded ahead and are held.</summary>
        public static int PreloadedTextures=>preloaded.Count;
        /// <summary>Lets go of the pictures loaded ahead (probes between cases; Unity unloads them when nothing else uses them).</summary>
        public static void ClearPreloaded()=>preloaded.Clear();
        /// <summary>
        /// Loading stage: loads the captured pictures of this map and scenario in the background (Resources.LoadAsync), all requests at
        /// once, then waiting for each in turn, yielding the request (a coroutine waits for it) and a float between from and to. The synchronous driver
        /// ignores those yields and reading the request's asset finishes the load in place, so the result is the same either way.
        /// Also parses the art lists once. Errors are left to the presentation itself, which reports them exactly as before.
        /// </summary>
        public static IEnumerator PreloadRoutine(FoundationWorldSnapshot snapshot,float from=0,float to=1,BlueMapMigration.Route.LoadingRun.Slice slice=null)
        {
            var all=PreloadList(snapshot);
            // Only the pictures of the map being entered stay held, so a long session does not keep every map's pictures in memory.
            if(snapshot!=null&&preloaded.Count>0){var keep=new HashSet<string>(all,StringComparer.Ordinal);foreach(var path in preloaded.Keys.ToList())if(!keep.Contains(path))preloaded.Remove(path);}
            var wanted=all.Where(path=>!(preloaded.TryGetValue(path,out var held)&&held!=null)).ToList();if(wanted.Count==0)yield break;
            slice=slice??new BlueMapMigration.Route.LoadingRun.Slice();
            // Every request is started first, so the files load side by side; then each is waited for in turn.
            var requests=new ResourceRequest[wanted.Count];for(int index=0;index<wanted.Count;index++)requests[index]=Resources.LoadAsync<Texture2D>(wanted[index]);
            for(int index=0;index<wanted.Count;index++)
            {
                string path=wanted[index];var request=requests[index];
                if(!request.isDone){yield return request;slice.Restart();}
                if(request.asset is Texture2D texture&&texture!=null)preloaded[path]=texture;
                if(slice.Due&&index+1<wanted.Count){yield return from+(to-from)*(index+1f)/wanted.Count;slice.Restart();}
            }
        }
        /// <summary>The resource paths of the captured pictures one map shows; empty when anything about the map is wrong.</summary>
        private static List<string> PreloadList(FoundationWorldSnapshot snapshot)
        {
            var paths=new List<string>();if(snapshot==null)return paths;
            try
            {
                var worldArt=WorldArtCatalog.For(snapshot);var selected=worldArt??Manifest;string folder=worldArt==null?"BlueMapRouteArt/":"BlueMapWorldArt/";
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var entry in selected.Require("nodes").Items)
                {
                    if(entry.Require("mapId").AsString()!=snapshot.MapId||(entry.TryGet("scenarioId",out var scenario)&&scenario.AsString()!=snapshot.ScenarioId))continue;
                    string name=entry.Require("file").AsString();if(name.Length<4)continue;
                    string path=folder+name.Substring(0,name.Length-4);
                    if(seen.Add(path))paths.Add(path);
                }
            }
            catch(Exception){paths.Clear();}
            return paths;
        }
        private static Texture2D CapturedTexture(string path)=>preloaded.TryGetValue(path,out var held)&&held!=null?held:Resources.Load<Texture2D>(path);
        public RouteSourcePresentation(Phase6Catalog catalog,FoundationWorldSnapshot snapshot,FoundationGameState state,Transform parent,WorldAccessModel access=null)
        {
            this.catalog=catalog;this.snapshot=snapshot;this.parent=parent;Access=access;residentState=state;
            art=Manifest;
            var oracle=Oracle.Require("catalogs");sourceItems=oracle.Require("items");sourceNpcs=oracle.Require("npcs");
            if(art.Require("schemaVersion").AsInt64()!=1||art.Require("tilePixels").AsInt64()!=32||art.Require("alphaMode").AsString()!="premultiplied")throw new FormatException("Original route art contract changed.");
            sourceNodes=snapshot.Root.Require("scene").Items.ToDictionary(Address,StringComparer.Ordinal);
            var worldArt=WorldArtCatalog.For(snapshot);var selectedArt=worldArt??art;
            string artFolder=worldArt==null?"BlueMapRouteArt/":"BlueMapWorldArt/";
            foreach(var entry in selectedArt.Require("nodes").Items)
            {
                if(entry.Require("mapId").AsString()!=snapshot.MapId||(entry.TryGet("scenarioId",out var scenario)&&scenario.AsString()!=snapshot.ScenarioId))continue;
                string address=entry.Require("address").AsString();
                if(!sourceNodes.TryGetValue(address,out var node))throw new FormatException("Captured original route node is absent: "+snapshot.MapId+"/"+address);
                if(Position(node)!=Pair(entry.Require("position")))throw new FormatException("Captured original object moved: "+address);
                if(node.Require("script").AsString()!=entry.Require("script").AsString())throw new FormatException("Captured route node script changed: "+address);
                var fields=node.Require("fields");
                // Chests and the waterfall are drawn below (AddChest, the fall station) with their style-2 pictures; gates by AddGate.
                if(node.Require("script").AsString().EndsWith("/chest.gd",StringComparison.Ordinal)||fields.TryGet("block_if",out _))continue;
                if(node.Require("script").AsString().EndsWith("/home_station.gd",StringComparison.Ordinal)&&fields.TryGet("obj",out var obj)&&obj.TryGet("role",out var role)&&((snapshot.MapId=="player_home"&&new[]{"bed","table","shelf"}.Contains(role.AsString()))||role.AsString()=="fall"))continue;
                string name=entry.Require("file").AsString();
                if(!capturedSprites.TryGetValue(name,out Sprite sprite))
                {
                    Texture2D texture=CapturedTexture(artFolder+name.Substring(0,name.Length-4));
                    if(texture==null||texture.width!=entry.Require("width").AsInt64()||texture.height!=entry.Require("height").AsInt64())throw new FormatException("Original route texture missing or resized: "+name);
                    sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(0,1),32,0,SpriteMeshType.FullRect);owned.Add(sprite);capturedSprites.Add(name,sprite);
                }
                Vector2 at=Pair(entry.Require("position")),offset=Pair(entry.Require("offset"));
                sourceVisualOffsets[address]=offset;
                int order=entry.Require("ground").AsBool()?-15000+checked((int)node.Require("address").Items[1].AsInt64()):Mathf.RoundToInt(at.y);
                var renderer=Node(address,sprite,at+offset,order,catalog.premultipliedMaterial);
                if(node.Require("script").AsString().EndsWith("/village_actor.gd",StringComparison.Ordinal))
                {
                    // A village worker captured as a standing picture: its feet are 20 original pixels under the node, the new figure stands there.
                    string worker=fields.TryGet("role",out var workerRole)&&workerRole.AsString()=="gardener"?"op_gardener":"op_courier";
                    moving.Add(new MovingArt{Renderer=renderer,Address=address,Position=at+new Vector2(0,4),Kind="captured-person",Sheet=worker,Scale=2,Humanoid=true});
                }
                else capturedArt.Add(new CapturedArt{Renderer=renderer,File=name,Script=node.Require("script").AsString(),Sprite=sprite,Material=renderer.sharedMaterial});
                if(node.Require("script").AsString().EndsWith("/stock_chest.gd",StringComparison.Ordinal))
                    homeStorage.Add(new HomeStorageArt{Renderer=renderer,ClosedSprite=renderer.sprite,ClosedMaterial=renderer.sharedMaterial,ClosedPosition=renderer.transform.localPosition,ClosedScale=renderer.transform.localScale,ClosedOrder=renderer.sortingOrder,SourcePosition=at});
                CapturedNodes++;
            }
            foreach(var node in snapshot.Root.Require("scene").Items)
            {
                string script=node.Require("script").AsString();string address=Address(node);
                if(node.Require("fields").TryGet("block_if",out _))AddGate(node,address);
                else if(script.EndsWith("/portal.gd",StringComparison.Ordinal))AddPortal(node,address);
                else if(script.EndsWith("/npc.gd",StringComparison.Ordinal))AddActor(node,address,false);
                else if(script.EndsWith("/enemy.gd",StringComparison.Ordinal))AddActor(node,address,true);
                else if(script.EndsWith("/pickup.gd",StringComparison.Ordinal))AddPickup(node,address);
                else if(script.EndsWith("/chest.gd",StringComparison.Ordinal))AddChest(node,address);
                else if(script.EndsWith("/home_station.gd",StringComparison.Ordinal))
                {
                    var fields=node.Require("fields");if(fields.TryGet("obj",out var obj)&&obj.TryGet("role",out var role)&&role.AsString()=="fall")
                    {
                        Vector2 at=Position(node);var r=Node(address,catalog.GetSprite("generated:waterfall:0"),at,Mathf.RoundToInt(at.y),null);
                        moving.Add(new MovingArt{Renderer=r,Address=address,Position=at,Kind="waterfall",Sheet="generated"});
                    }
                }
            }
            if(snapshot.MapId=="player_home")AddHome(state);
            if(snapshot.MapId=="village")AddHomeCat();
            if(gateNodes.Count>0&&gateMapsLogged.Add(snapshot.MapId+"/"+snapshot.ScenarioId))
                Debug.Log("Route gate drawn by AddGate: map="+snapshot.MapId+" scenario="+snapshot.ScenarioId+" nodes="+String.Join(", ",gateNodes));
            heatWindows=new WorldHeatWindows(catalog,snapshot.MapId,parent);
            StoryVisuals=new BlueMapMigration.Story.StorySourceVisuals(catalog,snapshot,objects);
            Tick(0,state);
        }
        public static string Address(FoundationValue node)=>String.Join("/",node.Require("address").Items.Select(v=>v.Kind=="string"?v.AsString():v.AsInt64().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        private static Vector2 Pair(FoundationValue value)=>new Vector2((float)value.Items[0].AsDouble(),(float)value.Items[1].AsDouble());
        private static Vector2 Position(FoundationValue node)=>FoundationCoordinates.Vector(node.Require("globalTransform").Require("origin"));
        private SpriteRenderer Node(string address,Sprite sprite,Vector2 at,int order,Material material)
        {
            if(sprite==null)throw new FormatException("Original route sprite absent: "+address);
            var go=new GameObject("Original route art "+address);go.transform.SetParent(parent,false);go.transform.localPosition=FoundationCoordinates.ToUnity(at);
            var renderer=go.AddComponent<SpriteRenderer>();if(material==null)catalog.Apply(renderer,sprite);else{renderer.sprite=sprite;renderer.sharedMaterial=material;}renderer.sortingOrder=order;
            if(objects.ContainsKey(address))throw new FormatException("Duplicate source visual: "+address);objects.Add(address,go);return renderer;
        }
        private Sprite Sheet(string sheet,int column,int row,Vector2Int cell)
        {
            var full=catalog.GetSprite("image:assets/pixel_"+sheet+".png");int density=2;
            if(sheet=="items_equipment"){full=catalog.GetSprite("image:generated:equipment-icons");density=1;}
            if(full==null){full=catalog.GetSprite("image:assets/"+sheet+".png");density=1;}
            if(full==null)throw new FormatException("Original sheet missing: "+sheet);
            int width=cell.x*density,height=cell.y*density;
            int columns=Mathf.FloorToInt(full.rect.width/width),rows=Mathf.FloorToInt(full.rect.height/height);
            column=Mathf.Clamp(column,0,Mathf.Max(0,columns-1));row=Mathf.Clamp(row,0,Mathf.Max(0,rows-1));
            var sprite=Sprite.Create(full.texture,new Rect(full.rect.x+column*width,full.rect.y+full.rect.height-(row+1)*height,width,height),Vector2.one*.5f,32*density);owned.Add(sprite);return sprite;
        }
        private void AddGate(FoundationValue node,string address)
        {
            var fields=node.Require("fields");Vector2 size=FoundationCoordinates.Vector(fields.Require("size_tiles"));Vector2 at=Position(node);
            string sheet=node.Require("script").AsString().EndsWith("/diepte_gate.gd",StringComparison.Ordinal)?"depths_objects":"gate";int frame=sheet=="gate"?0:2;
            gateNodes.Add(address+" ("+node.Require("script").AsString()+" "+(int)size.x+"x"+(int)size.y+")");
            var tile=GateTile(node,sheet,frame,out float tileScale);bool fresh=tile!=null;
            float scale=fresh&&tileScale>0?tileScale:2;
            var renderer=Node(address,fresh?tile:Sheet(sheet,frame,0,new Vector2Int(16,16)),at,Mathf.RoundToInt(at.y),fresh?catalog.straightMaterial:null);renderer.transform.localScale=Vector3.one*scale;
            if(fresh&&sheet!="gate")renderer.color=DiepteGateColour;
            // Every leaf stands one tile (32 world px) further, whatever scale the tile needs: the leaves are children of the scaled first tile.
            for(int y=0;y<(int)size.y;y++)for(int x=0;x<(int)size.x;x++)
            {
                if(x==0&&y==0)continue;
                var piece=new GameObject("Original gate leaf");piece.transform.SetParent(renderer.transform,false);piece.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(x*32,y*32))/scale;
                var part=piece.AddComponent<SpriteRenderer>();if(fresh){part.sprite=renderer.sprite;part.sharedMaterial=catalog.straightMaterial;part.color=renderer.color;}else catalog.Apply(part,renderer.sprite);part.sortingOrder=renderer.sortingOrder;
            }
        }
        private SpriteRenderer Rectangle(Transform owner,Rect rect,int depth)
        {
            if(whitePixel==null){whitePixel=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),Vector2.one*.5f,Texture2D.whiteTexture.width);owned.Add(whitePixel);}
            var child=new GameObject("Original doorway light");child.transform.SetParent(owner,false);child.transform.localPosition=FoundationCoordinates.ToUnity(rect.center);child.transform.localScale=new Vector3(rect.width/32,rect.height/32,1);
            var renderer=child.AddComponent<SpriteRenderer>();renderer.sprite=whitePixel;renderer.sharedMaterial=catalog.straightMaterial;renderer.sortingOrder=depth;return renderer;
        }
        private void AddPortal(FoundationValue node,string address)
        {
            var fields=node.Require("fields");var rect=fields.Require("rect");Vector2 origin=FoundationCoordinates.Vector(rect.Require("position")),size=FoundationCoordinates.Vector(rect.Require("size"));
            var root=new GameObject("Original portal light "+address);root.transform.SetParent(parent,false);root.transform.localPosition=FoundationCoordinates.ToUnity(origin);objects.Add(address,root);
            int depth=-14000;var fill=Rectangle(root.transform,new Rect(Vector2.zero,size),depth);
            var border=new[]{Rectangle(root.transform,new Rect(0,0,size.x,2),depth),Rectangle(root.transform,new Rect(0,size.y-2,size.x,2),depth),Rectangle(root.transform,new Rect(0,0,2,size.y),depth),Rectangle(root.transform,new Rect(size.x-2,0,2,size.y),depth)};
            var sparks=new SpriteRenderer[3];
            if(circlePixel==null)
            {
                circleTexture=new Texture2D(4,4,TextureFormat.RGBA32,false,true);circleTexture.filterMode=FilterMode.Point;
                var pixels=new Color32[16];for(int y=0;y<4;y++)for(int x=0;x<4;x++)pixels[y*4+x]=new Color32(255,255,255,(byte)(((x-1.5f)*(x-1.5f)+(y-1.5f)*(y-1.5f)<=4)?255:0));
                circleTexture.SetPixels32(pixels);circleTexture.Apply(false,false);circlePixel=Sprite.Create(circleTexture,new Rect(0,0,4,4),Vector2.one*.5f,32);owned.Add(circlePixel);
            }
            for(int i=0;i<3;i++){var sparkle=new GameObject("Original portal spark");sparkle.transform.SetParent(root.transform,false);sparks[i]=sparkle.AddComponent<SpriteRenderer>();sparks[i].sprite=circlePixel;sparks[i].sharedMaterial=catalog.straightMaterial;sparks[i].sortingOrder=depth+1;}
            portals.Add(new PortalArt{Fields=fields,Fill=fill,Border=border,Sparkles=sparks,Origin=origin,Size=size});
        }
        private void AddActor(FoundationValue node,string address,bool enemy)
        {
            var fields=node.Require("fields");var data=fields.Require("data");string sheet=data.Require("sheet").AsString();
            float scale=data.TryGet("scale",out var size)?(float)size.AsDouble():2;Vector2Int cell=new Vector2Int(data.TryGet("cell",out var c)?checked((int)c.AsInt64()):16,16);cell.y=cell.x;
            bool human=catalog.GetSprite(sheet+":down:idle")!=null;
            Sprite sprite=human?catalog.GetSprite(sheet+":down:idle"):Sheet(sheet,0,0,cell);
            Vector2 at=Position(node);float drop=enemy?0:14-7*scale;
            var renderer=Node(address,sprite,at+new Vector2(0,drop),Mathf.RoundToInt(at.y),null);
            // Sheet() uses 32 world pixels per unit, i.e. original legacy scale=1.
            renderer.transform.localScale=Vector3.one*(human?scale*.5f:scale);
            moving.Add(new MovingArt{Renderer=renderer,Address=address,Position=at+new Vector2(0,drop),VisualOffset=new Vector2(0,drop),Kind=enemy?"passive-enemy":"npc",Sheet=sheet,Cell=cell,Scale=scale,Humanoid=human});NativeActors++;
        }
        private void AddPickup(FoundationValue node,string address)
        {
            var fields=node.Require("fields");SpawnPickup(address,fields.Require("item").AsString(),Position(node),fields.Require("unique_key").AsString());
        }
        /// <summary>A thing on the ground: its icon of the new look once the look is on (as large as the original, under the same scale).</summary>
        private void PickupLook(MovingArt art)
        {
            if(art.Renderer==null||!pixelLook)return;var fresh=BlueMapMigration.Completion.PixelIcons.Sprite(art.Sheet,art.Icon);
            if(fresh!=null){art.Renderer.sprite=fresh;art.Renderer.sharedMaterial=catalog.straightMaterial;art.Pixel=true;}
        }
        /// <summary>How many things on the ground show their icon of the new look.</summary>
        public int PixelPickups{get{int count=0;foreach(var art in moving)if(art.Kind=="pickup"&&art.Pixel&&art.Renderer!=null)count++;return count;}}
        /// <summary>Takes a thing that was laid on the ground at runtime away again; false when it is not there.</summary>
        public bool RemovePickup(string address)
        {
            int at=moving.FindIndex(art=>art.Kind=="pickup"&&art.Address==address);if(at<0)return false;moving.RemoveAt(at);
            if(objects.TryGetValue(address,out var node)){objects.Remove(address);if(node!=null){node.SetActive(false);UnityEngine.Object.Destroy(node);}}
            NativePickups--;return true;
        }
        /// <summary>A runtime drop uses the same retained source item atlas and motion path as an authored pickup.</summary>
        public void SpawnPickup(string address,string item,Vector2 sourcePosition,string uniqueKey="")
        {
            if(string.IsNullOrWhiteSpace(address))throw new ArgumentException("A pickup source address is required.",nameof(address));
            if(string.IsNullOrEmpty(item))throw new ArgumentException("A pickup item is required.",nameof(item));
            if(!float.IsFinite(sourcePosition.x)||!float.IsFinite(sourcePosition.y))throw new ArgumentOutOfRangeException(nameof(sourcePosition));
            string sheet=item=="coin"?"coin":item=="heart"?"heart":"items";int frame=0;
            if(item!="coin"&&item!="heart"&&ContentExtensions.Merge("items",sourceItems).TryGet(item,out var info)){sheet=info.TryGet("sheet",out var value)?value.AsString():"items";frame=checked((int)info.Require("icon").AsInt64());}
            var r=Node(address,Sheet(sheet,frame,0,new Vector2Int(16,16)),sourcePosition,Mathf.RoundToInt(sourcePosition.y),null);r.transform.localScale=Vector3.one*2;
            var pickup=new MovingArt{Renderer=r,Address=address,Position=sourcePosition,Kind="pickup",Sheet=sheet,Cell=new Vector2Int(16,16),UniqueKey=uniqueKey??"",Icon=frame};
            moving.Add(pickup);PickupLook(pickup);NativePickups++;
        }
        private void AddChest(FoundationValue node,string address)
        {
            Vector2 at=Position(node);var r=Node(address,Sheet("chest",0,0,new Vector2Int(16,16)),at,Mathf.RoundToInt(at.y),null);r.transform.localScale=Vector3.one*2;
            moving.Add(new MovingArt{Renderer=r,Address=address,Position=at,Kind="chest",Sheet="chest",Cell=new Vector2Int(16,16),UniqueKey=node.Require("fields").Require("unique_key").AsString()});
        }
        /// <summary>
        /// A chest, closed or opened: in the new look its style-2 picture (closed 64x60, opened 64x72, both standing on the same
        /// bottom line); before the look is on (the isolated proofs of the original) the original chest sheet.
        /// </summary>
        private void ChestLook(MovingArt item,bool opened)
        {
            var fresh=pixelLook?Loose(opened?ChestOpenLoose:ChestClosedLoose):null;
            string key=(fresh!=null?"loose:":"chest:")+(opened?1:0);if(item.Sheet==key)return;item.Sheet=key;
            if(fresh!=null)
            {
                item.Renderer.sprite=fresh;item.Renderer.sharedMaterial=catalog.straightMaterial;item.Renderer.transform.localScale=Vector3.one;
                item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position+(opened?ChestOpenCorner:ChestClosedCorner));
            }
            else
            {
                catalog.Apply(item.Renderer,Sheet("chest",opened?1:0,0,item.Cell));item.Renderer.transform.localScale=Vector3.one*2;
                item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position);
            }
        }
        /// <summary>
        /// The waterfall: in the new look its 8 style-2 frames (objects:waterfall, 8 per second, node in the middle of each frame, the foam
        /// drawn in them); while those are missing the style-2 still with the moving foam of WaterfallFoam; before the look is on the original 8 frames.
        /// </summary>
        private void WaterfallLook(MovingArt item,double clock)
        {
            var frames=pixelLook?Frames(WaterfallFrames,8):null;
            if(frames!=null)
            {
                if(item.Sheet!="objects")
                {
                    item.Sheet="objects";item.Renderer.sharedMaterial=catalog.straightMaterial;item.Renderer.transform.localScale=Vector3.one;
                    item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position);HideFoam(item);
                }
                item.Renderer.sprite=frames[(int)(Math.Abs(clock)*8)%8];return;
            }
            var fresh=pixelLook?Loose(WaterfallLoose):null;
            if(pixelLook)MissingArt(WaterfallFrames);
            if(fresh==null){catalog.Apply(item.Renderer,catalog.GetSprite("generated:waterfall:"+((int)(clock*8)%8)));return;}
            if(item.Sheet!="loose")
            {
                item.Sheet="loose";item.Renderer.sprite=fresh;item.Renderer.sharedMaterial=catalog.straightMaterial;item.Renderer.transform.localScale=Vector3.one;
                item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position+WaterfallCorner);
            }
            WaterfallFoam(item,clock);
        }
        private void AddHomeCat()
        {
            if(sourceNodes.Values.Any(node=>node.Require("fields").TryGet("npc_id",out var id)&&id.AsString()=="muis_dorp"))return;
            foreach(var obj in snapshot.MapData.Require("objects").Items)
            {
                if(!obj.TryGet("type",out var type)||type.AsString()!="npc"||!obj.TryGet("id",out var id)||id.AsString()!="muis_dorp")continue;
                var data=sourceNpcs.Require("muis_dorp");Vector2 at=Pair(obj.Require("pos"))*32+Vector2.one*16;float scale=(float)data.Require("scale").AsDouble();
                string address="conditional-npc/muis_dorp";var r=Node(address,Sheet(data.Require("sheet").AsString(),0,0,new Vector2Int(16,16)),at+new Vector2(0,14-7*scale),Mathf.RoundToInt(at.y),null);r.transform.localScale=Vector3.one*scale;
                var owner=new GameObject("Original returned cat foot");owner.transform.SetParent(r.transform,false);owner.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(0,-(14-7*scale)))/scale;owner.transform.localScale=Vector3.one/scale;
                FoundationCollision.Box(owner,new Rect(-7,3,14,10),1,3);
                moving.Add(new MovingArt{Renderer=r,Address=address,Position=at,Kind="creature",Sheet=data.Require("sheet").AsString(),Cell=new Vector2Int(16,16),Scale=scale});
                NativeActors++;
            }
        }
        private void AddHome(FoundationGameState state)
        {
            FoundationValue home=state.Get("personal_home");if(!home.TryGet("layout",out var layout)){home=snapshot.StateAfter.Require("personal_home");layout=home.Require("layout");}
            int floor=home.TryGet("floor",out var fv)?checked((int)fv.AsInt64()):0,wall=home.TryGet("wall",out var wv)?checked((int)wv.AsInt64()):0;
            homeLightDefault=home.TryGet("light",out var lv)?checked((int)lv.AsInt64()):0;
            var rows=snapshot.MapData.Require("rows").Items;
            bool FloorAt(int x,int y)=>y>=0&&y<snapshot.Height&&x>=0&&x<snapshot.Width&&x<rows[y].AsString().Length&&rows[y].AsString()[x]=='w';
            int floorKind=Mathf.Clamp(floor,0,3),wallKind=Mathf.Clamp(wall,0,3);
            for(int y=0;y<snapshot.Height;y++)for(int x=0;x<snapshot.Width;x++)
            {
                bool isFloor=FloorAt(x,y);int kind=isFloor?floorKind:wallKind;var fresh=HomeSurface(!isFloor,kind,x,y,FloorAt);
                if(fresh==null)MissingArt("home:"+(isFloor?"floor":"wall")+kind);
                Node("home-surface/"+x+"/"+y,fresh??catalog.GetSprite("house_surface:"+(isFloor?kind:4+kind)),new Vector2(x*32+16,y*32+16),-19000,fresh!=null?catalog.straightMaterial:null);
            }
            var sizes=new Dictionary<string,Vector2Int>{{"bed",new Vector2Int(1,2)},{"table",new Vector2Int(2,1)},{"shelf",new Vector2Int(2,2)},{"lamp",new Vector2Int(1,2)},{"bench",new Vector2Int(2,1)},{"cabinet",new Vector2Int(2,2)},{"rug",new Vector2Int(4,2)}};
            foreach(var entry in layout.Entries)
            {
                var piece=entry.Value;string kind=piece.Require("kind").AsString();Vector2 cell=Pair(piece.Require("cell"));Vector2Int size=sizes.TryGetValue(kind,out var dims)?dims:Vector2Int.one;
                int tint=checked((int)piece.Require("tint").AsInt64());Vector2 at=cell*32+new Vector2(size.x*16,size.y*32-16);
                var fresh=kind=="rug"?HomeRug(Mathf.Clamp(tint,0,2)):HomeFurniture(kind,Mathf.Clamp(tint,0,2));
                Sprite sprite=fresh??catalog.GetSprite((kind=="rug"?"rug:":"furniture:"+kind+":")+Mathf.Clamp(tint,0,2));
                var renderer=Node("home-furniture/"+entry.Key.AsString(),sprite,kind=="rug"?cell*32+new Vector2(64,32):at,kind=="rug"?-18000:Mathf.RoundToInt(at.y),fresh!=null?catalog.straightMaterial:null);FurniturePieces++;
                // Furniture collisions use the saved layout too, including non-base pieces.
                if(fresh==null)MissingArt("home:"+kind);
                if(kind=="lamp")AddHomeLamp(renderer,fresh!=null);
                if(kind!="rug")
                {
                    var owner=new GameObject("Saved original furniture foot "+entry.Key.AsString());owner.transform.SetParent(parent,false);owner.transform.localPosition=FoundationCoordinates.ToUnity(at);
                    FoundationCollision.Box(owner,new Rect(new Vector2(-size.x*16+2,16-size.y*32+2),new Vector2(size.x*32-4,size.y*32-4)),1,0);
                }
            }
        }
        public void SetPosition(string sourceAddress,Vector2 sourcePosition)
        {
            if(residents.TryGetValue(sourceAddress,out var resident)){resident.Position=sourcePosition;resident.Root.transform.localPosition=FoundationCoordinates.ToUnity(sourcePosition);resident.Group.sortingOrder=Mathf.RoundToInt(sourcePosition.y);return;}
            foreach(var item in moving)if(item.Address==sourceAddress&&item.Kind!="captured-person"){if(item.Kind=="chest"||item.Kind=="waterfall")item.Sheet="";item.Position=sourcePosition+item.VisualOffset;item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position);item.Renderer.sortingOrder=Mathf.RoundToInt(sourcePosition.y);return;}
            if(objects.TryGetValue(sourceAddress,out var node))
            {
                // Captured sprites use a top-left transparent-margin offset; retain it while moving their source anchor.
                Vector2 offset=sourceVisualOffsets.TryGetValue(sourceAddress,out var capturedOffset)?capturedOffset:Vector2.zero;
                node.transform.localPosition=FoundationCoordinates.ToUnity(sourcePosition+offset);foreach(var renderer in node.GetComponentsInChildren<SpriteRenderer>())renderer.sortingOrder=Mathf.RoundToInt(sourcePosition.y);
            }
        }
        private Sprite ResidentSheet(string sheet,int column,int row)
        {return ResidentSheet(sheet,column,row,new Vector2Int(16,16));}
        private Sprite ResidentSheet(string sheet,int column,int row,Vector2Int cell)
        {string key=sheet+":"+column+":"+row+":"+cell.x+":"+cell.y;if(!residentFrames.TryGetValue(key,out var sprite)){sprite=Sheet(sheet,column,row,cell);residentFrames.Add(key,sprite);}return sprite;}
        private SpriteRenderer ResidentPart(Transform owner,string name)
        {var node=new GameObject(name);node.transform.SetParent(owner,false);return node.AddComponent<SpriteRenderer>();}
        private Sprite DotSprite()
        {if(residentDot==null){residentDot=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),Vector2.one*.5f,Texture2D.whiteTexture.width*16);owned.Add(residentDot);}return residentDot;}
        private void ResidentLine(SpriteRenderer renderer,Vector2 start,Vector2 end,float width,Color color)
        {
            if(whitePixel==null){whitePixel=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),Vector2.one*.5f,Texture2D.whiteTexture.width);owned.Add(whitePixel);}
            var difference=end-start;renderer.enabled=true;renderer.sprite=whitePixel;renderer.sharedMaterial=catalog.straightMaterial;renderer.color=color;renderer.transform.localPosition=FoundationCoordinates.ToUnity((start+end)*.5f);renderer.transform.localScale=new Vector3(difference.magnitude/32,width/32,1);renderer.transform.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(difference.y,difference.x)*Mathf.Rad2Deg);
        }
        private void ResidentRectangle(SpriteRenderer renderer,Rect rect,Color color)
        {
            if(whitePixel==null){whitePixel=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),Vector2.one*.5f,Texture2D.whiteTexture.width);owned.Add(whitePixel);}
            renderer.enabled=true;renderer.sprite=whitePixel;renderer.sharedMaterial=catalog.straightMaterial;renderer.color=color;renderer.transform.localPosition=FoundationCoordinates.ToUnity(rect.center);renderer.transform.localScale=new Vector3(rect.width/32,rect.height/32,1);renderer.transform.localRotation=Quaternion.identity;
        }
        private Sprite ShadowSprite()
        {
            if(residentShadow!=null)return residentShadow;
            residentShadowTexture=new Texture2D(20,8,TextureFormat.RGBA32,false,true);residentShadowTexture.filterMode=FilterMode.Point;var pixels=new Color32[160];
            for(int y=0;y<8;y++)for(int x=0;x<20;x++){float dx=(x+.5f-10)/10,dy=(y+.5f-4)/4;pixels[y*20+x]=new Color32(0,0,0,(byte)(dx*dx+dy*dy<=1?64:0));}
            residentShadowTexture.SetPixels32(pixels);residentShadowTexture.Apply(false,false);residentShadow=Sprite.Create(residentShadowTexture,new Rect(0,0,20,8),Vector2.one*.5f,32);owned.Add(residentShadow);return residentShadow;
        }
        private Sprite ResidentEllipse(float radiusX,float radiusY)
        {
            string key="primitive:ellipse:"+radiusX.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+radiusY.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            if(residentFrames.TryGetValue(key,out var cached))return cached;
            int width=Mathf.CeilToInt(radiusX*2),height=Mathf.CeilToInt(radiusY*2);var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;
            var points=new Vector2[20];for(int i=0;i<20;i++){double angle=Math.PI*2*i/20;points[i]=new Vector2((float)Math.Cos(angle)*radiusX,(float)Math.Sin(angle)*radiusY);}
            var pixels=new Color32[width*height];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                float px=x+.5f-width*.5f,py=y+.5f-height*.5f;bool inside=false;
                for(int i=0,j=19;i<20;j=i++)if((points[i].y>py)!=(points[j].y>py)&&px<(points[j].x-points[i].x)*(py-points[i].y)/(points[j].y-points[i].y)+points[i].x)inside=!inside;
                pixels[y*width+x]=new Color32(255,255,255,(byte)(inside?255:0));
            }
            texture.SetPixels32(pixels);texture.Apply(false,false);residentPrimitiveTextures.Add(texture);var sprite=Sprite.Create(texture,new Rect(0,0,width,height),Vector2.one*.5f,32);owned.Add(sprite);residentFrames.Add(key,sprite);return sprite;
        }
        /// <summary>Original supper_object._draw frames and local primitives; source furniture collision remains untouched.</summary>
        public void UpdateResidentObject(string address,string kind,Vector2 position,double time,bool pulling,double progress,Vector2 playerPosition,bool netDone,bool served,bool favoriteBroth)
        {
            if(!residentObjects.TryGetValue(address,out var r))
            {
                if(!objects.TryGetValue(address,out var root)){root=new GameObject("Original supper object "+address);root.transform.SetParent(parent,false);objects.Add(address,root);}
                var captured=root.GetComponent<SpriteRenderer>();if(captured!=null)captured.enabled=false;
                root.transform.localScale=Vector3.one;root.transform.localRotation=Quaternion.identity;
                r=new ResidentObjectArt{Root=root,Group=root.GetComponent<UnityEngine.Rendering.SortingGroup>()??root.AddComponent<UnityEngine.Rendering.SortingGroup>(),Body=ResidentPart(root.transform,"Original supper object atlas"),Water=ResidentPart(root.transform,"Original basket water ellipse"),Line=ResidentPart(root.transform,"Original basket fishing line"),Progress=ResidentPart(root.transform,"Original basket recovery progress"),Steam=new SpriteRenderer[3]};
                for(int i=0;i<3;i++)r.Steam[i]=ResidentPart(root.transform,"Original stove steam "+i);
                residentObjects.Add(address,r);
            }
            r.Root.transform.localPosition=FoundationCoordinates.ToUnity(position);r.Group.sortingOrder=Mathf.RoundToInt(position.y);
            r.Body.sortingOrder=0;r.Water.sortingOrder=-1;r.Line.sortingOrder=1;r.Progress.sortingOrder=2;foreach(var steam in r.Steam){steam.sortingOrder=1;steam.enabled=false;}
            r.Water.enabled=false;r.Line.enabled=false;r.Progress.enabled=false;r.Body.transform.localScale=Vector3.one*2;r.Body.transform.localRotation=Quaternion.identity;r.Body.color=Color.white;
            string sheet;Vector2Int cell;Vector2 center;
            if(kind=="table"){sheet="ls_table";cell=new Vector2Int(48,32);center=Vector2.zero;r.Frame=served?(favoriteBroth?2:1):0;}
            else if(kind=="net"){sheet="ls_net";cell=new Vector2Int(24,24);center=new Vector2(0,-7);r.Frame=netDone?1:0;}
            else if(kind=="stove")
            {
                sheet="ls_stove";cell=new Vector2Int(24,24);center=new Vector2(0,-4);r.Frame=(int)(time*3)%2;
                for(int i=0;i<3;i++)
                {
                    double rise=(time*9+i*6)%22;var steam=r.Steam[i];steam.enabled=true;steam.sprite=ResidentEllipse(1.7f,1.7f);steam.sharedMaterial=catalog.straightMaterial;steam.color=new Color(.95f,.89f,.73f,(float)((1-rise/22)*.4));steam.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2((float)(-6+i*6+Math.Sin(time*2+i)*2),(float)(-24-rise)));steam.transform.localScale=Vector3.one;steam.transform.localRotation=Quaternion.identity;
                }
            }
            else if(kind=="basket")
            {
                sheet="ls_items";cell=new Vector2Int(16,16);center=new Vector2((float)(Math.Sin(time)*3),(float)(Math.Sin(time*2)*2));r.Frame=0;
                r.Water.enabled=true;r.Water.sprite=ResidentEllipse(17,5);r.Water.sharedMaterial=catalog.straightMaterial;r.Water.color=new Color(.8f,.94f,1,.5f);r.Water.transform.localPosition=FoundationCoordinates.ToUnity(center+new Vector2(0,9));r.Water.transform.localScale=Vector3.one;r.Water.transform.localRotation=Quaternion.identity;
                if(pulling)
                {ResidentLine(r.Line,playerPosition-position+new Vector2(0,-10),center,1,new Color(230/255f,215/255f,173/255f));ResidentRectangle(r.Progress,new Rect(-19,-27,(float)(38*Math.Min(progress/1.8,1)),3),new Color(195/255f,227/255f,193/255f));}
            }
            else{sheet="ls_notice";cell=new Vector2Int(16,16);center=Vector2.zero;r.Frame=0;}
            var prop=SupperProp(sheet,r.Frame);
            // The body scale is set back to the original 2 at the start of every update, so a hook that later returns null gets the original size back.
            if(prop!=null){r.FrameSprite=prop;r.Body.sprite=prop;r.Body.sharedMaterial=catalog.straightMaterial;r.Body.transform.localScale=Vector3.one*FitScale(prop,ResidentSheet(sheet,r.Frame,0,cell),2);}
            else{r.FrameSprite=ResidentSheet(sheet,r.Frame,0,cell);catalog.Apply(r.Body,r.FrameSprite);}
            r.Body.transform.localPosition=FoundationCoordinates.ToUnity(center);
        }
        public int ResidentObjectFrame(string address)=>residentObjects.TryGetValue(address,out var r)&&r.Body!=null&&r.Body.enabled&&r.Body.sprite==r.FrameSprite?r.Frame:-1;
        /// <summary>Original actor atlas frames, foot anchor, work tools and depth; ephemeral actors share this path.</summary>
        public void UpsertResident(string address,string kind,string sheet,int roleFrame,Vector2 position,Vector2 velocity,double time,int direction,bool resting)
        {
            if(!residents.TryGetValue(address,out var r))
            {
                if(!objects.TryGetValue(address,out var root)){root=new GameObject("Original resident "+address);root.transform.SetParent(parent,false);objects.Add(address,root);}
                var captured=root.GetComponent<SpriteRenderer>();if(captured!=null)captured.enabled=false;
                root.transform.localScale=Vector3.one;root.transform.localRotation=Quaternion.identity;
                r=new ResidentArt{Root=root,Group=root.GetComponent<UnityEngine.Rendering.SortingGroup>()??root.AddComponent<UnityEngine.Rendering.SortingGroup>(),Body=ResidentPart(root.transform,"Original resident body"),Shadow=ResidentPart(root.transform,"Original resident foot shadow"),Tool=ResidentPart(root.transform,"Original resident work tool"),Effects=new SpriteRenderer[3]};
                for(int i=0;i<r.Effects.Length;i++)r.Effects[i]=ResidentPart(root.transform,"Original resident work particle "+i);
                if(sourceNodes.TryGetValue(address,out var source)&&source.Require("fields").TryGet("data",out var data))
                {if(data.TryGet("scale",out var scale))r.Scale=(float)scale.AsDouble();if(data.TryGet("ghost",out var ghost))r.Ghost=ghost.AsBool();}
                r.Shadow.sprite=ShadowSprite();r.Shadow.sharedMaterial=catalog.straightMaterial;r.Shadow.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(0,14));residents.Add(address,r);if(!this.moving.Any(m=>m.Address==address&&m.Kind=="npc"))NativeActors++;
            }
            r.Position=position;r.Sheet=sheet;r.Velocity=velocity;r.Time=time;r.Direction=direction;r.RoleFrame=roleFrame;r.Root.transform.localPosition=FoundationCoordinates.ToUnity(position);
            bool moving=BlueMapMigration.Residents.ResidentMotionModel.IsMoving(velocity);bool memory=kind=="memory"||kind=="memory_actor";
            int frame=memory?roleFrame*2+BlueMapMigration.Residents.ResidentMotionModel.MemoryFrame(time,moving):BlueMapMigration.Residents.ResidentMotionModel.CharacterFrame(time,BlueMapMigration.Player.PlayerMotorModel.SourceLengthSquared(velocity)>1);
            bool humanoid=memory||catalog.GetSprite(sheet+":down:idle")!=null;
            if(!humanoid)frame=(int)(time*1.6)%2;
            r.Frame=frame;int bodyRow=humanoid&&moving?Mathf.Clamp(direction,0,3):0;
            catalog.Apply(r.Body,ResidentSheet(memory?"wm_people":sheet,frame,bodyRow));
            r.Body.transform.localScale=Vector3.one*(memory?2:r.Scale);float drop=memory?0:14-7*r.Scale;
            float ghostFloat=r.Ghost?(float)(Math.Sin(time*2)*3-4):0;r.Body.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(0,drop+ghostFloat));
            // A memory resident is a figure of style 2 like the villagers (people:wm_<role>), drawn by PixelPerson at the original scale 2.
            r.Person=humanoid;r.Creature=!humanoid;r.Walking=moving;r.Centre=new Vector2(0,drop+ghostFloat);
            r.PixelSheet=memory?(pixelLook?MemorySheet(roleFrame):"wm_"+MemoryRoles[Mathf.Clamp(roleFrame,0,MemoryRoles.Length-1)]):sheet;r.PixelScale=memory?2:r.Scale;
            bool pixelBody=r.Person&&PixelPerson(r.Body,r.PixelSheet,moving?Mathf.Clamp(direction,0,3):0,moving,time,r.PixelScale,r.Centre);
            if(!pixelBody&&r.Body.flipX)r.Body.flipX=false;
            if(r.Creature)ResidentCreature(r);
            r.Body.color=new Color(1,1,1,r.Ghost?(float)(.78+Math.Sin(time*3)*.1):1);
            int depth=Mathf.RoundToInt(position.y);r.Group.sortingOrder=depth;r.Body.sortingOrder=0;r.Shadow.sortingOrder=-1;r.Tool.sortingOrder=1;foreach(var effect in r.Effects)effect.sortingOrder=2;
            r.Tool.enabled=false;r.Tool.flipX=false;foreach(var effect in r.Effects)effect.enabled=false;
            if(memory&&!moving)
            {
                int toolFrame=resting&&roleFrame==1?8:roleFrame;
                // The style-2 tool is a hand layer over the body: same frame of its work loop, same place, scale and mirroring as the body.
                int k=(int)(Math.Abs(time)*3)%4;
                var memoryTool=pixelBody&&r.PixelSheet.StartsWith("wm_",StringComparison.Ordinal)?MemoryTool(r.PixelSheet,"down",resting&&roleFrame==1,k):null;
                if(memoryTool!=null)
                {
                    r.Tool.sprite=memoryTool;r.Tool.sharedMaterial=catalog.straightMaterial;r.Tool.enabled=true;r.Tool.flipX=r.Body.flipX;
                    r.Tool.transform.localScale=r.Body.transform.localScale;r.Tool.transform.localPosition=r.Body.transform.localPosition;r.Tool.transform.localRotation=Quaternion.identity;
                }
                else
                {
                    catalog.Apply(r.Tool,ResidentSheet("wm_tools",toolFrame,0));r.Tool.enabled=true;r.Tool.transform.localScale=Vector3.one;
                    r.Tool.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(13,5+(float)Math.Sin(time*3)*(resting?.3f:2)));
                    r.Tool.transform.localRotation=Quaternion.Euler(0,0,!resting&&(roleFrame==0||roleFrame==1)?-(float)Math.Sin(time*3)*.25f*Mathf.Rad2Deg:0);
                }
                if(!resting&&(roleFrame==1||roleFrame==2))for(int i=0;i<3;i++)
                {
                    float drift=(float)((time*8+i*6)%18);var e=r.Effects[i];e.enabled=true;e.sprite=DotSprite();e.sharedMaterial=catalog.straightMaterial;e.color=new Color(.8f,.9f,1,.55f*(1-drift/20));
                    Vector2 from;
                    if(memoryTool!=null)
                    {
                        // From the soup or the can of the style-2 tool: frame px to source px from the feet (row 90, middle x 32), mirrored with the body.
                        Vector2 feet=r.Centre+new Vector2(0,8*r.PixelScale);float unit=r.Body.transform.localScale.x*32f/memoryTool.pixelsPerUnit,side=r.Body.flipX?-1:1;
                        Vector2 pixel=roleFrame==2?new Vector2(Mathf.Lerp(HearthSoup[k].x,HearthSoup[k].y,i*.5f),HearthSoup[k].z):new Vector2(GardenerSpout[k].x+i*2,GardenerSpout[k].y);
                        from=feet+new Vector2((pixel.x-32)*unit*side,(pixel.y-90)*unit)+(roleFrame==2?new Vector2(0,-drift):new Vector2(0,drift));
                    }
                    else from=roleFrame==2?new Vector2(17+i*2,2-drift):new Vector2(19+i*2,7+drift);
                    e.transform.localPosition=FoundationCoordinates.ToUnity(from);e.transform.localScale=Vector3.one;e.transform.localRotation=Quaternion.identity;
                }
            }
            else if((kind=="supper"||kind=="supper_actor")&&snapshot.MapId=="lake"&&!moving&&!resting)
            {
                if(roleFrame==0)
                {float bobber=23+(float)Math.Sin(time*2)*2;ResidentLine(r.Effects[0],new Vector2(9,2),new Vector2(24,-22),2,new Color(198/255f,161/255f,114/255f));ResidentLine(r.Effects[1],new Vector2(24,-22),new Vector2(31,bobber),1,new Color(238/255f,224/255f,179/255f));var e=r.Effects[2];e.enabled=true;e.sprite=DotSprite();e.sharedMaterial=catalog.straightMaterial;e.color=new Color(233/255f,137/255f,100/255f);e.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(31,bobber));e.transform.localScale=Vector3.one*2;e.transform.localRotation=Quaternion.identity;}
                else if(roleFrame==1)ResidentLine(r.Effects[0],new Vector2(6,6),new Vector2(12+(float)Math.Sin(time*4)*5,14),2,new Color(231/255f,202/255f,161/255f));
                else{var catch_=BlueMapMigration.Completion.PixelIcons.Sprite("ls_items",0)??SupperProp("ls_items",0);if(catch_!=null){r.Tool.sprite=catch_;r.Tool.sharedMaterial=catalog.straightMaterial;}else catalog.Apply(r.Tool,ResidentSheet("ls_items",0,0));r.Tool.enabled=true;r.Tool.transform.localScale=Vector3.one*(catch_!=null?FitScale(catch_,ResidentSheet("ls_items",0,0),1):1);r.Tool.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(12,9));r.Tool.transform.localRotation=Quaternion.identity;}
            }
            else if((kind=="village"||kind=="village_actor")&&sheet=="op_gardener"&&!moving&&position.x<17*32&&residentState.DayTime<.78&&(!residentState.Flag("op_new_adventure")||residentState.Flag("op_water")||residentState.Get("ng_plus").AsInt64()!=0))
            {for(int i=0;i<3;i++){var e=r.Effects[i];e.enabled=true;e.sprite=DotSprite();e.sharedMaterial=catalog.straightMaterial;e.color=new Color(130/255f,216/255f,241/255f);e.transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(9+i*3,10+(float)((time*18+i*3)%12)));e.transform.localScale=Vector3.one;e.transform.localRotation=Quaternion.identity;}}
        }
        public void UpdateResidentWork(string address,string kind,string role,int taskIndex,bool pathEmpty,bool evening,bool resting)
        {
            if(!residents.TryGetValue(address,out var r))return;
            UpsertResident(address,kind,r.Sheet,kind=="supper"||kind=="supper_actor"?taskIndex:r.RoleFrame,r.Position,r.Velocity,r.Time,r.Direction,evening||resting);
            if(!pathEmpty&&(kind=="supper"||kind=="supper_actor"||kind=="village"||kind=="village_actor")){r.Tool.enabled=false;foreach(var effect in r.Effects)effect.enabled=false;}
        }
        public void UpdateResidentCat(string address,double panic,double calm,bool waiting)
        {
            if(!residents.TryGetValue(address,out var r))return;
            if(panic<=0&&!waiting){r.Effects[0].enabled=false;r.Effects[1].enabled=false;return;}
            ResidentRectangle(r.Effects[0],new Rect(-15,-20,30,4),new Color(39/255f,60/255f,67/255f));
            ResidentRectangle(r.Effects[1],new Rect(-14,-19,28*(panic>0?1:(float)(calm/2)),2),panic>0?new Color(234/255f,186/255f,128/255f):new Color(152/255f,220/255f,165/255f));r.Effects[1].sortingOrder=3;
        }
        public void RemoveResident(string address)
        {if(residents.Remove(address,out var r)){objects.Remove(address);overrides.Remove(address);r.Root.SetActive(false);UnityEngine.Object.Destroy(r.Root);NativeActors=Math.Max(0,NativeActors-1);}else if(objects.TryGetValue(address,out var node)){node.SetActive(false);overrides[address]=false;}}
        public Vector2 ResidentVisualPosition(string address)=>residents.TryGetValue(address,out var r)?r.Position:sourceNodes.TryGetValue(address,out var node)?Position(node):Vector2.zero;
        public int ResidentVisualFrame(string address)=>residents.TryGetValue(address,out var r)?r.Frame:0;
        public bool ClearVisibilityOverride(string sourceAddress)=>overrides.Remove(sourceAddress);
        public void SetVisible(string sourceAddress,bool visible){overrides[sourceAddress]=visible;if(objects.TryGetValue(sourceAddress,out var node)&&node!=null)node.SetActive(visible);}
        /// <summary>The original stock chest opens whenever an active home ledger is visible, including a remote view.</summary>
        public void SetHomeStorageOpen(bool opened)
        {
            if(HomeStorageOpen==opened)return;
            HomeStorageOpen=opened;
            if(opened&&homeStorage.Count>0&&openHomeStorageSprite==null){openHomeStorageSprite=OpenHomeStorageLoose(out openHomeStorageOwn);openHomeStorageNew=openHomeStorageSprite!=null;if(!openHomeStorageNew)openHomeStorageSprite=Sheet("stock_chest",1,0,new Vector2Int(32,32));}
            foreach(var item in homeStorage)
            {
                if(item.Renderer==null)continue;
                if(opened)
                {
                    if(openHomeStorageNew){item.Renderer.sprite=openHomeStorageSprite;item.Renderer.sharedMaterial=catalog.straightMaterial;}else catalog.Apply(item.Renderer,openHomeStorageSprite);
                    // Its own opened picture lies on the corner of the closed capture (same place and scale); the opened chest of the maps
                    // that stands in has its corner 16 px left of and 21 px above the stock chest; the original frame is centred 3 px higher.
                    if(openHomeStorageOwn){item.Renderer.transform.localPosition=item.ClosedPosition;item.Renderer.transform.localScale=item.ClosedScale;}
                    else if(openHomeStorageNew){item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.SourcePosition+new Vector2(-16,-21));item.Renderer.transform.localScale=Vector3.one;}
                    else{item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.SourcePosition+new Vector2(0,-3));item.Renderer.transform.localScale=Vector3.one;}
                    item.Renderer.sortingOrder=item.ClosedOrder;
                }
                else
                {
                    // Closed again: the capture with its own place and material; in the new look SetPixelLook swaps in its style-2 picture on the next frame.
                    item.Renderer.sprite=item.ClosedSprite;item.Renderer.sharedMaterial=item.ClosedMaterial;
                    item.Renderer.transform.localPosition=item.ClosedPosition;item.Renderer.transform.localScale=item.ClosedScale;
                    item.Renderer.sortingOrder=item.ClosedOrder;
                }
            }
            // Closed in the new look: its style-2 picture comes back at once, not one frame later.
            if(!opened&&pixelLook)SetPixelLook(true);
        }
        public void Tick(double clock,FoundationGameState state)
        {
            heatWindows?.Tick(state);StoryVisuals?.Tick(state);TickCoast(clock);TickHomeLamps(clock,state);
            foreach(var pair in objects)
            {
                bool visible=true;
                if(sourceNodes.TryGetValue(pair.Key,out var node))
                {
                    var f=node.Require("fields");if(!node.Require("script").AsString().EndsWith("/chest.gd",StringComparison.Ordinal)&&f.TryGet("unique_key",out var key)&&key.AsString()!=""&&state.Flag(key.AsString()))visible=false;
                    if(f.TryGet("resource_id",out var resourceId)&&state.Get("professions").TryGet("cooldowns",out var cooldowns)&&cooldowns.TryGet(resourceId.AsString(),out var due))pair.Value.GetComponent<SpriteRenderer>().color=due.AsDouble()>state.PlayTime?new Color(.55f,.55f,.55f,.4f):Color.white;
                    if(Access!=null)visible&=Access.NodeVisible(node);
                    if(f.TryGet("block_if",out var block))visible&=Access!=null?Access.GateBlocked(f):new FoundationConditionRegistry(state).CheckAll(block).Value;
                    if(f.TryGet("npc_id",out var npc)&&npc.AsString()=="muis_bos"&&state.Flag("cat_found"))visible=false;
                }
                if(pair.Key=="conditional-npc/muis_dorp")visible=state.Flag("cat_home");
                if(overrides.TryGetValue(pair.Key,out var forced))visible=forced;pair.Value.SetActive(visible);
            }
            foreach(var portal in portals)
            {
                var tests=portal.Fields.TryGet("conditions",out var conditions)?conditions:FoundationValue.Array(Array.Empty<FoundationValue>());
                bool available=Access!=null?Access.Conditions.CheckAll(tests).Value:new FoundationConditionRegistry(state).CheckAll(tests).Value;
                Color color=available?new Color(.55f,.8f,1):new Color(214/255f,173/255f,104/255f);float pulse=.5f+.5f*Mathf.Sin((float)clock*2.2f);
                portal.Fill.color=new Color(color.r,color.g,color.b,.07f+.06f*pulse);foreach(var border in portal.Border)border.color=new Color(color.r,color.g,color.b,.3f+.25f*pulse);
                float span=Mathf.Max(portal.Size.y,16);
                for(int i=0;i<3;i++){float cycle=((float)clock*14+i*span/3)%span;portal.Sparkles[i].transform.localPosition=FoundationCoordinates.ToUnity(new Vector2(portal.Size.x*(.2f+.3f*i),portal.Size.y-cycle));portal.Sparkles[i].color=new Color(1,1,1,.55f*Mathf.Sin(Mathf.PI*cycle/span));}
            }
            foreach(var item in moving)
            {
                if(item.Kind=="pickup")item.Renderer.transform.localPosition=FoundationCoordinates.ToUnity(item.Position+new Vector2(0,Mathf.Sin((float)clock*3)*2));
                else if(item.Kind=="chest")
                    ChestLook(item,state.Flag(item.UniqueKey));
                else if(item.Kind=="waterfall")WaterfallLook(item,clock);
                else if(item.Kind=="npc"||item.Kind=="captured-person"){StandingPerson(item,clock);if(item.Kind=="npc")PixelCreature(item);}
                else if(item.Kind=="passive-enemy"||item.Kind=="creature")PixelCreature(item);
            }
        }
        public void Dispose(){foreach(var sprite in owned)UnityEngine.Object.Destroy(sprite);owned.Clear();if(circleTexture!=null)UnityEngine.Object.Destroy(circleTexture);if(residentShadowTexture!=null)UnityEngine.Object.Destroy(residentShadowTexture);foreach(var texture in residentPrimitiveTextures)UnityEngine.Object.Destroy(texture);residentPrimitiveTextures.Clear();heatWindows?.Dispose();StoryVisuals?.Dispose();
            foreach(var item in new UnityEngine.Object[]{foamTexture,lampLightTexture,lampLightWarm,lampLightSea})if(item!=null)UnityEngine.Object.Destroy(item);coastMarks.Clear();homeLamps.Clear();}
    }
}
