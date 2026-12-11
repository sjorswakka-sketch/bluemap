using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using UnityEngine;

namespace BlueMapMigration.Combat
{
    /// <summary>Retained enemy atlases plus the original source's geometric attack warnings, independently sorted in the world.</summary>
    public sealed class EncounterPresentation : IDisposable
    {
        readonly Phase6Catalog catalog;
        readonly Transform parent;
        readonly Dictionary<string,SpriteRenderer> renderers=new Dictionary<string,SpriteRenderer>(StringComparer.Ordinal);
        readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        readonly List<GameObject> objects=new List<GameObject>();
        readonly HashSet<string> live=new HashSet<string>(StringComparer.Ordinal);
        Sprite circle;
        Texture2D circleTexture,thornTexture;
        Sprite thorn;
        public int VisibleActors {get;private set;}
        public int WarningCount {get;private set;}
        // Style 2 is always on: creatures that have a new drawing show it, and warnings, rings, lanes and trails are painted on the pixel grid.
        BlueMapMigration.Completion.PixelLines pixelLines;
        /// <summary>How many lines and pixels the new look painted in the last frame.</summary>
        public int PixelStrokes=>pixelLines==null?0:pixelLines.Strokes;public int PixelLinePixels=>pixelLines==null?0:pixelLines.Pixels;
        /// <summary>How many creatures were drawn in the new look in the last frame.</summary>
        public int PixelFoes {get;private set;}
        static readonly Dictionary<(string,int),Sprite[]> pixelFoes=new Dictionary<(string,int),Sprite[]>();
        // Per-frame lookups that used to join strings or build arrays for every creature in every frame.
        readonly Dictionary<(string,int,int,int,int),Sprite> sheets=new Dictionary<(string,int,int,int,int),Sprite>();
        readonly Dictionary<string,string> shadowKeys=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<Sprite,string> shotNames=new Dictionary<Sprite,string>();
        static readonly HashSet<string> LaneStates=new HashSet<string>(StringComparer.Ordinal){"hb_root_warn","hb_root_hit","hb_moth_warn","hb_moth_dash"};
        static readonly float[] ChargeAngles={0f},VolleyAngles={-.45f,0,.45f};
        /// <summary>
        /// The drawing of the new look for one frame of an original creature sheet, or null when that creature is still old.
        /// A new cell is as large as the original one (the sheet is stored at 1x, 32 per unit) and is shown at twice the sheet's density,
        /// like the original cell under the creature's scale of 2, so size, place and scale stay as they were.
        /// </summary>
        public static Sprite PixelFrame(string sheet,int frame,int row=0)
        {
            // A creature that looks more than one way has a list per row: foe:<sheet>, foe:<sheet>:1, ...
            var key=(sheet,row>0?row:0);
            if(!pixelFoes.TryGetValue(key,out var list))
            {
                if(row>0)sheet=sheet+":"+row;
                if(BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames("foe:"+sheet,out var frames))
                {
                    list=new Sprite[frames.Count];
                    for(int i=0;i<list.Length;i++){list[i]=Sprite.Create(frames[i].texture,frames[i].rect,Vector2.one*.5f,frames[i].pixelsPerUnit*2,0,SpriteMeshType.FullRect);list[i].name="foe:"+sheet+":"+i;}
                }
                pixelFoes.Add(key,list);
            }
            return list==null?null:list[Mathf.Clamp(frame,0,list.Length-1)];
        }
        public Func<Vector2,Vector2,bool> ClearLine {get;set;}
        public EncounterPresentation(Phase6Catalog sourceCatalog,Transform sourceParent){catalog=sourceCatalog??throw new ArgumentNullException(nameof(sourceCatalog));parent=sourceParent;}
        Sprite Sheet(string sheet,int frame,int row,int width=16,int height=16)
        {
            var fast=(sheet,frame,row,width,height);if(sheets.TryGetValue(fast,out var seen))return seen;
            string key=sheet+"/"+frame+"/"+row+"/"+width+"/"+height;if(sprites.TryGetValue(key,out var known)){sheets[fast]=known;return known;}
            Sprite full=catalog.GetSprite("image:assets/pixel_"+sheet+".png");int density=2;if(full==null){full=catalog.GetSprite("image:assets/"+sheet+".png");density=1;}if(full==null)throw new FormatException("Retained combat atlas absent: "+sheet);
            int w=width*density,h=height*density;int columns=Math.Max(1,(int)full.rect.width/w),rows=Math.Max(1,(int)full.rect.height/h);frame=Mathf.Clamp(frame,0,columns-1);row=Mathf.Clamp(row,0,rows-1);
            var sprite=Sprite.Create(full.texture,new Rect(full.rect.x+frame*w,full.rect.y+full.rect.height-(row+1)*h,w,h),Vector2.one*.5f,32*density);sprites.Add(key,sprite);sheets[fast]=sprite;return sprite;
        }
        Sprite Circle()
        {
            if(circle!=null)return circle;circleTexture=new Texture2D(32,32,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};var pixels=new Color32[1024];for(int y=0;y<32;y++)for(int x=0;x<32;x++)pixels[y*32+x]=new Color32(255,255,255,(byte)((new Vector2(x-15.5f,y-15.5f)).sqrMagnitude<=256?255:0));circleTexture.SetPixels32(pixels);circleTexture.Apply();circle=Sprite.Create(circleTexture,new Rect(0,0,32,32),Vector2.one*.5f,32);return circle;
        }
        Sprite Thorn()
        {
            if(thorn!=null)return thorn;thornTexture=new Texture2D(32,16,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};var pixels=new Color32[512];Vector2[] polygon={new Vector2(9,0),new Vector2(-5,-4),new Vector2(-2,0),new Vector2(-5,4)};
            for(int y=0;y<16;y++)for(int x=0;x<32;x++){float px=x-15.5f,py=7.5f-y;bool inside=false;for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++){Vector2 a=polygon[i],b=polygon[j];if((a.y>py)!=(b.y>py)&&px<(b.x-a.x)*(py-a.y)/(b.y-a.y)+a.x)inside=!inside;}if(inside)pixels[y*32+x]=new Color32(217,166,77,255);}thornTexture.SetPixels32(pixels);thornTexture.Apply();thorn=Sprite.Create(thornTexture,new Rect(0,0,32,16),Vector2.one*.5f,32);return thorn;
        }
        SpriteRenderer Renderer(string key)
        {
            live.Add(key);if(renderers.TryGetValue(key,out var renderer)){renderer.gameObject.SetActive(true);return renderer;}var go=new GameObject("Original combat "+key);go.transform.SetParent(parent,false);objects.Add(go);renderer=go.AddComponent<SpriteRenderer>();renderers.Add(key,renderer);return renderer;
        }
        void Image(string key,Sprite sprite,Vector2 at,Vector2 scale,int order,Color color,double angle=0,bool straight=false)
        {var renderer=Renderer(key);if(straight||ReferenceEquals(sprite,circle)||ReferenceEquals(sprite,thorn)){renderer.sprite=sprite;renderer.sharedMaterial=catalog.straightMaterial;}else catalog.Apply(renderer,sprite);renderer.color=color;renderer.sortingOrder=order;renderer.transform.localPosition=FoundationCoordinates.ToUnity(at);renderer.transform.localScale=new Vector3(scale.x,scale.y,1);renderer.transform.localRotation=Quaternion.Euler(0,0,(float)(-angle*Mathf.Rad2Deg));}
        void Line(Vector2[] points,Color color,float width,int order,bool warning=true)
        {
            if(points.Length<2)return;
            if(pixelLines==null)pixelLines=new BlueMapMigration.Completion.PixelLines(parent,"encounter");
            // Every caller passes a fresh array, so it is turned into grid units in place (PixelLines.Add copies it).
            for(int i=0;i<points.Length;i++)points[i]=FoundationCoordinates.ToUnity(points[i]);
            pixelLines.Add(points,color,width/32,order<0);if(warning)WarningCount++;return;
        }
        static float Sin(double value)=>(float)Math.Sin(value);
        static float Clamp01(double value)=>(float)Math.Max(0,Math.Min(1,value));
        static Vector2 Side(Vector2 d)=>new Vector2(-d.y,d.x);
        static Vector2 Dir(double angle)=>new Vector2(Mathf.Cos((float)angle),Mathf.Sin((float)angle));
        void Ring(Vector2 at,double radius,Color color,int order,double first=0,double span=Math.PI*2,float width=2)
        {var points=new Vector2[33];for(int i=0;i<points.Length;i++)points[i]=at+Dir(first+span*i/(points.Length-1))*(float)radius;Line(points,color,width,order);}
        void Lane(Vector2 at,Vector2 direction,double length,double half,Color color,int order)
        {Vector2 side=Side(direction)*(float)half,end=at+direction*(float)length;Line(new[]{at-side,end-side,end+side,at+side,at-side},color,1.5f,order);Line(new[]{at,end},new Color(color.r,color.g,color.b,.45f),(float)Math.Max(2,half*1.5),order-1);}
        public void Draw(IReadOnlyList<EncounterActor> actors,IReadOnlyList<EncounterProjectile> projectiles,IReadOnlyList<EncounterPillar> pillars,bool enabled,Func<EncounterActor,bool> visible,EncounterPlayer player)
        {
            live.Clear();VisibleActors=WarningCount=PixelFoes=0;PixelShots.Clear();pixelLines?.Begin();
            if(enabled)
            {
                foreach(var actor in actors)if(visible(actor)){Actor(actor,player);VisibleActors++;}
                foreach(var projectile in projectiles)if(!projectile.Dead)Projectile(projectile);
                foreach(var pillar in pillars)Pillar(pillar);
            }
            foreach(var row in renderers)if(!live.Contains(row.Key))row.Value.gameObject.SetActive(false);
            pixelLines?.End();
        }
        void Actor(EncounterActor e,EncounterPlayer player)
        {
            int frame=0,row=0;float lift=-(float)e.AirHeight,scale=e.Number("scale",2);float size=e.Size;Color tint=e.Flash>0?new Color(3,3,3):Color.white;string behavior=e.Behavior;
            if(behavior=="animal")frame=(int)(e.Anim*.9f)%2+(e.Fleeing?2:0);
            else if(behavior=="chase")frame=(int)(e.Anim*.6f)%2+(e.Active&&Vector2.Distance(e.Position,player.Position)<e.Number("sight")?2:0);
            else if(behavior=="bat"){frame=e.State=="dash"?2:(int)(e.Time*12)%2;lift=-6+Sin(e.Time*6)*3;if(e.State=="telegraph"&&(int)(e.Time*20)%2==0)tint=new Color(2.5f,1.2f,1.2f);}
            else if(behavior=="archer"){Vector2 face=player.Position-e.Position;row=Math.Abs(face.y)>Math.Abs(face.x)?(face.y>0?0:1):(face.x>0?2:3);frame=e.State=="aim"?3:e.Desired!=Vector2.zero?1+(int)(e.Anim*.8f)%2:0;}
            else if(behavior=="mage"){frame=(int)(e.Time*2.2f)%2;lift=-5+Sin(e.Time*3)*2;if(e.State=="vanish"||e.State=="appear"){frame=3;lift=-2;float p=Clamp01(e.StateTime/e.Number(e.State=="vanish"?"vanish_time":"appear_time",1));scale*=e.State=="vanish"?1+.4f*p:1.4f-.4f*p;tint.a=e.State=="vanish"?1-.5f*p:.5f+.5f*p;}else if(e.State=="cast"||e.ActionFlash>0)frame=2;}
            else if(behavior=="spitter"){frame=(int)(e.Anim*.6f)%2;if(e.State=="windup"){frame=2;scale*=1+.12f*Clamp01(e.StateTime/e.Number("windup",1));}else if(e.State=="hop")frame=4;else if(e.ActionFlash>0)frame=3;}
            else if(behavior=="golem"){frame=e.State=="windup"?2:e.State=="recover"&&e.StateTime<.4f?3:(int)(e.Anim*.4f)%2;}
            else if(behavior=="king"){frame=e.State=="crouch"||e.State=="land"?2:e.State=="hop"?3:(int)(e.Anim*.5f)%2;if(e.Dead)tint.a=1-Clamp01(e.DeathTimer/1.6);}
            else if(behavior.StartsWith("cv_",StringComparison.Ordinal))frame=e.State=="cv_warn"?2:e.State=="cv_charge"||e.State=="cv_rest"?3:(int)(e.Time*5)%2;
            else if(behavior.StartsWith("rf_",StringComparison.Ordinal)){frame=e.State=="idle"?0:e.State=="rf_jump"?2:1;if(e.State=="rf_jump")lift=-Sin(Math.Min(1,e.StateTime/.32f)*Mathf.PI)*8;}
            else if(behavior.StartsWith("lw_",StringComparison.Ordinal))frame=e.State=="lw_warn"||e.State=="lw_song"?2:(int)(e.Time*5)%2;
            else if(behavior.StartsWith("echo_",StringComparison.Ordinal)){frame=e.State=="echo_warn"?2:e.State=="echo_dash"?3:(int)(e.Time*6)%2;if(behavior=="echo_volley")lift=-5+Sin(e.Time*5)*2;}
            else if(behavior.StartsWith("hb_",StringComparison.Ordinal)){frame=(int)(e.Time*3)%2;if(behavior=="hb_root")frame=e.State=="hb_root_warn"?2:e.State=="hb_root_hit"?3:e.State=="hb_rest"?4:frame;else{lift=-6+Sin(e.Time*6)*2;frame=e.State=="hb_moth_warn"?2:e.State=="hb_moth_dash"?3:e.Distracted?4+(int)(e.Time*3)%2:frame;}}
            else if(behavior.StartsWith("ad_",StringComparison.Ordinal)){frame=e.State=="ad_warn"||e.State=="ad_warn2"?2:e.State=="ad_swing"||e.State=="ad_pulse"?3:e.Desired.magnitude>1?(int)(e.Anim*2)%2:0;if(e.Kind=="ad_wisp")lift=Sin(e.Time*2)*3;}
            if(e.Kind=="guardian"){frame=e.State=="dormant"?6:e.State=="waking"?((e.StateTime<1.8*.35)?6:7):e.State=="charge_windup"?2:e.State=="charge_dash"?3:e.State=="stunned"?6:e.State=="slam_windup"?4:e.State=="slam_recover"?e.StateTime<.4f?5:0:e.State=="phase_shift"?7:e.State=="dying"?(int)(e.StateTime*8)%2==0?6:7:(int)(e.Anim*.4f)%2;if(e.State=="dormant")tint=new Color(.55f,.55f,.7f);}
            int order=Mathf.RoundToInt(e.Position.y);if(!shadowKeys.TryGetValue(e.Address,out var shadowKey)){shadowKey=e.Address+"/shadow";shadowKeys.Add(e.Address,shadowKey);}Image(shadowKey,Circle(),e.Position+new Vector2(0,size*.44f),new Vector2(e.Number("shadow",10)*2/32,e.Number("shadow",10)*.7f/32),order-1,new Color(0,0,0,.3f));
            // A kind without a style-2 frame keeps its retained sheet, so nothing is lost.
            string sheetName=e.Text("sheet",e.Kind);Sprite fresh=PixelFrame(sheetName,frame,row);
            if(fresh!=null){PixelFoes++;Image(e.Address,fresh,e.Position+new Vector2(0,lift),Vector2.one*scale,order,tint,0,true);}
            else Image(e.Address,Sheet(sheetName,frame,row,(int)e.Number("cell",16),(int)e.Number("cell",16)),e.Position+new Vector2(0,lift),Vector2.one*scale,order,tint);
            Warnings(e,order);
        }
        void Warnings(EncounterActor e,int order)
        {
            Color amber=new Color(1,.67f,.35f,.85f),red=new Color(1,.25f,.3f,.85f),blue=new Color(.55f,.8f,1,.85f);Vector2 at=e.Position;
            if(e.State=="cv_warn"){float length=e.Behavior=="cv_ram"?110:220;for(int i=16;i<length;i+=8)if(!(ClearLine?.Invoke(at,at+e.Aim*i)??true)){length=i;break;}Lane(at,e.Aim,length,9,amber,order-2);Ring(at+new Vector2(0,-27),7,amber,order+1,-Mathf.PI/2,Mathf.PI*2*Clamp01(e.StateTime/.85f));}
            if(e.State=="rf_warn"||e.State=="lw_warn"||e.State=="telegraph"||e.State=="aim")Line(new[]{at+e.Aim*15,at+e.Aim*65},amber,3,order-1);
            if(e.State=="echo_warn")foreach(float angle in e.Behavior=="echo_charge"?ChargeAngles:VolleyAngles){Vector2 d=Dir(Mathf.Atan2(e.Aim.y,e.Aim.x)+angle);Line(new[]{at+d*14,at+d*(e.Behavior=="echo_charge"?112:90)},e.Behavior=="echo_charge"?blue:new Color(.95f,.6f,1,.8f),3,order-1);}
            if(e.State=="windup"&&e.Behavior=="spitter"){int count=(int)e.Number("fan");float progress=Clamp01(e.StateTime/e.Number("windup",1));for(int i=0;i<count;i++){Vector2 d=Dir(Mathf.Atan2(e.Aim.y,e.Aim.x)+(i-(count-1)/2f)*e.Number("fan_spread"));Line(new[]{at+new Vector2(0,6)+d*16,at+new Vector2(0,6)+d*(26+16*progress)},new Color(1,1,.7f,.5f+.5f*progress),2,order+1);}}
            if(e.State=="cast"&&e.Behavior=="mage"){float p=Clamp01(e.StateTime/e.Number("cast_time",1));Ring(at+new Vector2(0,-27),2+6*p,new Color(.85f,.6f,1,.9f),order+1);}
            if(e.State=="windup"&&e.Behavior=="golem")Ring(at+new Vector2(0,e.Size*.3f),56*Clamp01(e.StateTime/.9f),red,order-2);
            if(e.State=="crouch"&&e.Kind=="king")Ring(e.HopTo,e.HopPhase==1?64:e.HopPhase==2?74:86,amber,-9000);
            if(e.State!=null&&LaneStates.Contains(e.State))Lane(e.Origin+e.Aim*(e.Behavior=="hb_root"?18:0),e.Aim,Math.Max(0,e.Length-(e.Behavior=="hb_root"?18:0)),12,new Color(.85f,.72f,.45f,.9f),-9000);
            if(e.Kind!="ad_wisp"&&(e.State=="ad_warn"||e.State=="ad_warn2"||e.State=="ad_swing"))
            {float angle=Mathf.Atan2(e.Aim.y,e.Aim.x);Ring(e.Origin,118,amber,-9000,angle-.58f,1.16f);Line(new[]{e.Origin,e.Origin+Dir(angle-.58f)*118},amber,2,-9000);Line(new[]{e.Origin,e.Origin+Dir(angle+.58f)*118},amber,2,-9000);}
            if(e.Kind=="ad_wisp"&&(e.State=="ad_warn"||e.State=="ad_pulse")){float angle=Mathf.Atan2(e.Aim.y,e.Aim.x);Ring(e.Origin,e.State=="ad_warn"?148:e.Pulse,blue,-9000,angle+.52f,Mathf.PI*2-1.04f);}
            if(e.Behavior=="lw_guard"&&e.GuardBroken<=0)Ring(at,18,blue,order+1,Mathf.Atan2(e.Aim.y,e.Aim.x)-.9f,1.8f,4);
            if(e.State=="lw_song")Ring(at,24+e.StateTime*28,new Color(.3f,1,.55f,.7f),order-1);
            if(e.State=="charge_windup"&&e.Kind=="guardian")Lane(at+new Vector2(0,14),e.Aim,e.Length,e.Radius+9,red,-9000);
            if(e.State=="slam_windup"&&e.Kind=="guardian"){Ring(at+new Vector2(0,14),78,red,-9000);foreach(float angle in e.SlamAngles)Line(new[]{at+new Vector2(0,14)+Dir(angle)*78,at+new Vector2(0,14)+Dir(angle)*168},red,2,-9000);}
            if(e.State=="phase_shift")Ring(at+new Vector2(0,14),60,new Color(.7f,.45f,1,.8f),-9000);
            if(e.State=="stunned"||e.GuardBroken>0)Ring(at+new Vector2(0,-e.Size*.4f),8,new Color(1,.9f,.5f),order+1,e.Time*4,Mathf.PI);
        }
        /// <summary>The new pictures of what flew through the air in the last frame, such as shot:arrow:12.</summary>
        public readonly List<string> PixelShots=new List<string>();
        /// <summary>
        /// The picture of the new look for something that flies. What has a direction (arrows, the shard, the thorn) is drawn in 24 directions
        /// and the rock in 8 stages of its tumble; the slime and the orb only change shape. Null when there is no new picture.
        /// </summary>
        public static Sprite PixelShot(string kind,bool playerOwned,double angle,double age)
        {
            string id=playerOwned?"shot:arrow":kind=="guardian_shard"?((int)(age*10)%2==0?"shot:shard":"shot:shard:lit"):kind=="cv_thorn"?"shot:thorn":kind=="rock"?"shot:rock":kind=="slimeball"?"shot:slime":kind=="arcane_orb"||kind=="prism_spark"?"shot:orb":"shot:bolt";
            if(!BlueMapMigration.Completion.PixelArtLibrary.Shared.TryFrames(id,out var frames))return null;
            int frame=id=="shot:slime"?(int)(age*8):id=="shot:orb"?(int)(age*12):Mathf.RoundToInt((float)(angle/(2*Math.PI)*frames.Count));
            frame%=frames.Count;if(frame<0)frame+=frames.Count;return frames[frame];
        }
        // Lays the new picture on whole pixels, never turned and never see-through: one that fades goes out instead.
        // False only when the art library has no picture for it at all; the retained sheet is then drawn so nothing goes missing.
        bool Shot(EncounterProjectile p,double angle,float alpha)
        {
            var sprite=PixelShot(p.Kind,p.PlayerOwned,angle,p.Age);if(sprite==null)return false;if(alpha<.34f)return true;
            Image(p.Id,sprite,p.Position,Vector2.one,Mathf.RoundToInt(p.Position.y)+1,Color.white,0,true);
            var node=renderers[p.Id].transform;var at=node.localPosition;node.localPosition=new Vector3(Mathf.Round(at.x*32)/32,Mathf.Round(at.y*32)/32,at.z);node.localRotation=Quaternion.identity;
            if(!shotNames.TryGetValue(sprite,out var shotName)){shotName=sprite.name;shotNames.Add(sprite,shotName);}PixelShots.Add(shotName);return true;
        }
        void Projectile(EncounterProjectile p)
        {
            if(p.Kind=="cv_thorn"){float heading=Mathf.Atan2(p.Velocity.y,p.Velocity.x);if(!Shot(p,heading,1))Image(p.Id,Thorn(),p.Position,Vector2.one,Mathf.RoundToInt(p.Position.y)+1,Color.white,heading);Line(new[]{p.Position-p.Velocity.normalized*12,p.Position},new Color(.7f,.9f,.4f,.5f),2,Mathf.RoundToInt(p.Position.y),false);return;}
            double angle=p.PlayerOwned?Mathf.Atan2(p.Direction.y,p.Direction.x)+p.Spin:p.Kind=="arrow"||p.Kind=="guardian_shard"?Mathf.Atan2(p.Velocity.y,p.Velocity.x):p.Age*8;
            string sheet=p.PlayerOwned?"items_boog":p.Kind=="arcane_orb"||p.Kind=="prism_spark"?"arcane_orb":p.Kind=="guardian_shard"?"depths_objects":"projectiles";
            int frame=p.PlayerOwned?2:sheet=="arcane_orb"?(int)(p.Age*12)%4:p.Kind=="guardian_shard"?3+(int)(p.Age*10)%2:p.Kind=="rock"?1:p.Kind=="slimeball"?2:0;float alpha=p.State=="fading"?Clamp01(p.Timer/.25f):p.State=="bounce"?Clamp01(p.Timer/.4f*1.5f):1;
            if(!Shot(p,angle,alpha))Image(p.Id,Sheet(sheet,frame,0),p.Position,Vector2.one*2,Mathf.RoundToInt(p.Position.y)+1,new Color(1,1,1,alpha),angle);
            if(p.PlayerOwned&&p.State=="flying")Line(new[]{p.Position-p.Direction*(p.Precise?24:16),p.Position},p.Precise?new Color(.4f,.85f,1,.8f):new Color(1,1,1,.3f),p.Precise?3:2,Mathf.RoundToInt(p.Position.y),false);
            if(p.Trail.Count>1)Line(p.Trail.ToArray(),new Color(.75f,.5f,1,.3f),3,Mathf.RoundToInt(p.Position.y),false);
        }
        /// <summary>
        /// The style-2 id of the guardian pillars (frame 0 still, frame 1 charging or hit), looked up as foe:&lt;id&gt; like a creature.
        /// The sheet is stored at its own density (1x, 32 pixels per tile: frames of 32 by 64); Pillar sizes it to the original pillar.
        /// </summary>
        public const string PillarArt="depths_pillar";
        /// <summary>The style-2 picture a pillar falls back on while foe:depths_pillar is not in the library: the pillar of the vault.</summary>
        public const string PillarStandIn="objects:vaultpillar";
        /// <summary>The style-2 pillar frame as the library holds it (its own pixels per unit and pivot), or the vault pillar when the pillar sheet is missing.</summary>
        public static Sprite PillarFrame(int frame)
        {
            var art=BlueMapMigration.Completion.PixelArtLibrary.Shared;
            if((!string.IsNullOrEmpty(PillarArt)&&art.TryFrames("foe:"+PillarArt,out var frames)&&frames.Count>0)||(art.TryFrames(PillarStandIn,out frames)&&frames.Count>0))
                return frames[Mathf.Clamp(frame,0,frames.Count-1)];
            return null;
        }
        /// <summary>The picture of the pillar shown in the last frame, such as foe:depths_pillar:1.</summary>
        public string PillarLook {get;private set;}="";
        void Pillar(EncounterPillar p)
        {
            var renderer=Renderer(p.Address);if(renderer.GetComponent<Collider2D>()==null)FoundationCollision.Box(renderer.gameObject,new Rect(-11,1,22,14),1,1);
            int pillarFrame=p.Charging&&p.Windup>0||p.Flash>0?1:0;var pillarArt=PillarFrame(pillarFrame);float scale=2,lift=32;
            if(pillarArt!=null)
            {
                // As wide as the original pillar (32 world px, one tile) whatever density the sheet is stored at, and standing on the same foot:
                // the original 16x32 cell drawn at 2x around p.Position+(0,-16) ends 16 px below p.Position.
                scale=pillarArt.pixelsPerUnit/pillarArt.rect.width;lift=pillarArt.pivot.y/pillarArt.pixelsPerUnit*scale*32;
                Image(p.Address,pillarArt,p.Position+new Vector2(0,16-lift),Vector2.one*scale,Mathf.RoundToInt(p.Position.y),Color.white,0,true);
                var node=renderer.transform;var at=node.localPosition;node.localPosition=new Vector3(Mathf.Round(at.x*32)/32,Mathf.Round(at.y*32)/32,at.z);
                PillarLook=pillarArt.name;
            }
            else{renderer.sprite=null;PillarLook="";}
            // The collider keeps the original pillar foot in the world (22 by 14 px, its middle 8 px below p.Position), whatever the picture's scale and pivot:
            // with the original 2x scale and lift 32 this is the old offset -24/64 and size 22/64 by 14/64.
            var collider=renderer.GetComponent<BoxCollider2D>();if(collider!=null){collider.offset=new Vector2(0,(8-lift)/32f/scale);collider.size=new Vector2(22f/32/scale,14f/32/scale);}
            if(p.Charging&&p.Windup>0)foreach(double angle in p.Angles)Line(new[]{p.Position+new Vector2(0,2)+Dir(angle)*22,p.Position+new Vector2(0,2)+Dir(angle)*(p.Rings>1?90:150)},new Color(1,.25f,.3f,.65f),p.Rings>1?2:3,-9000);
        }
        public void Clear(){foreach(var obj in objects)if(obj!=null)UnityEngine.Object.Destroy(obj);objects.Clear();renderers.Clear();pixelLines?.Dispose();pixelLines=null;shadowKeys.Clear();shotNames.Clear();}
        public void Dispose(){Clear();foreach(var sprite in sprites.Values)UnityEngine.Object.Destroy(sprite);sprites.Clear();sheets.Clear();if(circle!=null)UnityEngine.Object.Destroy(circle);if(circleTexture!=null)UnityEngine.Object.Destroy(circleTexture);if(thorn!=null)UnityEngine.Object.Destroy(thorn);if(thornTexture!=null)UnityEngine.Object.Destroy(thornTexture);}
    }
}
