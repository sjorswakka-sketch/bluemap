using System;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Residents
{
 /// <summary>Native view of Mila's existing three-step kitchen. Only the source model can consume ingredients.</summary>
 public sealed class ResidentsKitchenView
 {
  readonly Phase6Catalog catalog;readonly ResidentSocialModel model;readonly Func<string,string,string> bilingual;readonly Func<string,string> binding;
  InputFrame lastHandled,openingFrame;bool controller,wasActive,wasWorking;int selected,pressed=-1,openedFrame=-1;double repeatWait,stickWait,clock;long context,pressedContext=-1;
  public static readonly Rect PanelRect=new Rect(196,58,760,532),DetailsRect=new Rect(220,294,712,100),ProgressRect=new Rect(220,404,712,16);
  public static readonly Rect[] ControlRects={new Rect(220,238,350,44),new Rect(582,238,350,44),new Rect(220,434,712,48),new Rect(220,494,712,48)};
  public bool IsOpen=>model.Kitchen?.Active??false;public bool ControllerActive=>controller;public int SelectedControl=>selected;public Rect RenderedSelectedBounds{get;private set;}=Rect.zero;
  /// <summary>The window frame of the last repaint in screen px (edges on the ui-px grid) and the labels that had to drop to the small tier.</summary>
  public Rect RenderedPanelScreen{get;private set;}=Rect.zero;public int SmallLabels{get;private set;}
  public bool LayoutFits=>StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,DetailsRect)&&StoryUi.Contains(PanelRect,ProgressRect)&&ControlRects.All(r=>StoryUi.Contains(PanelRect,r));
  public bool SelectionVisible=>!IsOpen||selected>=0&&selected<ControlRects.Length&&StoryUi.Contains(PanelRect,ControlRects[selected]);
  public double PreparationProgress=>model.Kitchen==null?0:model.Kitchen.Stage+(model.Kitchen.Working?Math.Min(model.Kitchen.Elapsed/.9,1):0);
  public ResidentsKitchenView(Phase6Catalog sourceCatalog,ResidentSocialModel sourceModel,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;model=sourceModel??throw new ArgumentNullException(nameof(sourceModel));bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);model.KitchenChanged+=SynchronizeFocus;}
  string T(string nl,string en)=>bilingual(nl,en);string Tr(string source)=>model.Tr(source);
  bool Enabled(int at){var k=model.Kitchen;if(k==null||!k.Active)return false;if(at==3)return true;if(at<2)return !k.Working;return !k.Working&&k.Dish!=""&&model.CookReason(k.Dish)=="";}
  void SynchronizeFocus()
  {
   bool active=IsOpen,working=model.Kitchen?.Working??false;if(active&&!wasActive){selected=0;openedFrame=Time.frameCount;context++;pressed=-1;}else if(active&&working){selected=3;context++;pressed=-1;}else if(active&&wasWorking){selected=Enabled(2)?2:3;context++;pressed=-1;}wasActive=active;wasWorking=working;
  }
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;openedFrame=Time.frameCount;selected=0;context++;pressed=-1;SynchronizeFocus();}
  public void SetControllerActive(bool active){controller=active;if(active)pressed=-1;}
  public void Tick(double delta){if(!double.IsFinite(delta)||delta<0)return;repeatWait=Math.Max(0,repeatWait-delta);stickWait=Math.Max(0,stickWait-delta);if(IsOpen)clock+=delta;SynchronizeFocus();}
  public void MoveSelection(int amount){if(!IsOpen||amount==0)return;for(int i=0;i<4;i++){selected=(selected+Math.Sign(amount)+4)%4;if(Enabled(selected))break;}}
  public bool ActivateSelected()
  {
   if(!Enabled(selected))return false;pressed=-1;context++;if(selected==0||selected==1){model.SelectDish(selected==0?"ls_chowder":"ls_broth");if(Enabled(2))selected=2;return true;}if(selected==2){bool result=model.Prepare();if(result)selected=3;return result;}model.CloseKitchen();return true;
  }
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){model.CloseKitchen();return;}
   int move=frame.Pressed("ui_down")||frame.Pressed("ui_right")?1:frame.Pressed("ui_up")||frame.Pressed("ui_left")?-1:0;if(frame.Pressed("ui_next_tab"))move=1;if(frame.Pressed("ui_prev_tab"))move=-1;if(controller&&Math.Abs(frame.UiScroll.y)>.45&&stickWait<=0){move=Math.Sign(frame.UiScroll.y);stickWait=.13;}if(move==0&&repeatWait<=0){if(frame.Held("ui_down"))move=1;else if(frame.Held("ui_up"))move=-1;}if(move!=0){MoveSelection(move);repeatWait=.16;}if(frame.Pressed("ui_accept")||frame.Pressed("interact"))ActivateSelected();
  }
  string Detail()
  {
   var k=model.Kitchen;if(k.Result!="")return k.Result;if(k.Dish=="")return Tr("Stoof geeft meer hartjes; bouillon meer uithoudingsvermogen. De eerste mand is goed voor twee porties. Eén voor de dorpstafel, één voor onderweg.");string ingredients=String.Join(", ",model.Inputs(k.Dish).Entries.Select(row=>Tr(model.Story.Inventory.ItemInfo(row.Key.AsString()).Require("name").AsString())+" ×"+row.Value.AsInt64()));string reason=model.CookReason(k.Dish);return Tr(model.Story.Inventory.ItemDescription(k.Dish))+"\n"+ingredients+(reason==""?"":"\n"+reason);
  }
  /// <summary>The library id of the style-2 stove (two frames, animated: the flame flickers), the same drawing as Mila's stove in the village.</summary>
  public const string StoveArt="supper:stove";
  /// <summary>The style-2 picture shown if the stove sheet were missing: the kitchen counter of the rooms (its middle piece). Never the original ls_stove.</summary>
  public const string StoveStandIn="objects:indoorcounter";
  /// <summary>The world-size style-2 supper items (fish basket, chowder bowl, broth bowl), shown if the dish icon were missing.</summary>
  public const string DishStandIn="supper:items";
  /// <summary>Which pictures the last repaint used: "style2" (the stove or dish itself), "standin" (the nearest style-2 picture) or "" (none).</summary>
  public string StoveLook{get;private set;}="";public string DishLook{get;private set;}="";
  /// <summary>Draws one library frame at whole ui px per drawn px, whatever density its sheet is stored at (64 per tile = 2, 32 per tile = 1).</summary>
  static void Picture(Sprite frame,Rect rect){PixelIcons.DrawPicture(frame,rect,Mathf.Max(1,Mathf.RoundToInt(frame.pixelsPerUnit/32f)));}
  /// <summary>The stove, the dish and the cutting board, centred in the band between the subtitle and the dish buttons.</summary>
  void PreparationArt(float top)
  {
   float dy=Math.Max(0,(top+ControlRects[0].y)/2-188);Rect At(float x,float y,float w,float h)=>new Rect(x,y+dy,w,h);
   bool paint=Event.current!=null&&Event.current.type==EventType.Repaint;
   var art=PixelArtLibrary.Shared;
   if(art.TryFrames(StoveArt,out var fire)&&fire.Count>0){if(paint)Picture(fire[(int)(clock*3)%fire.Count],At(546,158,60,60));StoveLook="style2";}
   else if(art.TryFrames(StoveStandIn,out var counter)&&counter.Count>0){if(paint)Picture(counter[Math.Min(1,counter.Count-1)],At(546,158,60,60));StoveLook="standin";}
   else StoveLook="";
   // The dish (basket of chowder or broth) is the style-2 item icon; the world-size supper bowl stands in only if the icon were missing.
   int dish=model.Kitchen.Dish=="ls_broth"?2:1;
   if(PixelIcons.Sprite("ls_items",dish)!=null){if(paint)PixelIcons.Draw("ls_items",dish,At(664,178,40,40));DishLook="style2";}
   else if(art.TryFrames(DishStandIn,out var bowls)&&bowls.Count>dish){if(paint)Picture(bowls[dish],At(664,178,40,40));DishLook="standin";}
   else DishLook="";
   PixelUi.Fill(At(414,196,56,16),UiTones.Tone("wood",3));for(int i=0;i<3;i++)PixelUi.Fill(At(420+i*14,197,8,8),UiTones.Tone("leaf",3));
   if(model.Kitchen.Working){if(model.Kitchen.Stage==0)PixelUi.Fill(At(424,181-(float)Math.Abs(Math.Sin(clock*12))*14,20,5),UiTones.Tone("metal",4));else if(model.Kitchen.Stage==1)PixelUi.Fill(At(573+(float)Math.Sin(clock*7)*8,164,4,23),UiTones.Tone("wood",4));}
  }
  public void Draw()
  {
   if(!IsOpen)return;var e=Event.current;if(controller&&(e.isMouse||e.type==EventType.ScrollWheel)){e.Use();return;}if(!controller&&(e.type==EventType.MouseDown||e.type==EventType.MouseUp))
   {int hit=Array.FindIndex(ControlRects,r=>r.Contains(e.mousePosition));if(e.type==EventType.MouseDown){pressed=-1;if(e.button==1){model.CloseKitchen();e.Use();return;}if(e.button==0&&hit>=0&&Enabled(hit)&&openedFrame!=Time.frameCount){pressed=selected=hit;pressedContext=context;}}else{bool activate=e.button==0&&hit>=0&&hit==pressed&&pressedContext==context;pressed=-1;if(activate){selected=hit;ActivateSelected();}}e.Use();if(!IsOpen)return;}
   PixelUi.Dim();PixelUi.Frame("window",PanelRect);if(e.type==EventType.Repaint)RenderedPanelScreen=PixelUi.LastFrameScreen;var content=PixelUi.Inset("window",PanelRect);
   float large=PixelText.LineHeight(TextTier.Large),body=PixelText.LineHeight(TextTier.Body),small=PixelText.LineHeight(TextTier.Small);
   PixelText.Draw(new Rect(DetailsRect.x,content.y,DetailsRect.width,large),Tr("Koken met Mila"),TextTier.Large,UiTones.Ink,null,TextAnchor.UpperLeft,false);
   PixelText.Draw(new Rect(DetailsRect.x,content.y+large,DetailsRect.width,body),Tr("Kies je gerecht. Snijden → roeren → opscheppen."),TextTier.Body,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
   PreparationArt(content.y+large+body);RenderedSelectedBounds=ControlRects[selected];
   string[] labels={Tr(model.Story.Inventory.ItemInfo("ls_chowder").Require("name").AsString()),Tr(model.Story.Inventory.ItemInfo("ls_broth").Require("name").AsString()),model.Kitchen.Dish==""?Tr("Kies eerst een gerecht"):Tr(new[]{"Snijden","Roeren","Opscheppen"}[Math.Min(2,model.Kitchen.Stage)]),Tr("Sluiten — ongebruikte ingrediënten blijven in je tas")};
   int shrunk=0;for(int i=0;i<4;i++){var face=PixelUi.Inset("button_normal",ControlRects[i]);var tier=TextTier.Body;while(tier>TextTier.Small&&(PixelText.Measure(labels[i],tier).x>face.width||PixelText.LineHeight(tier)>face.height+.1f))tier--;if(tier==TextTier.Small)shrunk++;PixelUi.ButtonFace(ControlRects[i],labels[i],selected==i,Enabled(i),tier);}
   if(e.type==EventType.Repaint)SmallLabels=shrunk;
   string detail=Detail();var detailTier=TextTier.Body;while(detailTier>TextTier.Small&&PixelText.Measure(detail,detailTier,DetailsRect.width).y>DetailsRect.height)detailTier--;PixelText.Draw(DetailsRect,detail,detailTier,UiTones.Ink);
   PixelUi.Bar(ProgressRect,(float)(PreparationProgress/3),"fill_kitchen");
   PixelText.Draw(new Rect(DetailsRect.x,content.yMax-small,DetailsRect.width,small),binding("ui_accept")+T(" kiezen / bereiden · "," choose / prepare · ")+binding("ui_cancel")+T(" sluiten"," close"),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperLeft,false);
  }
 }
}
