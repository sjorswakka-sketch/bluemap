using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Atmosphere
{
 /// <summary>A discovered rest altar the player can travel to.</summary>
 public sealed class TravelPoint{public string Map,Key,Name,Spawn;public Vector2 Tile;}
 /// <summary>
 /// The world atlas: nineteen regions at their authored places, what you have visited, where you are and the next
 /// passage towards a place; and the list of rest altars you may travel to. The map never reveals an unvisited name.
 /// </summary>
 public sealed class WorldMapPanel
 {
  public sealed class Region{public string Id;public Vector2 At;}
  public static readonly Region[] Regions=
  {
   new Region{Id="steampeak",At=new Vector2(264,25)},new Region{Id="ijsdal",At=new Vector2(264,75)},new Region{Id="ridgepass",At=new Vector2(360,60)},new Region{Id="sunwell",At=new Vector2(408,85)},
   new Region{Id="dauwbos",At=new Vector2(264,139)},new Region{Id="dorstvallei",At=new Vector2(384,135)},new Region{Id="mistgarden",At=new Vector2(336,170)},new Region{Id="village",At=new Vector2(120,213)},
   new Region{Id="forest_edge",At=new Vector2(192,217)},new Region{Id="forest",At=new Vector2(264,209)},new Region{Id="watchyard",At=new Vector2(228,252)},new Region{Id="lake",At=new Vector2(120,280)},
   new Region{Id="kruipmoeras",At=new Vector2(120,333)},new Region{Id="river_mouth",At=new Vector2(294,249)},new Region{Id="coast",At=new Vector2(294,291)},new Region{Id="harbor",At=new Vector2(420,245)},
   new Region{Id="headland",At=new Vector2(522,227)},new Region{Id="gull_island",At=new Vector2(432,326)},new Region{Id="tide_cove",At=new Vector2(522,326)},
  };
  static readonly Dictionary<string,string[]> Locales=new Dictionary<string,string[]>
  {
   {"village",new[]{"smithy","shop","inn","player_home","arena_hall","arena","temple","depths1","depths2"}},{"forest",new[]{"ruins","cave","prismamine","resonance"}},{"lake",new[]{"fisher_hut","library"}},
   {"kruipmoeras",new[]{"reedvault"}},{"river_mouth",new[]{"tidal_hollow"}},{"harbor",new[]{"coast_workshop"}},
  };
  static readonly string[] Dungeons={"ruins","cave","temple","depths1","depths2","prismamine","resonance","reedvault","tidal_hollow"};
  // Lookups built once from the tables above (the panel asks them for every region on every GUI event).
  static readonly HashSet<string> RegionIds=new HashSet<string>(Regions.Select(r=>r.Id),StringComparer.Ordinal),DungeonIds=new HashSet<string>(Dungeons,StringComparer.Ordinal);
  static readonly Dictionary<string,string> PlaceRegion=BuildPlaceRegion();
  static readonly Dictionary<string,IReadOnlyList<string>> RegionPlaces=Regions.ToDictionary(r=>r.Id,r=>(IReadOnlyList<string>)Array.AsReadOnly(new[]{r.Id}.Concat(Locales.TryGetValue(r.Id,out var more)?more:Array.Empty<string>()).ToArray()),StringComparer.Ordinal);
  /// <summary>Every region and locale once, in atlas order (the places VisitedCount counts).</summary>
  static readonly string[] Places=Regions.SelectMany(r=>RegionPlaces[r.Id]).Distinct().ToArray();
  static Dictionary<string,string> BuildPlaceRegion()
  {
   var table=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var r in Regions)table[r.Id]=r.Id;
   foreach(var pair in Locales)foreach(string place in pair.Value)if(!table.ContainsKey(place))table.Add(place,pair.Key);return table;
  }
  readonly Phase6Catalog catalog;readonly Func<string,string> translate,binding;readonly Func<string,string,string> bilingual;
  InputFrame lastHandled,openingFrame;bool controller;int region,travel;
  public static readonly Rect PanelRect=new Rect(96,40,960,568),MapRect=new Rect(120,116,560,410),InfoRect=new Rect(700,116,332,410),ListRect=new Rect(120,116,560,410);
  public bool IsOpen {get;private set;} public string Tab {get;private set;}="map";public string RegionId=>Regions[region].Id;public int TravelIndex=>travel;public int Draws {get;private set;} public bool InfoFits {get;private set;}=true;
  public Func<string,bool> Visited {get;set;}=id=>false;public Func<string> CurrentMap {get;set;}=()=>"";public Func<string,string> MapTitle {get;set;}=id=>id;public Func<string,string> RouteHint {get;set;}=id=>"";
  public Func<IReadOnlyList<TravelPoint>> TravelPoints {get;set;}=()=>Array.Empty<TravelPoint>();public Func<string> TravelBlocked {get;set;}=()=>"";
  public event Action CloseRequested;public event Action<TravelPoint> TravelRequested;
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,MapRect)&&StoryUi.Contains(PanelRect,InfoRect)&&MapRect.xMax<=InfoRect.x&&Regions.All(r=>StoryUi.Contains(MapRect,NodeRect(r)));
  public WorldMapPanel(Phase6Catalog sourceCatalog,Func<string,string> translator,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;translate=translator??(s=>s);bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  public static string RegionFor(string map)=>map!=null&&PlaceRegion.TryGetValue(map,out var region)?region:"";
  /// <summary>The region itself, then its locales (read-only; shared).</summary>
  public static IReadOnlyList<string> LocalesOf(string id)=>id!=null&&RegionPlaces.TryGetValue(id,out var places)?places:Array.AsReadOnly(new[]{id});
  public bool RegionVisited(string id){foreach(string place in LocalesOf(id))if(Visited(place))return true;return false;}
  /// <summary>2 = you are here, 1 = visited, 0 = unknown.</summary>
  public int RegionState(string id)=>RegionFor(CurrentMap())==id?2:RegionVisited(id)?1:0;
  public string RegionTitle(string id)=>RegionState(id)>0?MapTitle(id):translate("Onbekend gebied");
  public string PlaceTitle(string id)=>Visited(id)||CurrentMap()==id?MapTitle(id):translate("Onbekende plek");
  public string Kind(string id)=>id!=null&&RegionIds.Contains(id)?translate("Streek"):id!=null&&DungeonIds.Contains(id)?translate("Dungeon"):id=="arena"?translate("Arena"):translate("Gebouw");
  public int VisitedCount{get{int count=0;foreach(string place in Places)if(Visited(place))count++;return count;}}
  public static Rect NodeRect(Region r){var p=new Vector2(MapRect.x+16+r.At.x*(MapRect.width-60)/560f,MapRect.y+18+r.At.y*(MapRect.height-50)/380f);return new Rect(p.x-14,p.y-14,28,28);}
  public void Open(string tab="map")
  {
   IsOpen=true;Tab=tab=="travel"?"travel":"map";string here=RegionFor(CurrentMap());int index=Array.FindIndex(Regions,r=>r.Id==here);region=index<0?Array.FindIndex(Regions,r=>r.Id=="village"):index;travel=0;Invalidate();
  }
  /// <summary>Forget the cached texts, fits and label places; the next draw reads everything again (opening does this too).</summary>
  public void Invalidate(){viewKey=null;infoKey=null;labelKey=null;rowsKey=null;fits.Clear();fitsUi=Vector2.zero;}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;}
  public void SetControllerActive(bool active){controller=active;}
  public void SetTab(string tab){if(IsOpen)Tab=tab=="travel"?"travel":"map";}
  /// <summary>Step to the nearest region in a direction, as the source atlas does.</summary>
  public void MoveRegion(Vector2 direction)
  {
   int best=region;float score=float.PositiveInfinity;
   for(int i=0;i<Regions.Length;i++)
   {
    if(i==region)continue;var delta=Regions[i].At-Regions[region].At;float forward=Vector2.Dot(delta.normalized,direction);if(forward<.2f)continue;float value=delta.magnitude/forward;if(value<score){score=value;best=i;}
   }
   region=best;
  }
  public void MoveTravel(int amount){int count=TravelPoints().Count;if(count>0)travel=(travel+amount+count)%count;}
  public bool ActivateTravel()
  {
   var points=TravelPoints();if(!IsOpen||Tab!="travel"||travel<0||travel>=points.Count)return false;TravelRequested?.Invoke(points[travel]);return true;
  }
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")||frame.Pressed("map")){CloseRequested?.Invoke();return;}
   if(frame.Pressed("ui_next_tab")||frame.Pressed("ui_prev_tab")){Tab=Tab=="map"?"travel":"map";return;}
   if(Tab=="map")
   {
    if(frame.Pressed("ui_left"))MoveRegion(Vector2.left);else if(frame.Pressed("ui_right"))MoveRegion(Vector2.right);else if(frame.Pressed("ui_up"))MoveRegion(new Vector2(0,-1));else if(frame.Pressed("ui_down"))MoveRegion(new Vector2(0,1));
   }
   else
   {
    if(frame.Pressed("ui_down"))MoveTravel(1);else if(frame.Pressed("ui_up"))MoveTravel(-1);
    if(frame.Pressed("ui_accept")||frame.Pressed("interact"))ActivateTravel();
   }
  }
  /// <summary>The info card text of the selected region, read fresh (Draw keeps its own cached copy).</summary>
  public string InfoText
  {
   get
   {
    string id=RegionId;var lines=new List<string>{RegionTitle(id),Kind(id)};var places=LocalesOf(id);
    for(int i=1;i<places.Count;i++){string place=places[i];lines.Add("· "+PlaceTitle(place)+(Visited(place)||CurrentMap()==place?" ("+Kind(place)+")":""));}
    string hint=RouteHint(id);if(hint!="")lines.Add("\n"+hint);return String.Join("\n",lines);
   }
  }
  // ---- per-event caches ----
  // OnGUI runs several events per frame. Everything the panel shows depends on the selected region, where you are, which places
  // you have visited, the language and the ui-px size, so texts, fitted tiers and label places are kept until one of those changes.
  // The route hint also follows open passages (flags), so the info card is read again at most every InfoRefresh seconds as well.
  const float InfoRefresh=.5f;
  struct Stamp
  {
   public int Region,Here;public ulong Visits;public string Map,Locale;public Vector2 Ui;
   public bool Same(Stamp o)=>Region==o.Region&&Here==o.Here&&Visits==o.Visits&&Map==o.Map&&Locale==o.Locale&&Ui==o.Ui;
  }
  Stamp now;Stamp? infoKey,labelKey;float infoAt;string infoText="";TextTier infoTier;bool infoFits=true;
  sealed class Label{public Rect Spot;public string Text;public Color Ink;}
  readonly List<Label> labels=new List<Label>();int labelsDrawn;bool selectedDrawn;
  object rowsKey;string rowsLocale;Vector2 rowsUi;readonly List<string> rowLabels=new List<string>();readonly List<TextTier> rowTiers=new List<TextTier>();
  string viewKey;bool viewController;string[] tabNames;string hintLine;string countLine;int countFor=-1;
  readonly Dictionary<(string,float,float,int),TextTier> fits=new Dictionary<(string,float,float,int),TextTier>();Vector2 fitsUi;
  /// <summary>Reads the facts of this event once: the region you are in, the visited places as bits, the language and the ui px.</summary>
  void ReadView()
  {
   string map=CurrentMap();ulong visits=0;for(int i=0;i<Places.Length&&i<64;i++)if(Visited(Places[i]))visits|=1UL<<i;
   string here=RegionFor(map);int hereIndex=-1;for(int i=0;i<Regions.Length;i++)if(Regions[i].Id==here){hereIndex=i;break;}
   now=new Stamp{Region=region,Here=hereIndex,Visits=visits,Map=map,Locale=bilingual("nl","en"),Ui=PixelUi.UiPx};
   if(fitsUi!=now.Ui||fits.Count>256){fits.Clear();fitsUi=now.Ui;}
  }
  /// <summary>Region state from this event's facts (same answer as RegionState).</summary>
  int StateOf(int index)=>now.Here==index?2:RegionVisitedBits(Regions[index].Id)?1:0;
  bool RegionVisitedBits(string id){foreach(string place in LocalesOf(id)){int bit=Array.IndexOf(Places,place);if(bit>=0&&bit<64?(now.Visits&(1UL<<bit))!=0:Visited(place))return true;}return false;}
  TextTier Fit(string text,float width,float height,int mode,TextTier from)
  {
   var key=(text??"",width,height,mode*16+(int)from);if(fits.TryGetValue(key,out var tier))return tier;
   tier=mode==0?FitLine(text,width,height,from):FitBlock(text,new Rect(0,0,width,height),out _);fits[key]=tier;return tier;
  }
  void RefreshInfo(Rect box)
  {
   float time=Time.realtimeSinceStartup;if(infoKey.HasValue&&infoKey.Value.Same(now)&&time-infoAt<InfoRefresh)return;
   string text=InfoText;if(text!=infoText||!infoKey.HasValue||infoKey.Value.Ui!=now.Ui){infoTier=FitBlock(text,box,out infoFits);infoText=text;}
   infoKey=now;infoAt=time;
  }
  void RefreshView()
  {
   if(viewKey==now.Locale&&viewController==controller)return;viewKey=now.Locale;viewController=controller;countFor=-1;
   tabNames=new[]{translate("Kaart"),bilingual("Snelreizen","Fast travel")};
   hintLine=binding("ui_prev_tab")+" / "+binding("ui_next_tab")+bilingual(" wisselen · "," switch · ")+binding("ui_cancel")+bilingual(" sluiten"," close");
  }
  string CountLine(){int count=0;for(int i=0;i<Places.Length;i++)if(i<64?(now.Visits&(1UL<<i))!=0:Visited(Places[i]))count++;if(count!=countFor||countLine==null){countFor=count;countLine=bilingual("Bezocht: ","Visited: ")+count+" / 37";}return countLine;}
  void RefreshRows(IReadOnlyList<TravelPoint> points)
  {
   if(ReferenceEquals(rowsKey,points)&&rowsLocale==now.Locale&&rowsUi==now.Ui&&rowLabels.Count==Math.Min(points.Count,9))return;
   rowsKey=points;rowsLocale=now.Locale;rowsUi=now.Ui;rowLabels.Clear();rowTiers.Clear();
   for(int i=0;i<points.Count&&i<9;i++)
   {
    var r=TravelRow(i);string label=translate(points[i].Name)+" · "+MapTitle(points[i].Map);var tier=RowTier(r.height);var face=PixelUi.Inset("button_normal",r);
    while(tier>TextTier.Small&&PixelText.Measure(label,tier).x>face.width)tier--;rowLabels.Add(label);rowTiers.Add(tier);
   }
  }
  /// <summary>Tabs stand on the window's top band: 16 ui px high (20 when selected) at PanelRect.y - 14 ui px.</summary>
  public static Rect TabRect(int index,bool selected){var ui=PixelUi.UiPx;return new Rect(680+index*172,PixelUi.Snap(PanelRect).y-14*ui.y,160,(selected?20:16)*ui.y);}
  /// <summary>One fast-travel row; it leaves room for the focus arrow on the parchment.</summary>
  public static Rect TravelRow(int index)=>new Rect(ListRect.x+16,ListRect.y+index*44,ListRect.width-16,38);
  /// <summary>Markers drawn in the last repaint of the map tab (one per region).</summary>
  public int MarkersDrawn {get;private set;}
  /// <summary>Region labels drawn in the last repaint of the map tab; the selected region always has one.</summary>
  public int LabelsDrawn {get;private set;}
  /// <summary>True when the selected region's label was drawn in the last repaint of the map tab.</summary>
  public bool SelectedLabelDrawn {get;private set;}
  /// <summary>
  /// The region names in the small pixel font, placed so that no label covers another label or a marker: below the marker, above it,
  /// right or left of it, on one line or split over two. The selected region goes first and the current one next; a name that finds
  /// no free place is left out (the info card names the selected region anyway).
  /// </summary>
  void MapLabels(Rect inner)
  {
   if(!labelKey.HasValue||!labelKey.Value.Same(now)){PlaceLabels(inner);labelKey=now;}
   foreach(var label in labels)PixelText.Draw(label.Spot,label.Text,TextTier.Small,label.Ink,null,TextAnchor.UpperCenter,false);
   LabelsDrawn=labelsDrawn;SelectedLabelDrawn=selectedDrawn;
  }
  /// <summary>Finds the label places (MapLabels draws them until region, place, visits, language or ui px change).</summary>
  void PlaceLabels(Rect inner)
  {
   var ui=PixelUi.UiPx;var marks=new List<Rect>();var placed=new List<Rect>();int drawn=0;selectedDrawn=false;labels.Clear();
   foreach(var r in Regions){var c=NodeRect(r).center;marks.Add(new Rect(c.x-6*ui.x,c.y-14*ui.y,12*ui.x,20*ui.y));}
   int here=now.Here;var order=new List<int>{region};if(here>=0&&here!=region)order.Add(here);for(int i=0;i<Regions.Length;i++)if(!order.Contains(i))order.Add(i);
   foreach(int i in order)
   {
    var r=Regions[i];int state=StateOf(i);string text=state==0?"?":MapTitle(r.Id);var c=NodeRect(r).center;
    var forms=new List<string>{text};int mid=text.Length/2,cut=-1;for(int s=0;s<text.Length;s++)if(text[s]==' '&&(cut<0||Math.Abs(s-mid)<Math.Abs(cut-mid)))cut=s;if(cut>0)forms.Add(text.Substring(0,cut)+"\n"+text.Substring(cut+1));
    Rect spot=Rect.zero;string chosen=null;
    foreach(var form in forms)
    {
     var size=PixelText.Measure(form,TextTier.Small);size.x+=2*ui.x;
     foreach(var at in new[]{new Vector2(c.x-size.x/2,c.y+10*ui.y),new Vector2(c.x-size.x/2,c.y-15*ui.y-size.y),new Vector2(c.x+8*ui.x,c.y-size.y/2),new Vector2(c.x-8*ui.x-size.x,c.y-size.y/2)})
     {
      var box=new Rect(Mathf.Clamp(at.x,inner.x,Math.Max(inner.x,inner.xMax-size.x)),at.y,size.x,size.y);bool free=box.y>=inner.y&&box.yMax<=inner.yMax;
      for(int m=0;free&&m<placed.Count;m++)free=!box.Overlaps(placed[m]);for(int m=0;free&&m<marks.Count;m++)free=m==i||!box.Overlaps(marks[m]);
      if(free){spot=box;chosen=form;break;}
     }
     if(chosen!=null)break;
    }
    if(chosen==null){if(i!=region)continue;var size=PixelText.Measure(text,TextTier.Small);size.x+=2*ui.x;spot=new Rect(Mathf.Clamp(c.x-size.x/2,inner.x,Math.Max(inner.x,inner.xMax-size.x)),c.y+10*ui.y,size.x,size.y);chosen=text;}
    placed.Add(spot);drawn++;if(i==region)selectedDrawn=true;
    labels.Add(new Label{Spot=spot,Text=chosen,Ink=state==0?UiTones.InkQuiet:i==region?UiTones.GoldOnParchment:UiTones.Ink});
   }
   labelsDrawn=drawn;
  }
  static TextTier RowTier(float height)=>PixelText.LineHeight(TextTier.Body)+6*PixelUi.UiPx.y<=height+.1f?TextTier.Body:TextTier.Small;
  static TextTier FitLine(string text,float width,float height,TextTier from){var tier=from;while(tier>TextTier.Small&&(PixelText.LineHeight(tier)>height+.1f||PixelText.Measure(text,tier).x>width))tier--;return tier;}
  static TextTier FitBlock(string text,Rect box,out bool fits){var tier=TextTier.Body;while(tier>TextTier.Small&&PixelText.Measure(text,tier,box.width).y>box.height)tier--;fits=PixelText.Measure(text,tier,box.width).y<=box.height+.5f;return tier;}
  /// <summary>The parchment map sheet: the sign frame with map_tile tiled inside its inset, on the ui-px grid.</summary>
  static void MapSheet()
  {
   PixelUi.Frame("sign",MapRect);if(Event.current.type!=EventType.Repaint)return;var inner=PixelUi.Inset("sign",MapRect);if(inner.width<=0||inner.height<=0)return;
   var ui=PixelUi.UiPx;var tile=PixelUi.PieceSize("map_tile");float tw=tile.x*ui.x,th=tile.y*ui.y;if(tw<=0||th<=0)return;
   GUI.BeginGroup(inner);for(float y=0;y<inner.height;y+=th)for(float x=0;x<inner.width;x+=tw)PixelUi.SpriteAt("map_tile",new Vector2(x,y));GUI.EndGroup();
  }
  public void Draw()
  {
   if(!IsOpen)return;Draws++;var e=Event.current;
   if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}
   if(!controller&&e.type==EventType.MouseUp&&e.button==0)
   {
    if(PixelUi.CloseRect(PanelRect).Contains(e.mousePosition)){e.Use();CloseRequested?.Invoke();return;}
    if(TabRect(0,Tab=="map").Contains(e.mousePosition))Tab="map";else if(TabRect(1,Tab=="travel").Contains(e.mousePosition))Tab="travel";
    else if(Tab=="map"){for(int i=0;i<Regions.Length;i++)if(NodeRect(Regions[i]).Contains(e.mousePosition))region=i;}
    else{var points=TravelPoints();for(int i=0;i<points.Count&&i<9;i++)if(TravelRow(i).Contains(e.mousePosition)){if(travel==i)ActivateTravel();else travel=i;}}
    e.Use();if(!IsOpen)return;
   }
   if(!controller&&e.type==EventType.MouseUp&&e.button==1){e.Use();CloseRequested?.Invoke();return;}
   ReadView();RefreshView();var tabs=tabNames;int chosen=Tab=="map"?0:1;
   for(int i=0;i<2;i++)if(i!=chosen)PixelUi.Tab(TabRect(i,false),tabs[i],false);
   PixelUi.Frame("window",PanelRect);PixelUi.Tab(TabRect(chosen,true),tabs[chosen],true);PixelUi.Close(PanelRect);
   var content=PixelUi.Inset("window",PanelRect);string title=Tab=="map"?translate("Wereldkaart"):bilingual("Snelreizen","Fast travel");
   PixelText.Draw(new Rect(MapRect.x,content.y,MapRect.width,MapRect.y-content.y),title,Fit(title,MapRect.width,MapRect.y-content.y,0,TextTier.Large),UiTones.Ink);
   if(Tab=="map")
   {
    MapSheet();int markers=0;
    for(int i=0;i<Regions.Length;i++)
    {
     var r=Regions[i];var node=NodeRect(r);int state=StateOf(i);var at=node.center;
     PixelUi.Sprite(state==2?"map_here":state==1?"map_visited":"map_unknown",at);if(i==region)PixelUi.Sprite("map_selected",at);markers++;
    }
    if(e.type==EventType.Repaint){MarkersDrawn=markers;MapLabels(PixelUi.Inset("sign",MapRect));}
    PixelUi.Frame("window_inner",InfoRect);var box=PixelUi.Inset("window_inner",InfoRect);RefreshInfo(box);InfoFits=infoFits;PixelText.Draw(box,infoText,infoTier,UiTones.Ink);
    PixelText.Draw(new Rect(MapRect.x,MapRect.yMax+6,MapRect.width,PixelText.LineHeight(TextTier.Small)),CountLine(),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
   }
   else
   {
    var points=TravelPoints();string blocked=TravelBlocked();RefreshRows(points);
    for(int i=0;i<rowLabels.Count;i++)PixelUi.ButtonFace(TravelRow(i),rowLabels[i],travel==i,true,rowTiers[i],TextAnchor.MiddleLeft);
    PixelUi.Frame("window_inner",InfoRect);var box=PixelUi.Inset("window_inner",InfoRect);
    string info=blocked!=""?blocked:points.Count==0?translate("Je hebt nog geen altaar ontdekt."):bilingual("Kies een ontdekt altaar en bevestig om erheen te reizen. Je spullen en gezondheid blijven zoals ze zijn.","Pick a discovered altar and confirm to travel there. Your items and health stay as they are.");
    PixelText.Draw(box,info,Fit(info,box.width,box.height,1,TextTier.Body),blocked!=""?UiTones.Warn:UiTones.Ink);
   }
   float small=PixelText.LineHeight(TextTier.Small);PixelText.Draw(new Rect(MapRect.x,content.yMax-small,InfoRect.xMax-MapRect.x,small),hintLine,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
  }
 }
}
