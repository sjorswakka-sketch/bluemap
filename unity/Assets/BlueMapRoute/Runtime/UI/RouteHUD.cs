using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Foundation;
using BlueMapMigration.Residents;
using UnityEngine;

namespace BlueMapMigration.Route
{
    // Quiet in-world HUD in style 2 (wood cards, parchment toasts, gold banners); item notices have their own right-hand lane.
    public sealed class RouteHUD
    {
        private readonly RouteWorldController route;
        public string StoryTrackerText{get;set;}="";
        public bool LayoutProofActive{get;set;}
        public string SignSpeaker="";
        public string[] SignLines=Array.Empty<string>();
        public int LastInventoryRows {get;private set;}
        public int LastDialogueLines {get;private set;}
        public bool InventorySelectionVisible {get;private set;}
        private readonly List<Rect> receiptBounds=new List<Rect>();
        public Rect LastMessageBounds {get;private set;}
        public Rect LastTrackerBounds {get;private set;}
        public bool TrackerTextFits {get;private set;}=true;
        public Rect LastTechniqueBounds {get;private set;}
        public Rect LastAmmoBounds {get;private set;}
        public IReadOnlyList<Rect> LastReceiptBounds=>receiptBounds;
        public bool ReceiptsVisible=>receiptBounds.Count>0;
        /// <summary>Every receipt text of the last draw fits its toast on the PixelText metrics.</summary>
        public bool ReceiptTextFits {get;private set;}=true;
        private readonly List<Rect> receiptScreens=new List<Rect>();
        /// <summary>The toast of each receipt in screen px as drawn on the last Repaint (edges on the ui-px grid).</summary>
        public IReadOnlyList<Rect> LastReceiptScreens=>receiptScreens;
        /// <summary>The message text fits its toast on the PixelText metrics.</summary>
        public bool MessageTextFits {get;private set;}=true;
        /// <summary>The clock icon of the last draw: clock_sun, clock_low_sun or clock_moon ("" without a clock).</summary>
        public string LastClockIcon {get;private set;}="";
        public RouteHUD(RouteWorldController controller){route=controller;}
        private string T(string nl,string en)=>route.T(nl,en);
        // Text on the wood cards gets the wood-0 shadow; text on parchment, paper and buttons has none.
        private static void OnWood(Rect r,string s,TextTier tier,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true,Color? ink=null)=>PixelText.DrawAuto(r,s,tier,ink??UiTones.InkOnWood,align,wrap);
        private static void OnPaper(Rect r,string s,TextTier tier,TextAnchor align=TextAnchor.UpperLeft,bool wrap=true,Color? ink=null)=>PixelText.Draw(r,s,tier,ink??UiTones.Ink,null,align,wrap);
        // OnGUI runs Layout, Repaint and input events every frame, and each asked the font to measure every text again. A fitted tier, a
        // wrapped height or a line width only changes with the text, the tier, the room or the ui-px size, so they are kept here until the
        // ui px change (checked once per Draw) or the table grows past its limit. Values are plain numbers; nothing shared can be changed.
        private static readonly Dictionary<(string,int,float,float,int),float> fitted=new Dictionary<(string,int,float,float,int),float>();
        private static Vector2 fittedUi;
        /// <summary>Forget every kept text measurement (probes may call this between cases; the HUD refills it as it draws).</summary>
        public static void ClearTextCache(){fitted.Clear();fittedUi=Vector2.zero;}
        private static void CheckTextCache(){var ui=PixelUi.UiPx;if(ui!=fittedUi||fitted.Count>1024){fitted.Clear();fittedUi=ui;}}
        private static TextTier Shrink(string s,TextTier tier,float width,float height)
        {
            var key=(s??"",(int)tier,width,height,0);if(fitted.TryGetValue(key,out float known))return (TextTier)(int)known;
            while(tier>TextTier.Small&&PixelText.Measure(s,tier,width).y>height)tier--;fitted[key]=(int)tier;return tier;
        }
        private static TextTier ShrinkLine(string s,TextTier tier,float width)
        {
            var key=(s??"",(int)tier,width,0f,1);if(fitted.TryGetValue(key,out float known))return (TextTier)(int)known;
            while(tier>TextTier.Small&&PixelText.Measure(s,tier).x>width)tier--;fitted[key]=(int)tier;return tier;
        }
        /// <summary>PixelText.Height, kept.</summary>
        private static float Height(string s,TextTier tier,float width)
        {
            var key=(s??"",(int)tier,width,0f,2);if(fitted.TryGetValue(key,out float known))return known;
            float height=PixelText.Height(s,tier,width);fitted[key]=height;return height;
        }
        /// <summary>The one-line width of PixelText.Measure, kept.</summary>
        private static float LineWidth(string s,TextTier tier)
        {
            var key=(s??"",(int)tier,0f,0f,3);if(fitted.TryGetValue(key,out float known))return known;
            float width=PixelText.Measure(s,tier).x;fitted[key]=width;return width;
        }
        // Texts built from many parts are joined once per frame (or when their parts change), not on every GUI event.
        private int controlsFrame=-1;private bool controlsCombat;private string controlsLocale;private string controlsText="";
        private string levelText="";private int levelAt=-1;private long levelCurrent=-1,levelNeeded=-1;private bool levelMax;private string levelLocale;private long coinsAt=long.MinValue;private string coinsText="";
        private static TextTier Title(float room)=>PixelText.LineHeight(TextTier.Large)<=room?TextTier.Large:TextTier.Body;
        private static void Card(Rect r)=>PixelUi.Frame("hud_card",r);
        private static void Toast(Rect r)=>PixelUi.Frame("toast",r);
        private bool Button(Rect rect,string label,bool selected=false)
        {
            // The face is always drawn; with a controller the selection moves the focus and mouse clicks are ignored (as before).
            PixelUi.ButtonFace(rect,label,selected,true,TextTier.Body,TextAnchor.MiddleCenter);
            return GUI.enabled&&!route.ControllerActive&&PixelUi.Clicked(rect);
        }
        public void Draw()
        {
            if(LayoutProofActive)return;CheckTextCache();
            var game=route.Gameplay;var state=game.State;receiptBounds.Clear();LastMessageBounds=Rect.zero;LastTrackerBounds=Rect.zero;LastTechniqueBounds=Rect.zero;LastAmmoBounds=Rect.zero;TrackerTextFits=true;ReceiptTextFits=true;MessageTextFits=true;LastClockIcon="";bool repaint=Event.current!=null&&Event.current.type==EventType.Repaint;if(repaint)receiptScreens.Clear();
            Card(new Rect(18,16,298,118));OnWood(new Rect(32,21,270,28),route.AreaName,ShrinkLine(route.AreaName,TextTier.Body,270),TextAnchor.MiddleLeft,false);
            DrawHearts(32,52,(int)state.Hp,(int)game.MaxHp);
            var stamina=route.World.Motor.Stamina;PixelUi.Bar(new Rect(32,74,270,16),(float)(stamina.Stamina/stamina.Capacity),stamina.Exhausted?"fill_stamina_tired":"fill_stamina");
            var progress=route.Progression.Progress;DrawLevel(32,97,LevelLine(progress.Level,progress.Current,progress.Needed,progress.AtMax),CoinsLine(state.Coins));
            Card(new Rect(886,16,248,58));OnWood(new Rect(900,21,222,26),"BlueMap Quest",TextTier.Body,TextAnchor.MiddleLeft,false);OnWood(new Rect(900,47,222,20),T("Unity-versie 0.74","Unity version 0.74"),TextTier.Small,TextAnchor.MiddleLeft,false,UiTones.InkQuietOnWood);
            // A background save is still being written: a quiet word in the corner, nothing blocks (never in automated runs).
            if(route.SaveInProgress)OnWood(new Rect(1036,47,88,20),T("Opslaan…","Saving…"),TextTier.Small,TextAnchor.MiddleRight,false,UiTones.InkQuietOnWood);
            if(route.Message!=""){LastMessageBounds=new Rect(326,18,550,84);Toast(LastMessageBounds);var tier=Shrink(route.Message,TextTier.Body,518,64);MessageTextFits=Height(route.Message,tier,518)<=64.5f;OnPaper(new Rect(342,28,518,64),route.Message,tier);}
            if(!state.InputLocked&&!game.DialogueOpen&&!state.Ended)
            {
                float noticeY=90;
                foreach(string notice in route.ItemNotices)
                {
                    var tier=Shrink(notice,TextTier.Body,222,54);float needed=Height(notice,tier,222);
                    float height=Mathf.Clamp(needed+18,44,72);ReceiptTextFits&=needed<=height-18+.5f;
                    var noticeRect=new Rect(886,noticeY,248,height);receiptBounds.Add(noticeRect);Toast(noticeRect);if(repaint)receiptScreens.Add(PixelUi.LastFrameScreen);OnPaper(new Rect(898,noticeY+9,222,height-18),notice,tier,TextAnchor.MiddleLeft);noticeY+=height+6;
                }
            }
            if(route.Modal==""&&!game.DialogueOpen)
            {
                if(StoryTrackerText!="")
                {var tier=Shrink(StoryTrackerText,TextTier.Body,270,160);float needed=Height(StoryTrackerText,tier,270);float trackerHeight=Mathf.Clamp(needed+20,60,180);TrackerTextFits=needed<=trackerHeight-20+.1f;LastTrackerBounds=new Rect(18,144,298,trackerHeight);Toast(LastTrackerBounds);OnPaper(new Rect(32,154,270,trackerHeight-20),StoryTrackerText,tier);}
                else if(state.QuestState("kat")=="active")
                {Toast(new Rect(18,144,298,82));OnPaper(new Rect(32,151,270,26),T("Pim zoekt Muis","Pim is looking for Muis"),ShrinkLine(T("Pim zoekt Muis","Pim is looking for Muis"),TextTier.Body,270),TextAnchor.MiddleLeft,false);string quest=route.Translate(game.QuestText("kat"));OnPaper(new Rect(32,180,270,38),quest,TextTier.Small,TextAnchor.UpperLeft,true,UiTones.InkQuiet);}
                Toast(new Rect(18,589,1116,43));string controls=Controls();OnPaper(new Rect(32,593,1090,35),controls,TextTier.Small,TextAnchor.MiddleLeft);
                if(route.CurrentTarget!=null)DrawPrompt(new Rect(360,526,432,48),route.BindingLabel("interact"),route.Translate(route.CurrentTarget.Label));
                if(route.NearbyPassage!=""&&route.Message==""){Toast(new Rect(326,114,550,48));OnPaper(new Rect(342,121,518,34),route.NearbyPassage,Shrink(route.NearbyPassage,TextTier.Body,518,34),TextAnchor.MiddleLeft);}
                LastGardenHintBounds=Rect.zero;LastWaterInfoBounds=Rect.zero;LastRegionBounds=Rect.zero;LastArenaBounds=Rect.zero;LastClockBounds=Rect.zero;
                if(route.AchievementBanner!="")
                {
                    // Both lines sit inside the banner inset (on the paper, not on the gold rim): Small heading, then the name in the rest.
                    LastAchievementBounds=new Rect(376,86,400,64);PixelUi.Frame("banner_gold",LastAchievementBounds);string head=route.Translate("Prestatie behaald!");var inner=PixelUi.Inset("banner_gold",LastAchievementBounds);float headH=PixelText.LineHeight(TextTier.Small);
                    OnPaper(new Rect(inner.x,inner.y,inner.width,headH),head,TextTier.Small,TextAnchor.MiddleCenter,false,UiTones.GoldOnParchment);var nameRect=new Rect(inner.x,inner.y+headH,inner.width,Math.Max(0,inner.height-headH));
                    OnPaper(nameRect,route.AchievementBanner,ShrinkLine(route.AchievementBanner,(TextTier)Math.Min((int)TextTier.Body,(int)PixelText.FitTier(nameRect.height)),nameRect.width),TextAnchor.MiddleCenter,false);
                }
                else LastAchievementBounds=Rect.zero;
                if(route.ClockText!="")
                {
                    LastClockBounds=new Rect(1004,80,130,30);Card(LastClockBounds);string phase=ResidentSocialModel.PhaseAt(state.DayTime);LastClockIcon=phase=="dag"?"clock_sun":phase=="nacht"?"clock_moon":"clock_low_sun";
                    var icon=PixelUi.LogicalSize(LastClockIcon);var inner=PixelUi.Inset("hud_card",LastClockBounds);PixelUi.SpriteAt(LastClockIcon,new Vector2(inner.x,LastClockBounds.center.y-icon.y/2));
                    float tx=inner.x+icon.x+2*PixelUi.UiPx.x;OnWood(new Rect(tx,inner.y,inner.xMax-tx,inner.height),route.ClockText,ShrinkLine(route.ClockText,PixelText.FitTier(inner.height+2*PixelUi.UiPx.y),inner.xMax-tx),TextAnchor.MiddleCenter,false);
                }
                if(route.ArenaBannerTime>0&&route.ArenaBannerTitle!="")
                {
                    // Title and subtitle share the banner inset; the subtitle keeps one line of its own tier, the title takes the rest.
                    bool sub=route.ArenaBannerSub!="";LastArenaBounds=new Rect(326,232,500,sub?84:52);PixelUi.Frame("banner_gold",LastArenaBounds);var inner=PixelUi.Inset("banner_gold",LastArenaBounds);
                    var subTier=sub?ShrinkLine(route.ArenaBannerSub,(TextTier)Math.Min((int)TextTier.Body,(int)PixelText.FitTier(inner.height/2)),inner.width):TextTier.Small;float subH=sub?PixelText.LineHeight(subTier):0;
                    var titleRect=new Rect(inner.x,inner.y,inner.width,Math.Max(0,inner.height-subH));
                    OnPaper(titleRect,route.ArenaBannerTitle,ShrinkLine(route.ArenaBannerTitle,Title(titleRect.height),titleRect.width),TextAnchor.MiddleCenter,false,UiTones.GoldOnParchment);
                    if(sub)OnPaper(new Rect(inner.x,titleRect.yMax,inner.width,subH),route.ArenaBannerSub,subTier,TextAnchor.MiddleCenter,false);
                }
                if(route.RangeStatus!="")
                {var bar=new Rect(476,170,200,40);Card(bar);var inner=PixelUi.Inset("hud_card",bar);bool hurry=route.RangeState=="run"&&route.RangeTimeLeft<5;OnWood(inner,route.RangeStatus,ShrinkLine(route.RangeStatus,PixelText.FitTier(inner.height+2*PixelUi.UiPx.y),inner.width),TextAnchor.MiddleCenter,false,hurry?UiTones.WarnOnWood:UiTones.InkOnWood);}
                if(route.ArenaStatus!="")
                {var bar=new Rect(371,170,410,36);Card(bar);var inner=PixelUi.Inset("hud_card",bar);OnWood(inner,route.ArenaStatus,ShrinkLine(route.ArenaStatus,PixelText.FitTier(inner.height+2*PixelUi.UiPx.y),inner.width),TextAnchor.MiddleCenter,false);}
                if(route.RegionStatus!="")
                {LastRegionBounds=new Rect(371,170,410,52);Card(LastRegionBounds);OnWood(new Rect(381,174,390,24),route.RegionStatus,ShrinkLine(route.RegionStatus,PixelText.FitTier(24),390),TextAnchor.MiddleCenter,false);PixelUi.Bar(new Rect(383,200,386,14),Mathf.Clamp01(route.RegionGauge),"fill_region");}
                if(route.GardenHint!="")
                {var tier=Shrink(route.GardenHint,TextTier.Body,692,132);float needed=Height(route.GardenHint,tier,692);float height=Mathf.Min(150,needed+18);GardenHintFits=needed<=height-18+.5f;LastGardenHintBounds=new Rect(216,581-height,720,height);Toast(LastGardenHintBounds);OnPaper(new Rect(230,LastGardenHintBounds.y+9,692,height-18),route.GardenHint,tier);}
                else if(route.WaterInfo!=""&&route.NearbyPassage=="")
                {float needed=Height(route.WaterInfo,TextTier.Small,396);float height=Mathf.Min(110,needed+16);WaterInfoFits=needed<=height-16+.5f;LastWaterInfoBounds=new Rect(712,581-height,420,height);Toast(LastWaterInfoBounds);OnPaper(new Rect(724,LastWaterInfoBounds.y+8,396,height-16),route.WaterInfo,TextTier.Small);}
                if(route.Working||route.CoastWorking){Card(new Rect(430,474,292,38));PixelUi.Bar(new Rect(441,485,270,16),route.Working?route.WorkFraction:(float)route.CoastWorkProgress,"fill_work");}
                if(route.World.CrosshairVisible)
                {var p=route.Camera.WorldToScreenPoint(FoundationCoordinates.ToUnity(route.World.Aim.Position));float x=p.x*1152/Screen.width,y=(Screen.height-p.y)*648/Screen.height;PixelUi.Sprite("crosshair",new Vector2(x,y));}
            }
            if(route.Modal==""&&!game.DialogueOpen)DrawCombat();
            if(game.DialogueOpen){DrawDialogue();return;}
            if(route.Modal=="")return;
            if(route.Modal!="fishing")PixelUi.Dim();
            if(route.Modal=="settings")route.Settings?.Draw(route.ControllerActive);else if(route.Modal=="intro")route.Intro?.Draw();else if(route.Modal=="defeat")DrawDefeat();else if(route.Modal=="victory")DrawVictory();else if(route.Modal=="home_menu")route.HomeMenu?.Draw();else if(route.Modal=="house_editor")route.HouseEditor?.Draw();else if(route.Modal=="yard_editor")route.YardEditor?.Draw();else if(route.Modal=="garden_menu")route.GardenMenu?.Draw();else if(route.Modal=="world_map")route.WorldMap?.Draw();else if(route.Modal=="records")route.Records?.Draw();else if(route.Modal=="seed_book")route.SeedBook?.Draw();else if(route.Modal=="professions")route.ProfessionsPanel?.Draw();else if(route.Modal=="shop")route.ShopPanel?.Draw();else if(route.Modal=="fishing")route.FishingView?.Draw();else if(route.Modal=="progression")route.ProgressionPanel?.Draw();else if(route.Modal=="inventory")DrawInventory();else if(route.Modal=="quests")DrawQuests();else if(route.Modal=="pause")DrawPause();else if(route.Modal=="door")DrawDoor();else if(route.Modal=="boat"||route.Modal=="boat_sailing")DrawBoat();else DrawSign();
        }
        /// <summary>The controls line at the bottom, joined once per frame (bindings, language and combat can change between frames).</summary>
        private string Controls()
        {
            // Probes may switch language or combat and draw again within one frame (batch runs often stay on one frame), so those are part of the key.
            string locale=T("nl","en");bool combat=route.CombatSimulationEnabled;if(controlsFrame==Time.frameCount&&controlsLocale==locale&&controlsCombat==combat)return controlsText;controlsFrame=Time.frameCount;controlsLocale=locale;controlsCombat=combat;
            controlsText=combat?
                route.BindingLabel("attack")+T(" zwaard · "," sword · ")+route.BindingLabel("bow")+T(" boog · "," bow · ")+route.BindingLabel("technique")+T(" + aanval techniek · "," + attack technique · ")+route.BindingLabel("dodge")+T(" rollen · "," roll · ")+route.BindingLabel("interact")+T(" praten · "," talk · ")+route.BindingLabel("menu")+T(" tas · "," bag · ")+route.BindingLabel("sprint")+T(" rennen · "," run · ")+route.BindingLabel("pause")+T(" menu"," menu"):
                route.BindingLabel("interact")+T(" praten / verzamelen  ·  "," talk / gather  ·  ")+route.BindingLabel("menu")+T(" tas  ·  "," inventory  ·  ")+route.BindingLabel("quests")+T(" opdrachten  ·  "," quests  ·  ")+route.BindingLabel("pause")+T(" menu  ·  "," menu  ·  ")+route.BindingLabel("sprint")+T(" rennen  ·  F9 bediening"," run  ·  F9 controls");
            return controlsText;
        }
        private string LevelLine(int level,long current,long needed,bool atMax)
        {
            string locale=T("nl","en");if(level==levelAt&&current==levelCurrent&&needed==levelNeeded&&atMax==levelMax&&locale==levelLocale)return levelText;
            levelAt=level;levelCurrent=current;levelNeeded=needed;levelMax=atMax;levelLocale=locale;
            levelText="Lv "+level+"  ·  "+(atMax?T("Maximumlevel","Maximum level"):current+" / "+needed+" XP")+"  ·  ";return levelText;
        }
        private string CoinsLine(long coins){if(coins!=coinsAt){coinsAt=coins;coinsText=coins.ToString();}return coinsText;}
        /// <summary>The Lv/XP line on the status card, then the coin icon and the coin count.</summary>
        private void DrawLevel(float x,float y,string line,string coins)
        {
            var tier=TextTier.Small;var coin=PixelUi.LogicalSize("coin");var ui=PixelUi.UiPx;
            OnWood(new Rect(x,y,270,PixelText.LineHeight(tier)+ui.y),line,tier,TextAnchor.UpperLeft,false);
            float cx=x+LineWidth(line,tier);PixelUi.SpriteAt("coin",new Vector2(cx,y-ui.y));
            OnWood(new Rect(cx+coin.x+2*ui.x,y,Math.Max(0,x+270-(cx+coin.x+2*ui.x)),PixelText.LineHeight(tier)+ui.y),coins,tier,TextAnchor.UpperLeft,false,UiTones.GoldFocus);
        }
        /// <summary>The interaction prompt: a key cap with the binding, then the target on the wood card.</summary>
        private static void DrawPrompt(Rect card,string key,string label)
        {
            Card(card);var inner=PixelUi.Inset("hud_card",card);var ui=PixelUi.UiPx;
            // The cap sits on whole ui px (the inset is already snapped), so snapping cannot shave a row off its 13-px height.
            float keyW=Math.Max(12,Mathf.Ceil(LineWidth(key,TextTier.Small)/ui.x-.01f)+7)*ui.x,keyH=13*ui.y;var cap=new Rect(inner.x+2*ui.x,inner.y+Mathf.Max(0,Mathf.Floor((inner.height/ui.y-13)/2+.01f))*ui.y,keyW,keyH);
            PixelUi.Frame("key_cap",cap);OnPaper(new Rect(cap.x,cap.y,cap.width,cap.height-ui.y),key,TextTier.Small,TextAnchor.MiddleCenter,false);
            float tx=cap.xMax+5*ui.x;OnWood(new Rect(tx,inner.y,Math.Max(0,inner.xMax-tx),inner.height),label,ShrinkLine(label,TextTier.Body,Math.Max(0,inner.xMax-tx)),TextAnchor.MiddleLeft,false);
        }
        public Rect BossBounds {get;private set;}
        public Rect LastHeartsBounds {get;private set;} public int LastHeartCount {get;private set;} public int LastFullHearts {get;private set;}
        /// <summary>One style-2 heart per life (heart_full / heart_empty, 9x8 ui px at 1x); the row never gets wider than 270 logical.</summary>
        private void DrawHearts(float x,float y,int hp,int max)
        {
            max=Math.Max(1,max);var heart=PixelUi.LogicalSize("heart_full");float width=heart.x>0?heart.x:9*PixelUi.UiPx.x,height=heart.y>0?heart.y:8*PixelUi.UiPx.y;
            float step=max>1?Mathf.Min(width+PixelUi.UiPx.x,(270f-width)/(max-1)):0;
            LastHeartsBounds=new Rect(x,y,step*(max-1)+width,height);LastHeartCount=max;LastFullHearts=Mathf.Clamp(hp,0,max);
            for(int i=0;i<max;i++)PixelUi.SpriteAt(i<hp?"heart_full":"heart_empty",new Vector2(x+i*step,y));
        }
        public Rect LastAchievementBounds {get;private set;} public Rect LastClockBounds {get;private set;} public Rect LastArenaBounds {get;private set;} public Rect LastRegionBounds {get;private set;} public Rect LastGardenHintBounds {get;private set;} public Rect LastWaterInfoBounds {get;private set;} public bool GardenHintFits {get;private set;}=true;public bool WaterInfoFits {get;private set;}=true;
        private void DrawCombat()
        {
            BossBounds=Rect.zero;var combat=route.Combat;if(!route.CombatSimulationEnabled||combat==null)return;
            var boss=route.ActiveBoss;
            if(boss!=null){BossBounds=new Rect(370,166,412,62);Card(BossBounds);string name=route.Translate(boss.Text("name",boss.Kind));OnWood(new Rect(384,171,384,26),name,ShrinkLine(name,TextTier.Body,384),TextAnchor.MiddleLeft,false);PixelUi.Bar(new Rect(384,200,384,16),Mathf.Clamp01((float)boss.Hp/boss.MaxHp),"fill_boss_hp");}
            string phase=combat.Player.Phase;
            float techniqueY=Math.Max(242,LastTrackerBounds.yMax+12),ammoY=phase!=""?Math.Max(322,techniqueY+80):Math.Max(322,LastTrackerBounds.yMax+12);
            if(phase!="")
            {
                LastTechniqueBounds=new Rect(18,techniqueY,298,68);Card(LastTechniqueBounds);string action=phase=="prepare"?T("Techniek voorbereiden","Preparing technique"):phase=="guard"?T("Bewaken","Guarding"):phase=="counter"?T("Nu terugslaan!","Counter now!"):T("Techniek","Technique");
                OnWood(new Rect(32,techniqueY+6,270,28),action,ShrinkLine(action,TextTier.Body,270),TextAnchor.MiddleLeft,false,phase=="counter"?UiTones.GoldFocus:UiTones.InkOnWood);
                float total=combat.Player.Profile.TryGet("windup",out var windup)?(float)windup.AsDouble():1;PixelUi.Bar(new Rect(32,techniqueY+40,270,16),phase=="prepare"?Mathf.Clamp01((float)combat.Player.Elapsed/total):1,"fill_technique");
            }
            if(route.Gameplay.State.Count("bow")>0)
            {
                LastAmmoBounds=new Rect(18,ammoY,186,39);Card(LastAmmoBounds);var inner=PixelUi.Inset("hud_card",LastAmmoBounds);var icon=PixelUi.LogicalSize("arrow_ammo");
                PixelUi.SpriteAt("arrow_ammo",new Vector2(inner.x+PixelUi.UiPx.x,inner.center.y-icon.y/2));float tx=inner.x+icon.x+3*PixelUi.UiPx.x;
                string ammo=route.BindingLabel("bow")+T("  Pijlen: ","  Arrows: ")+route.Gameplay.State.Count("arrow");OnWood(new Rect(tx,inner.y,Math.Max(0,inner.xMax-tx),inner.height),ammo,TextTier.Small,TextAnchor.MiddleLeft,false);
            }
        }
        private string DamageSource(string source){int i=source.IndexOf(" (",StringComparison.Ordinal);return i>=0?route.Translate(source.Substring(0,i))+" ("+route.Translate(source.Substring(i+2).TrimEnd(')'))+")":route.Translate(source);}
        /// <summary>A modal heading on parchment: Large where the line fits the room, else Body, shrunk further when it is too wide.</summary>
        private static void Heading(Rect r,string s,Color? ink=null)=>OnPaper(r,s,ShrinkLine(s,Title(r.height),r.width),TextAnchor.MiddleLeft,false,ink);
        private static void Body(Rect r,string s,Color? ink=null)=>OnPaper(r,s,Shrink(s,TextTier.Body,r.width,r.height),TextAnchor.UpperLeft,true,ink);
        private void DrawDefeat()
        {
            PixelUi.Frame("confirm",new Rect(296,184,560,292));Heading(new Rect(320,206,512,44),T("Verslagen","Defeated"),UiTones.Warn);Body(new Rect(320,252,512,52),T("Je laatste veilige voortgang is bewaard.","Your last safe progress is retained."));
            string source=route.Combat?.Player.LastDamageSource??"";Body(new Rect(320,306,512,52),T("Verslagen door: ","Defeated by: ")+DamageSource(source),UiTones.InkQuiet);
            if(Button(new Rect(334,386,484,48),route.BindingLabel("restart")+"  "+T("Opnieuw proberen","Try again"),true))route.RetryAfterDefeat();
        }
        private void DrawVictory()
        {
            if(route.Ending!=null&&route.Ending.IsOpen){route.Ending.Draw();return;}
            PixelUi.Frame("banner_gold",new Rect(266,174,620,300));Heading(new Rect(290,192,572,50),T("De Blauwe Kaart is gered!","The Blue Map is saved!"),UiTones.GoldOnParchment);Body(new Rect(290,250,572,108),T("De Slijmkoning is verslagen. Je avontuur en beloningen zijn opgeslagen in het dorp.","The Slime King is defeated. Your adventure and rewards are saved in the village."));
            if(Button(new Rect(304,392,544,46),T("Verder verkennen","Continue exploring"),true))route.CloseModal();
        }
        private void DrawDialogue()
        {
            LastDialogueLines=route.Gameplay.Dialogue?.Lines.Count??0;
            route.DialoguePanel?.Draw();
        }
        private void DrawInventory()
        {
            route.InventoryPanel?.Draw();LastInventoryRows=route.InventoryItems().Length;
            InventorySelectionVisible=route.InventoryPanel==null||route.InventoryPanel.SelectionVisible;
        }
        private void DrawQuests()
        {
            route.QuestPanel?.Draw();
        }
        private void DrawPause()
        {
            // The buttons stay clear of the gold rim so the focus arrow sits on parchment.
            PixelUi.Frame("confirm",new Rect(356,40,440,594));Heading(new Rect(384,62,384,32),T("Even rust","Take a break"));
            string[] choices={T("Verder spelen","Resume"),T("Avontuur opslaan","Save adventure"),T("Opslaan en opnieuw laden","Save and reload"),T("Bediening aanpassen","Edit controls"),T("Opslaan en naar profielen","Save and return to profiles")};
            for(int i=0;i<choices.Length;i++)if(Button(new Rect(400,96+i*46,368,40),choices[i],route.Selection==i))route.ActivatePause(i);
            // Language, volume and mute can be changed while playing; they are saved with the other preferences.
            for(int i=0;i<4;i++)if(Button(new Rect(400,96+(5+i)*46,368,40),route.SettingsLine(i),route.Selection==5+i))route.ActivatePause(5+i);
            if(Button(new Rect(400,96+9*46,368,40),T("Meer instellingen…","More settings…"),route.Selection==9))route.ActivatePause(9);
            Body(new Rect(384,558,384,52),route.SaveStatus,UiTones.InkQuiet);
        }
        private void DrawDoor()
        {
            PixelUi.Frame("confirm",new Rect(310,192,532,268));Heading(new Rect(334,214,484,46),T("Rafs havenwerkplaats","Raf’s harbor workshop"));
            Body(new Rect(334,264,484,52),T("De werkplaats binnengaan?","Enter the workshop?"));
            if(Button(new Rect(348,327,470,42),T("Binnengaan","Enter"),true))route.ConfirmLinkedDoor();
            if(Button(new Rect(624,399,194,34),T("Annuleren","Cancel")))route.CloseModal();
        }
        private void DrawBoat()
        {
            PixelUi.Frame("confirm",new Rect(260,150,632,390));Heading(new Rect(284,172,584,40),T("Overtocht","Crossing"));
            Body(new Rect(284,214,584,52),T("Deze overtocht is gratis. Je kunt altijd terugvaren.","This crossing is free. You can always sail back."),UiTones.InkQuiet);
            if(route.Modal=="boat")
            {var choices=route.VoyageRoutes;for(int i=0;i<choices.Count;i++)if(Button(new Rect(300,270+i*48,568,40),route.DestinationName(choices[i].Require("to").AsString()),route.Selection==i))route.ConfirmVoyage(i);}
            else {Heading(new Rect(284,270,584,46),T("Onderweg…","Sailing…"));PixelUi.Bar(new Rect(284,320,584,16),(float)route.VoyageProgress,"fill_voyage");if(Button(new Rect(300,354,568,40),T("Meteen aankomen","Arrive now")))route.ArriveVoyage();}
            if(Button(new Rect(674,484,194,34),T("Annuleren","Cancel")))route.CloseModal();
        }
        private void DrawSign()
        {
            PixelUi.Frame("sign",new Rect(230,180,692,330));Heading(new Rect(254,192,644,46),route.Translate(SignSpeaker));
            Body(new Rect(254,240,644,204),string.Join("\n",SignLines));
            if(Button(new Rect(715,456,183,34),T("Sluiten","Close")))route.CloseModal();
        }
    }
}
