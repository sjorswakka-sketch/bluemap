using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using BlueMapMigration.Route;
using BlueMapMigration.WorldAccess;
using BlueMapMigration.Combat;
using UnityEngine;
using PixelUi = BlueMapMigration.Completion.PixelUi;
using PixelText = BlueMapMigration.Completion.PixelText;
using TextTier = BlueMapMigration.Completion.TextTier;
using UiTones = BlueMapMigration.Completion.UiTones;
using SpritePool = BlueMapMigration.Completion.SpritePool;

namespace BlueMapMigration.Player
{
    // Original terrain, native foot collisions and layered player motion shared by the live adventure.
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerWorld : MonoBehaviour
    {
        public PlayerMotorModel Motor { get; } = new PlayerMotorModel();
        public CombatModel Combat {get;private set;}
        private PlayerCombatPresentation combatArt;
        private readonly HashSet<string> arrowOver=new HashSet<string>(StringComparer.Ordinal){"water"};
        private double hitstop;private float shake;
        public bool CombatHitstop=>hitstop>0;
        /// <summary>Where the camera aims relative to the player, in original pixels; zero keeps the original framing.</summary>
        public Vector2 CameraLead {get;set;}
        public double CombatTimeScale=>CombatHitstop?.08:1;
        public void CombatImpact(double seconds,double pixels){if(!Frozen){hitstop=Math.Max(hitstop,seconds);shake=Math.Max(shake,(float)pixels);}}
        public void BindCombat(CombatModel combat){Combat=combat;arrowOver.Clear();arrowOver.Add("water");if(combat!=null&&combat.Catalogs.TryGet("arrowOverTiles",out var over))foreach(var type in over.Items)arrowOver.Add(type.AsString());combatArt?.Dispose();combatArt=combat==null?null:new PlayerCombatPresentation(catalog,avatar.transform);}
        public bool Roll(Vector2 direction){bool ok=Motor.TryRoll(direction,Session.State.InputLocked);if(ok){Combat?.OnRolled();stepAudio.PlayEffect("dodge",-3);}return ok;}
        public PlayerAimModel Aim { get; } = new PlayerAimModel();
        public FoundationWorldSnapshot Snapshot { get; private set; }
        public FoundationSession Session { get; private set; }
        public int SourceTileColliders { get; private set; }
        public int SourceObjectColliders { get; private set; }
        public Vector2 Position => FoundationCoordinates.ToGodot(body.position);
        public Rigidbody2D Body => body;
        public CircleCollider2D Foot => foot;
        public SpriteRenderer AvatarRenderer => actor;
        public bool Frozen;
        public bool RouteMode;
        public InputFrame LastInputFrame => frame;
        public RouteSourcePresentation RoutePresentation { get; private set; }
        /// <summary>The player's picture with all its layers; the look draws one line around the whole figure.</summary>
        public GameObject FigureVisual=>visual;
        /// <summary>Set by style 2: the height of the view in original pixels, chosen so one drawn pixel covers a whole number of screen pixels.
        /// In the game it is set by the loading screen before the map is put in place and stays set while an adventure runs (style 2 is not a switch).
        /// Zero is left by the end of an adventure and by the standalone world of the migration proofs (Phase2Probe), which prove the original Godot
        /// pictures and view on purpose. An automated (synchronous) start right after such an end shows the original ground only until its first
        /// tick, which sets it again and lays the new ground.</summary>
        public float PixelViewHeight {get;set;}
        private GameObject pixelGround;
        // The crowns of ordinary trees and of pines with their original drawing and variant, so the new look can show its own tree and give the original back.
        private readonly List<Tuple<SpriteRenderer,Sprite,int>> treeCrowns = new List<Tuple<SpriteRenderer,Sprite,int>>();
        /// <summary>How many trees show the drawing of the new look right now.</summary>
        public int PixelTrees {get;private set;}
        /// <summary>The ground of the new look for this map, or null while the original ground is shown.</summary>
        public BlueMapMigration.Completion.PixelTerrain.Result PixelGround {get;private set;}
        /// <summary>Lays the new ground over the original tiles when the new look is on, and takes it away again when it is off.</summary>
        public void SyncPixelGround()
        {
            // A map being put in place (or a ground being laid) over several frames right now is finished by its own routine;
            // taking the ground away (the new look turned off) still happens at once, and a ground still being laid is then dropped.
            if((groundLaying||Presenting)&&PixelViewHeight>0)return;
            LoadingRun.RunToCompletion(SyncPixelGroundRoutine());
        }
        /// <summary>
        /// SyncPixelGround over several frames: yields a float (progress between from and to) whenever the time slice is used up.
        /// A loading stage can run it right after setting PixelViewHeight, so the first frame of the new look does not lay the whole ground at once.
        /// </summary>
        public IEnumerator SyncPixelGroundRoutine(float from=0,float to=1,LoadingRun.Slice slice=null)
        {
            bool wanted=PixelViewHeight>0&&terrainRoot!=null&&Snapshot!=null;
            // Not wanted only when an adventure stops (the teardown) or in the migration proof's own world; the game itself never turns style 2 off.
            if(!wanted)
            {
                if(pixelGround!=null){BlueMapMigration.Completion.PixelTerrain.Release(PixelGround);pixelGround.SetActive(false);Destroy(pixelGround);foreach(var tree in treeCrowns)if(tree.Item1!=null)catalog.Apply(tree.Item1,tree.Item2);}
                RoutePresentation?.SetPixelLook(false);
                pixelGround=null;PixelGround=null;PixelTrees=0;yield break;
            }
            // Each frame: a loose drawing may have been given another original picture in the meantime.
            if(pixelGround!=null){RoutePresentation?.SetPixelLook(true);yield break;}
            if(groundLaying)yield break;
            BlueMapMigration.Completion.PixelTerrain.Result laid=null;var under=terrainRoot;
            groundLaying=true;
            try{var build=Inline(BlueMapMigration.Completion.PixelTerrain.BuildRoutine(terrainRoot.transform,Snapshot,tileNames,catalog.straightMaterial,result=>laid=result,nodePool,from,to,slice));while(build.MoveNext())yield return build.Current;}
            finally{groundLaying=false;}
            // The map was put away (or the new look turned off) while its ground was laid: the ground goes with it.
            if(laid==null||under==null||!ReferenceEquals(under,terrainRoot)||PixelViewHeight<=0){if(laid!=null){BlueMapMigration.Completion.PixelTerrain.Release(laid);if(laid.Root!=null)Destroy(laid.Root);}yield break;}
            PixelGround=laid;pixelGround=laid.Root;
            // The original stump is under the new grass; the crown becomes the whole new tree and keeps its place, order and fading.
            foreach(var tree in treeCrowns){tree.Item1.sprite=BlueMapMigration.Completion.PixelTerrain.Tree(tree.Item3);tree.Item1.sharedMaterial=catalog.straightMaterial;}
            PixelTrees=treeCrowns.Count;
            RoutePresentation?.SetPixelLook(true);
        }
        private bool groundLaying;
        /// <summary>
        /// Runs a nested routine (and the routines it yields) inside the caller's own MoveNext: the caller writes
        /// var e=Inline(r);while(e.MoveNext())yield return e.Current; so an exception in it passes through the caller's finally
        /// blocks (Presenting, groundLaying) instead of leaving them set when a driver flattens the nesting.
        /// </summary>
        private static IEnumerator Inline(IEnumerator routine)
        {
            var stack=new Stack<IEnumerator>();stack.Push(routine);
            while(stack.Count>0)
            {
                var top=stack.Peek();
                if(!top.MoveNext()){stack.Pop();continue;}
                if(top.Current is IEnumerator nested){stack.Push(nested);continue;}
                yield return top.Current;
            }
        }
        private Vector2 CameraView=>PixelViewHeight>0?new Vector2(PixelViewHeight*Screen.width/Mathf.Max(1,Screen.height),PixelViewHeight):PlayerCameraMath.View;
        public WorldAccessModel WorldAccess { get; private set; }
        public void SetWorldAccess(WorldAccessModel access)
        { WorldAccess=access;if(RoutePresentation!=null){RoutePresentation.Access=access;RefreshRouteState();} }
        private bool ownsSession = true;
        private RouteAvatarAppearance routeAppearance;
        private RouteGameplay routeBonuses;
        private UnityEngine.Rendering.SortingGroup routeSort;
        public bool ControllerActive { get; private set; }
        public bool ControlsOpen => controls != null && controls.IsOpen;
        public PlayerInputSource InputSource => input;
        public void SetPersistencePreferences(BlueMapMigration.Persistence.LegacyPreferences preferences,bool linked)
        {stepAudio.SetVolumes((float)preferences.MusicVolume,(float)preferences.SfxVolume,preferences.Muted);controls.PersistsChanges=linked;}
        public void ToggleControls() { controls.Toggle(); Session.State.SetUi("controls-preview",controls.IsOpen); }
        public string DirectionRow { get; private set; } = "down";
        public bool CrosshairVisible => gameObject.activeInHierarchy && Session != null && !Session.State.InputLocked;
        public int LastStepEffects { get; private set; }
        private Phase6Catalog catalog;
        private FoundationWorldRepository repository;
        private FoundationTileSet tileSet;
        private Phase6Audio stepAudio;
        private Camera cameraView;
        private PlayerInputSource input;
        private PlayerControlsPanel controls;
        private InputFrame frame;
        private Rigidbody2D body;
        private CircleCollider2D foot;
        private GameObject terrainRoot, avatar, visual;
        private SpriteRenderer actor;
        private readonly List<Sprite> ownedSprites = new List<Sprite>();
        private readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        private readonly Dictionary<string,GameObject> routeColliderOwners=new Dictionary<string,GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<string,Vector2> residentFootOffsets=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        private readonly Dictionary<string,Vector2> residentMoveVelocities=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        private readonly HashSet<string> dynamicResidentFeet=new HashSet<string>(StringComparer.Ordinal);
        private readonly List<Tuple<SpriteRenderer,Vector2>> crowns = new List<Tuple<SpriteRenderer,Vector2>>();
        private readonly List<Tuple<SpriteRenderer,int,int,int>> waters = new List<Tuple<SpriteRenderer,int,int,int>>();
        private Dictionary<string,CatalogSprite> terrain;
        private string[] tileNames;
        private Vector2 cameraPosition;
        private double clock;
        private bool rollPending, initialized, lastController;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[64];
        /// <summary>presentVillage=false leaves the world empty until the route presents its first map (the player's start skips the hidden village build).</summary>
        public void Initialize(Phase6Catalog source, Camera camera, bool automated, bool presentVillage=true)
        {
            catalog = source; cameraView = camera; Frozen = automated;
            repository = FoundationWorldRepository.LoadRequired(); tileSet = new FoundationTileSet(repository);
            Session = new FoundationSession(repository, new FoundationGameState());
            terrain = catalog.sprites.Where(s=>s.definition.id.StartsWith("tile:",StringComparison.Ordinal))
                .ToDictionary(s=>(s.definition.x/32)+":"+(s.definition.y/32));
            terrainAtlas = terrain.Values.ToDictionary(s=>(s.definition.x/32)<<16|(s.definition.y/32)&0xffff);
            tileNames = catalog.sprites.Where(s=>s.definition.id.StartsWith("tile:",StringComparison.Ordinal) && s.definition.y == 0)
                .OrderBy(s=>s.definition.x).Select(s=>s.definition.id.Split(':')[1]).ToArray();
            stepAudio = gameObject.AddComponent<Phase6Audio>(); stepAudio.Initialize(catalog);
            avatar = new GameObject("Source player foot"); avatar.transform.SetParent(transform,false);
            body = avatar.AddComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0; body.freezeRotation = true; body.useFullKinematicContacts = true;
            foot = FoundationCollision.Circle(avatar,new Vector2(0,8),7,2,1);
            visual = new GameObject("Source layered appearance"); visual.transform.SetParent(avatar.transform,false);
            actor = visual.AddComponent<SpriteRenderer>();
            input = new PlayerInputSource(); controls = new PlayerControlsPanel(input); input.SetContext(true,false);
            Time.fixedDeltaTime = 1f/60f;
            nodePool = new SpritePool(transform);
            initialized = true; if (presentVillage) Show("village");
        }
        public void BindSession(FoundationSession session, bool takeOwnership = false)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (Session != null && !ReferenceEquals(Session,session))
            { Session.State.SetUi("preview-hidden",false); Session.State.SetUi("controls-preview",false); if (ownsSession) Session.Dispose(); }
            Session=session; ownsSession=takeOwnership;frame=null;rollPending=false;Motor.StopForTransition();
            if(controls.IsOpen)controls.Toggle();input.SetContext(true,false);input.SetFocused(Application.isFocused&&isActiveAndEnabled);
            routeBonuses=RouteMode?new RouteGameplay(repository,Session.State):null;
            Session.State.SetUi("preview-hidden",false); Session.State.SetUi("controls-preview",false);
        }
        public void PresentCurrent(bool preserveMotion=false)=>LoadingRun.RunToCompletion(PresentCurrentRoutine(preserveMotion));
        /// <summary>PresentCurrent over several frames (the loading stage of a player-driven travel); the same steps as PresentCurrent.</summary>
        public IEnumerator PresentCurrentRoutine(bool preserveMotion=false,float from=0,float to=1,LoadingRun.Slice slice=null)
        {
            if (Session.Current==null) throw new InvalidOperationException("Enter the route session before rendering it.");
            var position=Session.State.Position;
            return PresentRoutine(Session.Current,new Vector2((float)position.Items[0].AsDouble(),(float)position.Items[1].AsDouble()),preserveMotion,from,to,slice);
        }
        public void Show(string mapId)
        {
            var source = repository.Read(mapId);
            string spawn = source.Arrivals.FirstOrDefault(a=>a.Name=="start")?.Name ?? source.Arrivals[0].Name;
            if (!Session.TryEnter(mapId,spawn)) throw new InvalidOperationException(Session.LastDiagnostic);
            Present(Session.Current,Session.Current.Arrivals.First(a=>a.Name==spawn).Resolved);
        }
        public void Present(FoundationWorldSnapshot snapshot, Vector2 sourcePosition,bool preserveMotion=false)=>LoadingRun.RunToCompletion(PresentRoutine(snapshot,sourcePosition,preserveMotion));
        /// <summary>True while a map is being put in place over several frames; the player stands still until it is done.</summary>
        public bool Presenting {get;private set;}
        /// <summary>
        /// Present over several frames: the cells, the new ground and the object feet are built in time slices of about 8 ms and a float
        /// (progress between from and to) is yielded after each slice. Present runs the very same steps in place, so probes see no difference.
        /// </summary>
        public IEnumerator PresentRoutine(FoundationWorldSnapshot snapshot, Vector2 sourcePosition,bool preserveMotion=false,float from=0,float to=1,LoadingRun.Slice slice=null)
        {
            Snapshot=snapshot??throw new ArgumentNullException(nameof(snapshot));
            if (!float.IsFinite(sourcePosition.x)||!float.IsFinite(sourcePosition.y))throw new FormatException("Non-finite route position.");
            slice=slice??new LoadingRun.Slice();float span=to-from;
            Presenting=true;groundLaying=false;
            try
            {
            RoutePresentation?.Dispose(); RoutePresentation=null;
            if(!preserveMotion){Motor.StopForTransition();rollPending=false;Aim.DeviceChanged();}
            LoadingRun.Mark("present:start");PutTerrainAway();LoadingRun.Mark("present:away");
            pixelGround=null;PixelGround=null;PixelTrees=0;treeCrowns.Clear();
            terrainRoot = new GameObject("Retained terrain and passive collision geometry"); terrainRoot.transform.SetParent(transform,false);
            crowns.Clear(); waters.Clear();routeColliderOwners.Clear();residentFootOffsets.Clear();residentMoveVelocities.Clear();dynamicResidentFeet.Clear(); SourceTileColliders=0; SourceObjectColliders=0;
            var cells=Snapshot.TerrainCells;
            for (int index=0;index<cells.Count;index++)
            {
                if(index>0&&slice.Due){LoadingRun.Mark("present:cells");yield return from+span*.35f*index/cells.Count;slice.Restart();LoadingRun.Mark("present:cells-resume");}
                var cell=cells[index];
                if(!terrainAtlas.TryGetValue(cell.AtlasX<<16|cell.AtlasY&0xffff,out CatalogSprite sprite))throw new KeyNotFoundException("Original terrain tile is missing: "+cell.AtlasX+":"+cell.AtlasY);
                var node = SpriteNode(sprite.sprite,FoundationCoordinates.TileCenter(cell.X,cell.Y),-20000,terrainRoot.transform);
                SourceTileColliders += tileSet.AddColliders(terrainRoot,cell);
                string name = tileNames[cell.AtlasX];
                if (name=="tree" || name=="pine" || name=="willow")
                {
                    Vector2 at=new Vector2(cell.X*32+16,cell.Y*32+28);
                    var crown=SpriteNode(catalog.GetSprite("canopy:"+name+":"+cell.AtlasY),FoundationCoordinates.ToUnity(at),(int)at.y,terrainRoot.transform);
                    crowns.Add(Tuple.Create(crown,at));
                    if(name=="tree")treeCrowns.Add(Tuple.Create(crown,crown.sprite,cell.AtlasY));
                    else if(name=="pine")treeCrowns.Add(Tuple.Create(crown,crown.sprite,BlueMapMigration.Completion.PixelTerrain.PineVariant+(cell.AtlasY&3)));
                    else treeCrowns.Add(Tuple.Create(crown,crown.sprite,BlueMapMigration.Completion.PixelTerrain.WillowVariant+(cell.AtlasY&3)));
                }
                int waterRow = name=="water" ? 0 : name=="ce_sea" ? 1 : name=="bog_water" ? 2 : name=="ce_shore" ? 3 : -1;
                if (waterRow>=0) waters.Add(Tuple.Create(node,cell.X,cell.Y,waterRow));
            }
            LoadingRun.Mark("present:cells-done");var ground=Inline(SyncPixelGroundRoutine(from+span*.35f,from+span*.7f,slice));while(ground.MoveNext()){LoadingRun.Mark("present:ground-slice");yield return ground.Current;LoadingRun.Mark("present:ground-resume");}LoadingRun.Mark("present:ground-done");
            var objects=Inline(AddSourceObjects(slice,from+span*.7f,from+span*.8f));while(objects.MoveNext()){LoadingRun.Mark("present:objects-slice");yield return objects.Current;LoadingRun.Mark("present:objects-resume");}LoadingRun.Mark("present:objects-done");
            if(RouteMode)
            {
                // The captured pictures load in the background first; the presentation then finds them in memory.
                var preload=Inline(RouteSourcePresentation.PreloadRoutine(Snapshot,from+span*.8f,from+span*.9f,slice));while(preload.MoveNext()){LoadingRun.Mark("present:preload-slice");yield return preload.Current;LoadingRun.Mark("present:preload-resume");}
                LoadingRun.Mark("present:preload-done");RoutePresentation=new RouteSourcePresentation(catalog,Snapshot,Session.State,terrainRoot.transform,WorldAccess);LoadingRun.Mark("present:presentation");
                RoutePresentation.SetPixelLook(pixelGround!=null);
                if(routeAppearance==null)routeAppearance=new RouteAvatarAppearance(catalog,visual.transform);
                if(routeSort==null)routeSort=visual.AddComponent<UnityEngine.Rendering.SortingGroup>();
            }
            if(routeAppearance!=null)routeAppearance.Visible=RouteMode;
            if(routeSort!=null)routeSort.enabled=RouteMode;
            if(preserveMotion){MoveBody(FoundationCoordinates.ToUnity(sourcePosition));Physics2D.SyncTransforms();}
            else{Teleport(sourcePosition);Aim.Update(Position,Motor.Facing,Vector2.zero,Vector2.zero,false,false,Vector2.zero,false);cameraPosition=PlayerCameraMath.Clamp(Position,Snapshot.Width,Snapshot.Height);}
            LoadingRun.Mark("present:placed");ConfigureCamera(); UpdateAppearance();LoadingRun.Mark("present:appearance");
            if (!Frozen) stepAudio.PlayMusic(Snapshot.MapData.TryGet("music",out var music)?music.AsString():"forest");
            LoadingRun.Mark("present:music");SyncRouteFeet();Physics2D.SyncTransforms();LoadingRun.Mark("present:feet");
            // The frame after a map was put in place skips its physics catch-up: a long load frame must not become many steps at once.
            settleFrame=Time.frameCount+1;
            }
            finally{Presenting=false;groundLaying=false;}
        }
        private int settleFrame=-1;
        // Terrain nodes come from the pool and go back to it when the map is put away, instead of being destroyed and made again.
        private SpritePool nodePool;
        private readonly List<SpriteRenderer> pooledNodes=new List<SpriteRenderer>();
        private Dictionary<int,CatalogSprite> terrainAtlas;
        /// <summary>Pooled terrain nodes waiting for the next map, and how many were reused so far.</summary>
        public int PooledSprites=>nodePool==null?0:nodePool.Free;public int ReusedSprites=>nodePool==null?0:nodePool.Reused;
        /// <summary>Gives the pooled nodes of the shown map back and destroys the rest of it (colliders, object feet, pictures).</summary>
        /// <summary>
        /// Puts the shown map away while the world is switched off, so switching it on again does not first wake up thousands of old
        /// tiles and colliders (about 20 s on the village) only to throw them away in the next step. The next present lays a new map.
        /// </summary>
        public void ReleaseShownMap()
        {
            if(Presenting)return;
            RoutePresentation?.Dispose();RoutePresentation=null;PutTerrainAway();terrainRoot=null;
            pixelGround=null;PixelGround=null;PixelTrees=0;treeCrowns.Clear();crowns.Clear();waters.Clear();
        }
        private void PutTerrainAway()
        {
            if(PixelGround!=null)BlueMapMigration.Completion.PixelTerrain.Release(PixelGround);
            if(nodePool!=null)foreach(var node in pooledNodes)nodePool.Give(node);
            pooledNodes.Clear();
            if (terrainRoot != null) { terrainRoot.SetActive(false); Destroy(terrainRoot); }
        }
        private SpriteRenderer SpriteNode(Sprite sprite, Vector2 position,int order,Transform parent)
        {
            if(sprite==null) throw new FormatException("Original sprite missing.");
            var renderer=nodePool!=null?nodePool.Take(parent,"Retained sprite"):SpritePool.Make(parent,"Retained sprite");
            renderer.transform.localPosition=position; catalog.Apply(renderer,sprite); renderer.sortingOrder=order; pooledNodes.Add(renderer); return renderer;
        }
        private IEnumerator AddSourceObjects(LoadingRun.Slice slice,float from,float to)
        {
            // Preserve every source static/actor foot shape. Pending object graphics are
            // deliberately marked with a small amber outline instead of invisible walls.
            var nodes=Snapshot.Root.Require("scene").Items;
            var byAddress=nodes.ToDictionary(n=>n.Require("address").CanonicalJson);
            int seen=0;
            foreach(var node in nodes)
            {
                if(seen++>0&&slice.Due){yield return from+(to-from)*seen/nodes.Count;slice.Restart();}
                if(!node.TryGet("shape",out var shape)) continue;
                var parent=byAddress[node.Require("parent").CanonicalJson];
                bool disabled=shape.Require("disabled").AsBool();
                bool statefulGate=RouteMode&&parent.Require("fields").TryGet("block_if",out _);
                if(disabled&&!statefulGate)continue;
                if(!parent.TryGet("collision",out var collision) || parent.Require("script").AsString().EndsWith("/player.gd",StringComparison.Ordinal)) continue;
                if(RouteMode&&Snapshot.MapId=="player_home")
                {
                    string sourceScript=parent.Require("script").AsString();var sourceFields=parent.Require("fields");
                    if(sourceScript.EndsWith("/house_furniture.gd",StringComparison.Ordinal))continue;
                    if(sourceScript.EndsWith("/home_station.gd",StringComparison.Ordinal)&&sourceFields.TryGet("obj",out var sourceObject)&&sourceObject.TryGet("role",out var sourceRole)&&new[]{"bed","table","shelf"}.Contains(sourceRole.AsString()))continue;
                }
                uint layer=checked((uint)collision.Require("layer").AsInt64()),mask=checked((uint)collision.Require("mask").AsInt64());
                if(!FoundationCollision.GodotCanPair(2,1,layer,mask))continue;
                if(shape.Require("oneWay").AsBool())throw new FormatException("Source object has one-way geometry requiring an adapter.");
                Matrix4x4 matrix=FoundationCoordinates.Transform(node.Require("globalTransform"));
                var owner=new GameObject("Retained object foot: "+parent.Require("script").AsString()); owner.transform.SetParent(terrainRoot.transform,false);
                owner.transform.localPosition=matrix.GetColumn(3);
                if(RouteMode)
                {
                    string address=RouteSourcePresentation.Address(parent);routeColliderOwners[address]=owner;
                    residentFootOffsets[address]=FoundationCoordinates.ToGodot(owner.transform.localPosition)-FoundationCoordinates.Vector(parent.Require("globalTransform").Require("origin"));
                }
                Vector3 x=matrix.GetColumn(0),y=matrix.GetColumn(1);
                owner.transform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(x.y,x.x)*Mathf.Rad2Deg);
                owner.transform.localScale=new Vector3(x.magnitude,y.magnitude*Mathf.Sign(x.x*y.y-x.y*y.x),1);
                var parameters=shape.Require("parameters"); string kind=shape.Require("class").AsString(); Vector2 size;
                if(kind=="CircleShape2D")
                { float radius=(float)parameters.Require("radius").AsDouble(); FoundationCollision.Circle(owner,Vector2.zero,radius,layer,mask); size=Vector2.one*radius*2; }
                else if(kind=="RectangleShape2D")
                { size=FoundationCoordinates.Vector(parameters.Require("size")); FoundationCollision.Box(owner,new Rect(-size*.5f,size),layer,mask); }
                else throw new FormatException("Unsupported source object foot: "+kind);
                if(!disabled)SourceObjectColliders++;
                string script=parent.Require("script").AsString();
                if(RouteMode)continue;
                if(script.EndsWith("/npc.gd",StringComparison.Ordinal))
                {
                    var fields=parent.Require("fields"); string spriteId="";
                    if(fields.TryGet("data",out var data) && data.TryGet("sheet",out var art))spriteId=art.AsString();
                    Sprite sprite=catalog.GetSprite(spriteId+":down:idle");
                    if(sprite!=null)
                    { var r=SpriteNode(sprite,FoundationCoordinates.ToUnity(FoundationCoordinates.Vector(parent.Require("globalTransform").Require("origin"))),(int)FoundationCoordinates.Vector(parent.Require("globalTransform").Require("origin")).y,terrainRoot.transform); continue; }
                }
                Sprite outline=Outline(size); var marker=new GameObject("Visible pending-object footprint");marker.transform.SetParent(owner.transform,false);
                var renderer=marker.AddComponent<SpriteRenderer>(); renderer.sprite=outline;renderer.sharedMaterial=catalog.straightMaterial;renderer.sortingOrder=19000;
            }
        }
        private Sprite Outline(Vector2 size)
        {
            int width=Mathf.Max(2,Mathf.CeilToInt(size.x)),height=Mathf.Max(2,Mathf.CeilToInt(size.y));
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;
            var pixels=new Color32[width*height];var color=new Color32(224,192,112,150);
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(x==0||y==0||x==width-1||y==height-1)pixels[y*width+x]=color;
            texture.SetPixels32(pixels);texture.Apply();ownedTextures.Add(texture);
            Sprite sprite=Sprite.Create(texture,new Rect(0,0,width,height),Vector2.one*.5f,32);ownedSprites.Add(sprite);return sprite;
        }
        public void FocusCameraOnPlayer(){cameraPosition=PlayerCameraMath.Clamp(Position,Snapshot.Width,Snapshot.Height);ConfigureCamera();}
        public void Teleport(Vector2 sourcePosition)
        { Motor.StopForTransition(); MoveBody(FoundationCoordinates.ToUnity(sourcePosition)); Physics2D.SyncTransforms(); }
        private void MoveBody(Vector2 position)
        {
            // Rigidbody.position schedules a physics pose. Also synchronize the
            // visible transform for a same-frame teleport and GPU capture.
            body.position=position; avatar.transform.position=new Vector3(position.x,position.y,0);
        }
        /// <summary>A saved player-made surface (a yard path) takes precedence over the terrain below it.</summary>
        public Func<Vector2,string> SurfaceOverride { get; set; }
        public string SurfaceAt(Vector2 sourcePosition)
        {
            if(SurfaceOverride!=null){string made=SurfaceOverride(sourcePosition);if(!String.IsNullOrEmpty(made))return made;}
            int x=Mathf.FloorToInt(sourcePosition.x/32),y=Mathf.FloorToInt((sourcePosition.y+8)/32);
            if(x<0||y<0||x>=Snapshot.Width||y>=Snapshot.Height)return "";
            var cell=Snapshot.TerrainCells[y*Snapshot.Width+x]; return tileNames[cell.AtlasX];
        }
        public string TileAt(Vector2 point)
        {int x=Mathf.FloorToInt(point.x/32),y=Mathf.FloorToInt(point.y/32);return x<0||y<0||x>=Snapshot.Width||y>=Snapshot.Height?"":tileNames[Snapshot.TerrainCells[y*Snapshot.Width+x].AtlasX];}
        public bool CombatSolid(Vector2 point)
        {int x=Mathf.FloorToInt(point.x/32),y=Mathf.FloorToInt(point.y/32);if(x<0||y<0||x>=Snapshot.Width||y>=Snapshot.Height)return true;return tileSet.IsSolid(Snapshot.TerrainCells[y*Snapshot.Width+x]);}
        public bool CombatBodyFits(Vector2 point,float radius)
        {var colliders=Physics2D.OverlapCircleAll(FoundationCoordinates.ToUnity(point),radius/32,FoundationCollision.Mask(1));return !colliders.Any(c=>!c.isTrigger&&c!=foot);}
        public bool CombatClearLine(Vector2 from,Vector2 to,bool arrow=false)
        {
            var start=FoundationCoordinates.ToUnity(from);var end=FoundationCoordinates.ToUnity(to);var d=end-start;
            foreach(var hit in Physics2D.RaycastAll(start,d.normalized,d.magnitude,FoundationCollision.Mask(1)))
            {
                if(hit.collider==null||hit.collider.isTrigger||hit.collider==foot)continue;
                if(arrow&&hit.collider.gameObject.name.StartsWith("tile ",StringComparison.Ordinal))
                {string[] xy=hit.collider.gameObject.name.Substring(5).Split(',');if(xy.Length==2&&int.TryParse(xy[0],out int x)&&int.TryParse(xy[1],out int y)&&arrowOver.Contains(TileAt(new Vector2(x*32+16,y*32+16))))continue;}
                return false;
            }
            return true;
        }
        public Vector2 Sweep(Vector2 displacement)
        {
            Vector2 remaining=FoundationCoordinates.ToUnity(displacement),position=body.position;
            var filter=new ContactFilter2D { useTriggers=false, useLayerMask=true, layerMask=~0 };
            for(int slide=0;slide<4 && remaining.sqrMagnitude>1e-12f;slide++)
            {
                Physics2D.SyncTransforms();float distance=remaining.magnitude;
                int count=body.Cast(remaining/distance,filter,hits,distance+.08f/32);
                float nearest=distance;Vector2 normal=Vector2.zero;
                for(int i=0;i<count;i++)
                {
                    var hit=hits[i];if(hit.collider==foot||hit.collider.isTrigger)continue;
                    var bits=hit.collider.GetComponent<FoundationCollisionBits>();
                    if(bits==null||!FoundationCollision.GodotCanPair(2,1,bits.sourceLayer,bits.sourceMask))continue;
                    if(Vector2.Dot(remaining,hit.normal)>=0)continue;
                    float travel=Mathf.Max(0,hit.distance-.08f/32);
                    if(travel<=nearest){nearest=travel;normal=hit.normal;}
                }
                Vector2 advance=remaining/distance*nearest;position+=advance;MoveBody(position);
                if(normal==Vector2.zero){remaining=Vector2.zero;break;}
                remaining-=advance;remaining-=normal*Mathf.Min(0,Vector2.Dot(remaining,normal));
            }
            Physics2D.SyncTransforms();return FoundationCoordinates.ToGodot(position);
        }
        /// <summary>One movement step, with the picture brought up to date at once (probes read it on the next line).</summary>
        public string Step(double delta,MotionInput motion)=>Step(delta,motion,true);
        // The physics loop leaves the picture to LateUpdate: after a long frame Unity runs many steps, and each used to repaint the hero.
        private string Step(double delta,MotionInput motion,bool appearance)
        {
            Vector2 before=Position; motion.TileName=SurfaceAt(before);
            if(Combat!=null&&!motion.Paused){Combat.Player.Position=before;Combat.Player.AimDirection=Aim.Direction;Combat.BeforePhysics(delta);motion.AttackActive|=Combat.Player.AttackTimer>0;motion.BowActive|=Combat.Player.BowAnim>0;motion.CombatBusy|=Combat.TechniqueBusy;motion.CombatMovementFactor=Combat.MovementScale;}
            if(RouteMode)
            {
                ApplyEquipmentBonuses();
                motion.SpeedMultiplier=PlayerSurface.EquipmentSpeedMultiplier(Session.State.Count("boots")>0,routeBonuses.Bonus("move_speed"));
            }
            MotionFrame next=Motor.BeginStep(delta,motion); Sweep(next.VelocityPixels*(float)delta);
            string sound=Motor.CompleteStep(next,PlayerMotorModel.SourceLength(Position-before),SurfaceAt(Position));
            if(sound!=""&&stepAudio.PlayEffect("step_"+sound,Motor.Sprinting?-13:-17,UnityEngine.Random.Range(.94f,1.06f)))LastStepEffects++;
            if(Combat!=null&&!motion.Paused){Combat.Player.Position=Position;Combat.AfterPhysics(delta);}
            Session.State.Position=FoundationValue.Array(new[]{FoundationValue.Number(Position.x),FoundationValue.Number(Position.y)});if(appearance)UpdateAppearance();return sound;
        }
        private void Update()
        {
            if(!initialized||Frozen||Presenting||Snapshot==null)return;
            hitstop=Math.Max(0,hitstop-Time.unscaledDeltaTime);shake=Mathf.MoveTowards(shake,0,22*Time.unscaledDeltaTime);
            frame=input.Read();ControllerActive=frame.ControllerActive;
            if(ControllerActive!=lastController){Aim.DeviceChanged();Combat?.Cancel();rollPending=false;lastController=ControllerActive;}
            if(Session.State.InputLocked)Combat?.Cancel();
            bool panelHandled=controls.IsOpen;
            if(!controls.BlocksShortcuts&&(UnityEngine.Input.GetKeyDown(KeyCode.F9)||(!RouteMode&&frame.Pressed("menu"))))controls.Toggle();
            controls.Handle(frame);
            panelHandled|=controls.IsOpen;
            Session.State.SetUi("controls-preview",controls.IsOpen);
            if(!RouteMode&&!panelHandled&&frame.Pressed("pause"))Session.State.SetUi("player-preview",!Session.State.Paused);
            input.SetContext(true,Session.State.InputLocked);
            if(!panelHandled&&!Session.State.InputLocked&&frame.RollPressed)rollPending=true;
            Session.Clock.Tick(Time.unscaledDeltaTime*CombatTimeScale);
            if(!Session.State.Paused)clock+=Time.unscaledDeltaTime*CombatTimeScale;
            if(!Session.State.InputLocked)
            {
                Vector2 mouse=FoundationCoordinates.ToGodot(cameraView.ScreenToWorldPoint(frame.MousePosition));
                Aim.Update(Position,Motor.Facing,frame.Move,frame.Aim,frame.ControllerActive,frame.MouseAimActive,mouse,false);
                Motor.AimDirection=Aim.Direction;
            }
            RoutePresentation?.Tick(clock,Session.State);SyncRouteFeet();
        }
        private void FixedUpdate()
        {
            if(!initialized||Frozen||frame==null||Presenting||Snapshot==null||Time.frameCount<=settleFrame)return;
            if(rollPending)
            { Roll(frame.Move);rollPending=false; }
            Step(Time.fixedDeltaTime*CombatTimeScale,new MotionInput { Direction=frame.Move,SprintHeld=frame.SprintHeld,Locked=Session.State.InputLocked,Paused=Session.State.Paused },false);
        }
        private void LateUpdate()
        {
            if(!initialized||Snapshot==null)return;
            // The hero, his clothes and the lines of his techniques are drawn once per shown frame, after every physics step of it.
            if(!Frozen&&!Presenting)UpdateAppearance();
            if(!Frozen&&!Session.State.Paused)cameraPosition=PlayerCameraMath.Follow(cameraPosition,Position+CameraLead,Time.unscaledDeltaTime*CombatTimeScale);
            cameraPosition=PlayerCameraMath.Clamp(cameraPosition,Snapshot.Width,Snapshot.Height,CameraView);ConfigureCamera();
            foreach(var crown in crowns)
            {
                Vector2 at=crown.Item2,footAt=Position+new Vector2(0,12);
                bool behind=footAt.x>=at.x-25&&footAt.x<at.x+25&&footAt.y>=at.y-59&&footAt.y<at.y-5;
                crown.Item1.color=new Color(1,1,1,behind?.48f:1);
            }
        }
        private void ConfigureCamera()
        {
            cameraView.orthographic=true;cameraView.orthographicSize=PixelViewHeight>0?PixelViewHeight/64f:5.0625f;
            Vector2 offset=shake>0?UnityEngine.Random.insideUnitCircle*shake:Vector2.zero;
            Vector2 at=FoundationCoordinates.ToUnity(cameraPosition+offset);if(PixelViewHeight>0)at=BlueMapMigration.Completion.PixelPicture.Snap(at);cameraView.transform.position=new Vector3(at.x,at.y,-10);
        }
        /// <summary>The sheet of the new hero shown right now, such as hero:left:walk; empty while the original hero is shown.</summary>
        public string PixelHero {get;private set;}="";
        /// <summary>Facing right shows the left-facing pictures mirrored.</summary>
        public bool PixelHeroMirrored=>PixelHero.Length>0&&actor.flipX;
        private static readonly string[] HeroViews={"down","up","left"},HeroParts={"idle","walk","run","act"};
        private readonly IReadOnlyList<Sprite>[] heroSheets=new IReadOnlyList<Sprite>[12];private readonly string[] heroIds=new string[12];
        private HeroWardrobe heroWardrobe;
        private Vector2? heroHand;
        /// <summary>Where the new sword picture lies, seen from the hero's middle.</summary>
        public Vector2 PixelSwordAt=>combatArt==null?Vector2.zero:combatArt.PixelSwordAt;public Vector2 PixelBowAt=>combatArt==null?Vector2.zero:combatArt.PixelBowAt;
        /// <summary>The new pictures of the sword and the bow shown now, such as hand:sword:iron:false:5; empty when none.</summary>
        public string PixelSword=>combatArt==null?"":combatArt.PixelSword;
        public string PixelBow=>combatArt==null?"":combatArt.PixelBow;
        /// <summary>The lines of the hero's techniques in the new look: how many, how many pixels, and whether all are colours of the palette.</summary>
        public int PixelStrokes=>combatArt==null?0:combatArt.PixelStrokes;public int PixelLinePixels=>combatArt==null?0:combatArt.PixelLinePixels;public bool PixelLinesInPalette=>combatArt!=null&&combatArt.PixelLinesInPalette;
        /// <summary>The sheet and colours of the hero as dressed by the player, such as hero-1013|c04040|...; empty while the fixed hero is shown.</summary>
        public string PixelHeroLook=>heroWardrobe==null||PixelHero.Length==0?"":heroWardrobe.Look;
        public int PixelHeroPainted=>heroWardrobe==null?0:heroWardrobe.Painted;
        // The new picture stands on its feet; the original one is centred on the body.
        private static readonly Vector2 HeroRest=new Vector2(0,-15f/32),HeroMiddle=new Vector2(0,9f/32);
        /// <summary>Shows the hero of the new look while the new look is on: one sheet per direction and movement.</summary>
        private bool ShowPixelHero()
        {
            if(pixelGround==null){if(PixelHero.Length>0){PixelHero="";actor.flipX=false;}return false;}
            int view=DirectionRow=="down"?0:DirectionRow=="up"?1:2;
            // The hero acts while he strikes and while he shoots.
            bool striking=Combat!=null&&Combat.Player.AttackTimer>0,acting=striking||(Combat!=null&&Combat.Player.BowAnim>0);
            int part=acting?3:Motor.IsRolling||(Motor.Moving&&Motor.Sprinting)?2:Motor.Moving?1:0,key=view*4+part;
            if(heroIds[key]==null)heroIds[key]="hero:"+HeroViews[view]+":"+HeroParts[part];
            IReadOnlyList<Sprite> frames;
            if(RouteMode&&routeAppearance!=null)
            {
                // In the game the hero wears what the player chose: the wardrobe paints its sheet when the clothing changes.
                if(heroWardrobe==null)heroWardrobe=new HeroWardrobe();
                // The menu preview shows the same painted sheet, so the dressed hero is painted once (0.75).
                routeAppearance.Wardrobe=heroWardrobe;
                heroWardrobe.Show(routeAppearance.Wears(Session.State));frames=heroWardrobe.Frames(key);
            }
            else
            {
                if(heroSheets[key]==null)
                {
                    if(!BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames(heroIds[key],out var loaded))throw new FormatException("Hero sheet is missing: "+heroIds[key]);
                    heroSheets[key]=loaded;
                }
                frames=heroSheets[key];
            }
            double time=part==3?(striking?1-Combat.Player.AttackTimer/.18:1-Combat.Player.BowAnim/.25)*frames.Count:part==0?clock*6:Motor.WalkTime*11;
            int frame=part==3?Mathf.Clamp((int)time,0,frames.Count-1):(int)(Math.Abs(time)%frames.Count);
            actor.sprite=frames[frame];actor.sharedMaterial=catalog.straightMaterial;actor.flipX=DirectionRow=="right";PixelHero=heroIds[key];
            heroHand=null;
            if(part==3)
            {
                // An acting frame shows only a sleeve at the shoulder of the arm that strikes (make_wardrobe.py, SHOULDER: pixels in the frame of 64 by 96; the hero stands on pixel 90).
                // The picture of the sword or the bow brings the arm. Seen from the front or the back the hero is mirrored when he aims to the left, so the arm does not cross his face.
                Vector2 aim=striking?Combat.Player.AttackDirection:Combat.Player.BowDirection;if(view<2&&aim.x<0)actor.flipX=true;
                heroHand=HeroHand(view,actor.flipX);
            }
            return true;
        }
        /// <summary>Where the shoulder of the style-2 hero is, seen from his feet, for one view (mirrored when he is).</summary>
        private Vector2 HeroHand(int view,bool flip)
        {
            // Style 2: the wardrobe index says where the shoulder is, how dense the frames are and where the feet stand.
            if(heroWardrobe==null){heroWardrobe=new HeroWardrobe();if(routeAppearance!=null)routeAppearance.Wardrobe=heroWardrobe;}
            float x=view==2?33:42,y=38,density=64,middle=32,feet=90;
            if(heroWardrobe.TryShoulder(HeroViews[view],out var shoulder)){x=shoulder.x;y=shoulder.y;density=heroWardrobe.PixelsPerUnit;middle=heroWardrobe.FrameWidth/2f;feet=heroWardrobe.FeetRow;}
            return new Vector2((flip?middle-x:x-middle)/density,(feet-y)/density);
        }
        /// <summary>Where the style-2 sword or bow is held while the hero strikes or shoots; never null while he acts, so the picture never sits at the hero's root.</summary>
        private Vector2? CombatGrip(bool newHero)
        {
            if(newHero&&heroHand.HasValue)return (Vector2)visual.transform.localPosition+heroHand.Value;
            if(Combat==null)return null;bool striking=Combat.Player.AttackTimer>0;if(!striking&&!(Combat.Player.BowAnim>0))return null;
            // The short moment before the ground of the new look is laid (behind the loading screen): the shoulder where the style-2 hero would hold it.
            int view=DirectionRow=="down"?0:DirectionRow=="up"?1:2;Vector2 aim=striking?Combat.Player.AttackDirection:Combat.Player.BowDirection;
            bool flip=DirectionRow=="right"||(view<2&&aim.x<0);
            return (Vector2)visual.transform.localPosition+HeroRest+HeroHand(view,flip);
        }
        /// <summary>True when the last hero preview in a menu stayed inside its box.</summary>
        public bool AvatarPreviewInside=>routeAppearance==null||routeAppearance.LastPreviewInside;
        public void UpdateAppearance()
        {
            Vector2 facing=Motor.Facing;
            DirectionRow=Mathf.Abs(facing.y)>Mathf.Abs(facing.x)?(facing.y>0?"down":"up"):(facing.x>0?"right":"left");
            string column=Motor.IsRolling?"step1":Motor.Moving?(((int)(Motor.WalkTime*9)%2)==0?"step1":"step2"):"idle";
            bool newHero=ShowPixelHero();
            if(!newHero)catalog.Apply(actor,catalog.GetSprite((RouteMode?"player:":"generated:hair:m_kort:")+DirectionRow+":"+column));
            if(routeAppearance!=null){routeAppearance.Visible=RouteMode&&!newHero; if(RouteMode&&!newHero)routeAppearance.Update(Session.State,DirectionRow,column,0,Motor.IsRollSafe?.8f:1);}
            float bob=Motor.Moving?Mathf.Sin((float)Motor.WalkTime*18)*(Motor.Sprinting?1.6f:.6f):Mathf.Sin((float)clock*2.4f)*.55f;
            if(Motor.IsRolling)
            {
                float angle=(float)(1-Motor.RollTimer/PlayerMotorModel.RollTime)*360*(Motor.RollDirection.x<0?-1:1);
                visual.transform.localRotation=Quaternion.Euler(0,0,-angle);
                Vector2 pivot=Quaternion.Euler(0,0,-angle)*new Vector2(0,4f/32);
                visual.transform.localPosition=new Vector3(pivot.x,pivot.y-4f/32,0);
            }
            else { visual.transform.localRotation=Quaternion.identity;visual.transform.localPosition=new Vector3(0,-bob/32,0); }
            if(newHero)
            {
                // The frames carry their own bob; a roll turns the hero around the middle of the body.
                Vector2 stand=Motor.IsRolling?HeroMiddle+(Vector2)(visual.transform.localRotation*(HeroRest-HeroMiddle)):HeroRest;
                visual.transform.localPosition=new Vector3(stand.x,stand.y,0);
            }
            if(Combat!=null&&Combat.Player.AttackTimer>0){Vector2 lean=Combat.Player.AttackDirection*Mathf.Sin((float)(1-Combat.Player.AttackTimer/.18)*Mathf.PI)*3;visual.transform.localPosition+=new Vector3(lean.x/32,-lean.y/32,0);}
            bool flicker=Combat!=null&&Combat.Player.Invulnerable>0&&((int)(Combat.Player.Invulnerable*12)%2==0);visual.SetActive(!flicker);if(combatArt!=null){combatArt.PixelGrip=CombatGrip(newHero);}combatArt?.Draw(Combat,Position);
            actor.color=new Color(1,1,1,Motor.IsRollSafe?.8f:1);actor.sortingOrder=RouteMode?0:Mathf.RoundToInt(Position.y)+1;
            if(routeSort!=null){routeSort.enabled=RouteMode;routeSort.sortingOrder=Mathf.RoundToInt(Position.y)+1;}
        }
        private void OnGUI()
        {
            if(!initialized||Snapshot==null)return;
            Matrix4x4 old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(Screen.width/1152f,Screen.height/648f,1));
            if(controls.IsOpen)
            {
                // The controls window lies over the dimmed world; the panel draws its own wooden window.
                PixelUi.Dim();controls.Draw(new Rect(196,80,760,480));GUI.matrix=old;return;
            }
            if(RouteMode){GUI.matrix=old;return;}
            // Dev movement-preview HUD: wooden HUD plaques with cream text (ink on wood), shrinking to Small when Body does not fit.
            HudCard(new Rect(16,14,620,80),"BlueMap Quest  /  Unity: loopproef","Oorspronkelijk terrein • "+Snapshot.MapId+" • objectfuncties volgen");
            HudCard(new Rect(16,548,660,84),ControllerActive?"Linker stick lopen • L3 rennen • B rollen • rechter stick richten":"WASD / pijlen lopen • Ctrl rennen • Shift / K rollen • muis richten",
                "F1 Dorp   F2 Bos   F3 Grot   P / Start pauze   9 Opslag",Session.State.Paused?"Gepauzeerd — geen persoonlijke opslag":"Losse bewegingsproef — geen persoonlijke opslag");
            var stamina=new Rect(872,14,264,62);PixelUi.Frame("hud_card",stamina);var inner=PixelUi.Inset("hud_card",stamina);
            string staminaText="Stamina "+Math.Ceiling(Motor.Stamina.Stamina)+" / "+Motor.Stamina.Capacity;
            PixelText.DrawAuto(new Rect(inner.x,inner.y,inner.width,PixelText.LineHeight(TextTier.Body)),staminaText,PixelText.Advance(staminaText,TextTier.Body)<=inner.width?TextTier.Body:TextTier.Small,UiTones.InkOnWood,TextAnchor.UpperLeft,false);
            float barHeight=7*PixelUi.UiPx.y;
            PixelUi.Bar(new Rect(inner.x,inner.yMax-barHeight,inner.width,barHeight),(float)(Motor.Stamina.Stamina/Motor.Stamina.Capacity),Motor.Stamina.Exhausted?"fill_stamina_tired":"fill_stamina");
            if(CrosshairVisible)
            {
                Vector3 screen=cameraView.WorldToScreenPoint(FoundationCoordinates.ToUnity(Aim.Position));
                Vector2 at=new Vector2(Mathf.Clamp(screen.x*1152/Screen.width,10,1142),Mathf.Clamp((Screen.height-screen.y)*648/Screen.height,10,638));
                PixelUi.Sprite("crosshair",at);
            }
            string open=ControllerActive?"Select  Bediening aanpassen":"F9  Bediening aanpassen";var openRect=new Rect(872,82,264,36);
            var openFace=PixelUi.Inset("button_normal",openRect);
            // Body only when the label fits the face both ways (at 960x540 the 36-high button has a 9-ui-px face: Small).
            var openTier=PixelText.Advance(open,TextTier.Body)<=openFace.width&&PixelText.LineHeight(TextTier.Body)<=openFace.height+.01f?TextTier.Body:TextTier.Small;
            if(PixelUi.Button(openRect,open,false,!ControllerActive&&!controls.BlocksShortcuts,openTier))controls.Toggle();
            controls.Draw(new Rect(196,80,760,480));
            GUI.matrix=old;
        }
        /// <summary>A HUD plaque with up to three lines in ink on wood; Body when every line fits, else Small.</summary>
        private static void HudCard(Rect rect,params string[] lines)
        {
            PixelUi.Frame("hud_card",rect);var inner=PixelUi.Inset("hud_card",rect);
            var tier=TextTier.Body;
            while(tier>TextTier.Small&&(lines.Length*PixelText.LineHeight(tier)>inner.height+.01f||lines.Any(line=>PixelText.Advance(line,tier)>inner.width)))tier--;
            float lineHeight=PixelText.LineHeight(tier),y=inner.y+Mathf.Max(0,(inner.height-lines.Length*lineHeight)/2);
            foreach(var line in lines){PixelText.DrawAuto(new Rect(inner.x,y,inner.width,lineHeight),line,tier,UiTones.InkOnWood,TextAnchor.UpperLeft,false);y+=lineHeight;}
        }
        public void PlayRouteMusic(string id){if(!Frozen)stepAudio.PlayMusic(id);}
        /// <summary>The quiet background loop of a climate and part of the day; silent in automated runs.</summary>
        public bool PlayRouteAmbience(string cue){return !Frozen&&stepAudio.PlayAmbience(cue);}
        public void StopRouteAmbience(){stepAudio.StopAmbience();}
        public void PlayRouteEffect(string id) { stepAudio.PlayEffect(id,-8); }
        private void SyncRouteFeet()
        {
            if(!RouteMode||RoutePresentation==null)return;
            foreach(var pair in routeColliderOwners)if(pair.Value!=null&&RoutePresentation.Objects.TryGetValue(pair.Key,out var sourceVisual)&&sourceVisual!=null)pair.Value.SetActive(sourceVisual.activeSelf);
        }
        public void ApplyEquipmentBonuses()
        {
            if(!RouteMode||Session==null||Motor==null)return;
            if(routeBonuses==null||!ReferenceEquals(routeBonuses.State,Session.State))routeBonuses=new RouteGameplay(repository,Session.State);
            Motor.Stamina.ConfigureBonuses(routeBonuses.Bonus("stamina_max"),routeBonuses.Bonus("stamina_regen"));Motor.Stamina.ClampCapacity();
        }
        public void DrawAvatarPreview(Rect bounds,string row){routeAppearance?.DrawPreview(Session.State,bounds,row);}
        public IReadOnlyList<RouteAvatarAppearance.VisualLayer> AvatarLayers(string row,string pose="idle")=>routeAppearance?.Compose(Session.State,row,pose,0,1);
        public void RefreshRouteState() { ApplyEquipmentBonuses();RoutePresentation?.Tick(clock,Session.State);SyncRouteFeet();UpdateAppearance(); }
        public void SetRouteObjectPosition(string sourceAddress,Vector2 sourcePosition)
        { RoutePresentation?.SetPosition(sourceAddress,sourcePosition);MoveResidentFoot(sourceAddress,sourcePosition);Physics2D.SyncTransforms(); }
        private void MoveResidentFoot(string address,Vector2 sourcePosition)
        {if(routeColliderOwners.TryGetValue(address,out var owner)&&owner!=null)owner.transform.localPosition=FoundationCoordinates.ToUnity(sourcePosition+(residentFootOffsets.TryGetValue(address,out var offset)?offset:new Vector2(0,8)));}
        public void UpsertResident(string address,string kind,string sheet,int roleFrame,Vector2 position,Vector2 velocity,double time,int direction,bool resting)
        {
            if(RoutePresentation==null||terrainRoot==null)return;
            RoutePresentation.UpsertResident(address,kind,sheet,roleFrame,position,velocity,time,direction,resting);
            if(!routeColliderOwners.TryGetValue(address,out var owner)||owner==null)
            {
                owner=new GameObject("Original resident foot "+address);owner.transform.SetParent(terrainRoot.transform,false);routeColliderOwners[address]=owner;residentFootOffsets[address]=new Vector2(0,8);FoundationCollision.Box(owner,new Rect(-7,-5,14,10),1,3);dynamicResidentFeet.Add(address);SourceObjectColliders++;
            }
            MoveResidentFoot(address,position);if(RoutePresentation.Objects.TryGetValue(address,out var visualNode))owner.SetActive(visualNode.activeSelf);Physics2D.SyncTransforms();
        }
        public void RemoveResident(string address)
        {
            RoutePresentation?.RemoveResident(address);
            if(routeColliderOwners.Remove(address,out var owner)&&owner!=null){owner.SetActive(false);Destroy(owner);}
            residentFootOffsets.Remove(address);residentMoveVelocities.Remove(address);if(dynamicResidentFeet.Remove(address))SourceObjectColliders=Math.Max(0,SourceObjectColliders-1);Physics2D.SyncTransforms();
        }
        public Collider2D ResidentFoot(string address)=>routeColliderOwners.TryGetValue(address,out var owner)&&owner!=null?owner.GetComponent<Collider2D>():null;
        public Vector2 ResidentVisualPosition(string address)=>RoutePresentation?.ResidentVisualPosition(address)??Vector2.zero;
        public int ResidentVisualFrame(string address)=>RoutePresentation?.ResidentVisualFrame(address)??0;
        public void UpdateResidentWork(string address,string kind,string role,int taskIndex,bool pathEmpty,bool evening,bool resting)=>RoutePresentation?.UpdateResidentWork(address,kind,role,taskIndex,pathEmpty,evening,resting);
        public void UpdateResidentCat(string address,double panic,double calm,bool waiting)=>RoutePresentation?.UpdateResidentCat(address,panic,calm,waiting);
        public void UpdateResidentObject(string address,string kind,Vector2 position,double time,bool pulling,double progress,Vector2 playerPosition,bool netDone,bool served,bool favoriteBroth)=>RoutePresentation?.UpdateResidentObject(address,kind,position,time,pulling,progress,playerPosition,netDone,served,favoriteBroth);
        public int ResidentObjectFrame(string address)=>RoutePresentation?.ResidentObjectFrame(address)??-1;
        public Vector2 ResidentMoveVelocity(string address)=>residentMoveVelocities.TryGetValue(address,out var velocity)?velocity:Vector2.zero;
        /// <summary>Collision-resolved resident movement, including the player and other residents, excluding only its own foot.</summary>
        public Vector2 ResolveResidentMove(string address,Vector2 from,Vector2 velocity,double delta)
        {
            if(!double.IsFinite(delta)||delta<0||!float.IsFinite(from.x)||!float.IsFinite(from.y)||!float.IsFinite(velocity.x)||!float.IsFinite(velocity.y))throw new ArgumentOutOfRangeException(nameof(delta));
            Vector2 remaining=FoundationCoordinates.ToUnity(PlayerMotorModel.ScaleSource(velocity,delta)),position=FoundationCoordinates.ToUnity(from),resolvedVelocity=FoundationCoordinates.ToUnity(velocity);
            var own=ResidentFoot(address);MoveResidentFoot(address,from);Physics2D.SyncTransforms();
            for(int slide=0;slide<4&&remaining.sqrMagnitude>1e-12f;slide++)
            {
                float distance=remaining.magnitude;var center=position+FoundationCoordinates.ToUnity(new Vector2(0,8));
                var contacts=Physics2D.BoxCastAll(center,new Vector2(14f/32,10f/32),0,remaining/distance,distance+.08f/32,~0);
                float nearest=distance;Vector2 normal=Vector2.zero;
                foreach(var contact in contacts)
                {
                    var hit=contact.collider;if(hit==null||hit==own||hit.isTrigger||!hit.gameObject.activeInHierarchy)continue;
                    var bits=hit.GetComponent<FoundationCollisionBits>();if(bits==null||!FoundationCollision.GodotCanPair(1,3,bits.sourceLayer,bits.sourceMask)||Vector2.Dot(remaining,contact.normal)>=0)continue;
                    float travel=Mathf.Max(0,contact.distance-.08f/32);if(travel<=nearest){nearest=travel;normal=contact.normal;}
                }
                Vector2 advance=remaining/distance*nearest;position+=advance;MoveResidentFoot(address,FoundationCoordinates.ToGodot(position));Physics2D.SyncTransforms();
                if(normal==Vector2.zero){remaining=Vector2.zero;break;}
                remaining-=advance;remaining-=normal*Mathf.Min(0,Vector2.Dot(remaining,normal));resolvedVelocity-=normal*Mathf.Min(0,Vector2.Dot(resolvedVelocity,normal));
            }
            residentMoveVelocities[address]=FoundationCoordinates.ToGodot(resolvedVelocity);return FoundationCoordinates.ToGodot(position);
        }
        public void SetCombatSourceVisible(string sourceAddress,bool visible)
        {
            if(RoutePresentation==null)return;
            if(!visible)RoutePresentation.SetVisible(sourceAddress,false);
            else if(RoutePresentation.ClearVisibilityOverride(sourceAddress))RoutePresentation.Tick(clock,Session.State);
            SyncRouteFeet();
        }
        public void SetRouteObjectVisible(string sourceAddress,bool visible) { RoutePresentation?.SetVisible(sourceAddress,visible);SyncRouteFeet(); }
        private void OnApplicationFocus(bool focused) { if(input!=null){input.SetFocused(focused&&isActiveAndEnabled);if(!focused)Combat?.Cancel();rollPending=false;} }
        private void OnDisable() { if(initialized){Session.State.SetUi("preview-hidden",true);Motor.StopForTransition();input.SetFocused(false);} }
        private void OnEnable() { if(initialized){Session.State.SetUi("preview-hidden",false);input.SetFocused(Application.isFocused);ConfigureCamera();} }
        private void OnDestroy()
        {
            combatArt?.Dispose();input?.Dispose();if(ownsSession)Session?.Dispose();RoutePresentation?.Dispose();routeAppearance?.Dispose();heroWardrobe?.Dispose();
            foreach(var sprite in ownedSprites)Destroy(sprite);foreach(var texture in ownedTextures)Destroy(texture);
        }
    }
}
