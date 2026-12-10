using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BlueMapMigration.Completion;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using UnityEngine;
namespace BlueMapMigration.Story
{
 /// <summary>
 /// Source60-codepoint/s dialogue window. Input reveals before advancing; model callbacks commit actions.
 /// Drawn in style 2: the dialogue frame with the speaker on a name tab, body text and choices always in the Body tier of the
 /// bitmap font, choices as paper buttons with the gold focus arrow, wooden scroll rails. The layout is in whole ui px and whole lines.
 /// </summary>
 public sealed class StoryDialoguePanel
 {
  const float PanelX=60,PanelWidth=1032,PanelBottom=622,MinPanelHeight=196,MaxChoicesHeight=284,ChoiceGap=10;
  readonly Func<string,string> translate,format,binding;readonly Func<string,string,string> bilingual;
  StoryDialogueView view;object token;string nodeId="",fullText="",speaker="";IReadOnlyList<string> choices=Array.Empty<string>();int lineIndex=-1,selected,consumedPointerFrame=-1,openedPointerFrame=-1,guiPointerFrame=-1;double shown,repeatWait,stickWait;bool controller,ready;InputFrame lastHandled,openingFrame;float textScroll,choiceScroll,fullTextHeight,bodyWrap,choiceWrap,rowGap=4,arrowRoom;float[] rowHeights=Array.Empty<float>();IReadOnlyList<string> bodyLines=Array.Empty<string>();IReadOnlyList<string>[] rowLines=Array.Empty<IReadOnlyList<string>>();
  long choiceContext,pressedChoiceContext=-1;int pressedChoice=-1;
  public event Action AdvanceRequested,CloseRequested;public event Action<int> ChoiceRequested;
  public bool IsOpen=>view!=null;public bool IsRevealed=>VisibleCharacters>=StoryUi.RuneCount(fullText);public int VisibleCharacters=>(int)Math.Min(StoryUi.RuneCount(fullText),Math.Floor(shown));public string DisplayedText=>StoryUi.Prefix(fullText,VisibleCharacters);public string FullText=>fullText;public string Speaker=>speaker;public int SelectedChoice{get=>selected;set{selected=Mathf.Clamp(value,0,Math.Max(0,choices.Count-1));EnsureChoiceVisible();}}public IReadOnlyList<string> Choices=>choices;
  public bool ControllerActive=>controller;public float TextScroll=>textScroll;public float ChoiceScroll=>choiceScroll;public float MaxTextScroll=>Math.Max(0,fullTextHeight-TextViewportRect.height);public float MaxChoiceScroll=>Math.Max(0,rowHeights.Sum()-ChoiceViewportRect.height);public Rect PanelRect{get;private set;}=new Rect(60,420,1032,202);public Rect TextViewportRect{get;private set;}=new Rect(84,472,984,92);public Rect ChoiceViewportRect{get;private set;}=Rect.zero;public Rect RenderedSelectedBounds{get;private set;}=Rect.zero;public Rect ContinueRect{get;private set;}=Rect.zero;
  /// <summary>The speaker's name tab on the top edge of the frame (zero without a speaker).</summary>
  public Rect NameTabRect{get;private set;}=Rect.zero;
  /// <summary>Bitmap-font fit of the last layout: every wrapped body and choice line is within its wrap width, each choice row holds all its lines inside the button inset and fits the choice viewport, and the viewport shows at least one whole body line.</summary>
  public bool TextFits{get;private set;}=true;
  /// <summary>Wrapped body lines of the full text (Body tier) in the last layout.</summary>
  public int BodyLineCount=>bodyLines.Count;
  public bool SelectionVisible=>!ready||choices.Count==0||StoryUi.Contains(ChoiceViewportRect,SelectedChoiceRect);public Rect SelectedChoiceRect{get{if(!ready||rowHeights.Length!=choices.Count||choices.Count==0)return Rect.zero;float y=ChoiceViewportRect.y-choiceScroll;for(int i=0;i<selected;i++)y+=rowHeights[i];return Row(ChoiceViewportRect.x,y,selected);}}public bool LayoutFits=>!IsOpen||StoryUi.Contains(new Rect(0,0,1152,648),PanelRect)&&StoryUi.Contains(PanelRect,TextViewportRect)&&(!ready||StoryUi.Contains(PanelRect,ChoiceViewportRect));
  public StoryDialoguePanel(Phase6Catalog sourceCatalog,Func<string,string> sourceTranslator,Func<string,string,string> textTranslator,Func<string,string> sourceFormatter,Func<string,string> bindingLabel)
  {translate=sourceTranslator??(s=>s);bilingual=textTranslator??((nl,en)=>nl);format=sourceFormatter??(s=>s);binding=bindingLabel??(s=>s);}
  string T(string nl,string en)=>bilingual(nl,en);string Text(string value)=>format(view.FromData?translate(value??""):value??"");
  static float Line=>PixelText.LineHeight(TextTier.Body);static float ScrollStep=>2*Line;
  public void SetView(StoryDialogueView next)
  {
   if(next==null){view=null;token=null;nodeId="";lastHandled=null;openingFrame=null;pressedChoice=-1;choiceContext++;return;}
   bool newNode=view==null||(next.Token!=null||token!=null?!ReferenceEquals(token,next.Token):nodeId!=next.Id);bool newLine=newNode||lineIndex!=next.LineIndex;bool newChoices=newNode||!ready&&next.ChoicesReady;
   bool wasReady=ready;var oldChoices=choices;view=next;token=next.Token;nodeId=next.Id??"";lineIndex=next.LineIndex;ready=next.ChoicesReady;speaker=next.FromData?translate(next.Speaker??""):next.Speaker??"";fullText=next.Lines.Count==0?"":Text(next.Lines[Mathf.Clamp(lineIndex,0,next.Lines.Count-1)]);choices=next.Choices.Select(Text).ToArray();
   if(newLine||wasReady!=ready||!oldChoices.SequenceEqual(choices)){choiceContext++;pressedChoice=-1;}if(newLine){shown=0;textScroll=0;openedPointerFrame=Time.frameCount;}if(newChoices){selected=0;choiceScroll=0;openedPointerFrame=Time.frameCount;}if(ready)shown=StoryUi.RuneCount(fullText);selected=Mathf.Clamp(selected,0,Math.Max(0,choices.Count-1));Layout();
  }
  public void NotifyOpened(InputFrame frame){openingFrame=frame;openedPointerFrame=Time.frameCount;}
  public void SetControllerActive(bool active){controller=active;if(active)pressedChoice=-1;}
  public void Tick(double delta){if(!IsOpen||!double.IsFinite(delta)||delta<0)return;shown=Math.Min(StoryUi.RuneCount(fullText),shown+delta*60);repeatWait=Math.Max(0,repeatWait-delta);stickWait=Math.Max(0,stickWait-delta);}
  public void Reveal(){shown=StoryUi.RuneCount(fullText);}
  public void Advance(){if(!IsOpen||ready)return;if(!IsRevealed){Reveal();return;}AdvanceRequested?.Invoke();}
  public void MoveChoice(int amount){if(!ready||choices.Count==0)return;SelectedChoice=((selected+amount)%choices.Count+choices.Count)%choices.Count;}
  public void ScrollText(float delta){textScroll=Mathf.Clamp(textScroll+delta,0,MaxTextScroll);}
  public void HandleInput(InputFrame frame,double delta)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;SetControllerActive(frame.ControllerActive);if(ReferenceEquals(openingFrame,frame))return;
   if(frame.Pressed("ui_cancel")||frame.Pressed("pause")){CloseRequested?.Invoke();return;}
   bool accept=frame.Pressed("ui_accept")||frame.Pressed("interact");int vertical=frame.Pressed("ui_down")?1:frame.Pressed("ui_up")?-1:0;
   if(controller&&Math.Abs(frame.UiScroll.y)>.45&&stickWait<=0){if(ready)vertical=Math.Sign(frame.UiScroll.y);else ScrollText(Math.Sign(frame.UiScroll.y)*ScrollStep);stickWait=.13;}
   if(!controller&&frame.UiScroll.y!=0){Vector2 point=StoryUi.Pointer(frame.MousePosition);if(ready&&ChoiceViewportRect.Contains(point))MoveChoice(frame.UiScroll.y<0?1:-1);else if(TextViewportRect.Contains(point))ScrollText(frame.UiScroll.y<0?ScrollStep:-ScrollStep);}
   if(ready){if(vertical==0&&repeatWait<=0){if(frame.Held("ui_down"))vertical=1;else if(frame.Held("ui_up"))vertical=-1;}if(vertical!=0){MoveChoice(vertical);repeatWait=.16;}if(frame.Pressed("ui_next_tab"))MoveChoice(1);if(frame.Pressed("ui_prev_tab"))MoveChoice(-1);if(accept&&choices.Count>0){consumedPointerFrame=Time.frameCount;ChoiceRequested?.Invoke(selected);}}
   else if(accept||frame.Pressed("attack")){if(!accept&&!controller&&guiPointerFrame==Time.frameCount)return;consumedPointerFrame=Time.frameCount;Advance();}
  }
  string ContinueLabel=>IsRevealed?T("Verder  ▾","Continue  ▾"):T("Alles tonen","Show all");
  /// <summary>
  /// Whole-ui-px, whole-line layout: a name-tab strip (10 ui px) over the frame, the body from 22 ui px down in Body lines (2 to 5 with
  /// choices, 2 to 12 without), the choice rows (text lines + 7 ui px: the 6-ui-px button inset plus 1 for inward snapping, + gap) and a 27-ui-px footer for the hint and Continue.
  /// Text is wrapped 2 ui px narrower than its viewport so inward snapping never clips a glyph; a 9-ui-px strip left of the choices
  /// keeps the focus arrow inside the choice viewport.
  /// </summary>
  void Layout()
  {
   var ui=PixelUi.UiPx;float ux=ui.x,uy=ui.y,line=Line,contentX=PanelX+12*ux,contentWidth=PanelWidth-24*ux-(3+7*ux);
   bodyWrap=contentWidth-2*ux;bodyLines=fullText==""?Array.Empty<string>():PixelText.Wrap(fullText,TextTier.Body,bodyWrap);fullTextHeight=bodyLines.Count*line;
   float body=fullText==""?0:Mathf.Clamp(bodyLines.Count,2,ready?5:12)*line;
   rowGap=2*uy;arrowRoom=9*ux;choiceWrap=contentWidth-arrowRoom-12*ux;rowLines=choices.Select(c=>PixelText.Wrap(c,TextTier.Body,choiceWrap)).ToArray();rowHeights=rowLines.Select(l=>Math.Max(1,l.Count)*line+7*uy+rowGap).ToArray();
   float single=line+7*uy+rowGap,cap=Math.Max(single,Mathf.Floor(MaxChoicesHeight/single)*single),choicesHeight=ready?Math.Min(cap,rowHeights.Sum()):0;
   float header=22*uy,footer=27*uy,height=Math.Max(MinPanelHeight,header+body+(ready?choicesHeight+ChoiceGap:0)+footer);
   PanelRect=new Rect(PanelX,PanelBottom-height,PanelWidth,height);TextViewportRect=new Rect(contentX,PanelRect.y+header,contentWidth,body);ChoiceViewportRect=ready?new Rect(contentX,TextViewportRect.yMax+ChoiceGap,contentWidth,choicesHeight):Rect.zero;
   float buttonWidth=Math.Max(PixelText.Measure(T("Verder  ▾","Continue  ▾"),TextTier.Small).x,PixelText.Measure(T("Alles tonen","Show all"),TextTier.Small).x)+14*ux;ContinueRect=new Rect(PanelRect.xMax-12*ux-buttonWidth,PanelRect.yMax-24*uy,buttonWidth,14*uy);
   NameTabRect=speaker==""?Rect.zero:new Rect(PanelX+10*ux,PanelRect.y,Math.Min(PixelText.Measure(speaker,TextTier.Body).x+14*ux,PanelWidth-24*ux),18*uy);
   bool fits=(fullText==""||TextViewportRect.height>=line-.01f)&&bodyLines.All(l=>PixelText.Advance(l,TextTier.Body)<=bodyWrap+.01f);
   for(int i=0;i<rowLines.Length;i++)fits&=rowLines[i].All(l=>PixelText.Advance(l,TextTier.Body)<=choiceWrap+.01f)&&rowHeights[i]-rowGap>=Math.Max(1,rowLines[i].Count)*line+7*uy-.01f&&(!ready||rowHeights[i]<=ChoiceViewportRect.height+.01f);
   TextFits=fits;textScroll=Mathf.Clamp(textScroll,0,MaxTextScroll);EnsureChoiceVisible();
  }
  Rect Row(float x,float y,int i)=>new Rect(x+arrowRoom,y,ChoiceViewportRect.width-arrowRoom,rowHeights[i]-rowGap);
  void EnsureChoiceVisible(){if(!ready||choices.Count==0||rowHeights.Length!=choices.Count)return;float top=0;for(int i=0;i<selected;i++)top+=rowHeights[i];float bottom=top+rowHeights[selected];if(top<choiceScroll)choiceScroll=top;if(bottom>choiceScroll+ChoiceViewportRect.height)choiceScroll=bottom-ChoiceViewportRect.height;choiceScroll=Mathf.Clamp(choiceScroll,0,MaxChoiceScroll);}
  int ChoiceAt(Vector2 point)
  {if(!ready||!ChoiceViewportRect.Contains(point))return -1;float y=ChoiceViewportRect.y-choiceScroll;for(int i=0;i<choices.Count;i++){if(Row(ChoiceViewportRect.x,y,i).Contains(point))return i;y+=rowHeights[i];}return -1;}
  bool HandlePointer(Event e)
  {
   if(e.type!=EventType.MouseDown&&e.type!=EventType.MouseUp)return false;if(controller){e.Use();return true;}Vector2 point=e.mousePosition;bool inside=PanelRect.Contains(point);
   if(e.type==EventType.MouseDown)
   {
    pressedChoice=-1;if(inside&&openedPointerFrame!=Time.frameCount)
    {if(e.button==1)CloseRequested?.Invoke();else if(e.button==0){if(ready){int hit=ChoiceAt(point);if(hit>=0){pressedChoice=selected=hit;pressedChoiceContext=choiceContext;}}else if(consumedPointerFrame!=Time.frameCount){guiPointerFrame=consumedPointerFrame=Time.frameCount;Advance();}}}
   }
   else
   {int hit=ChoiceAt(point);bool confirm=e.button==0&&hit>=0&&hit==pressedChoice&&pressedChoiceContext==choiceContext;pressedChoice=-1;if(confirm){consumedPointerFrame=Time.frameCount;ChoiceRequested?.Invoke(hit);}}
   if(inside)e.Use();return true;
  }
  /// <summary>The revealed part of the body on the lines of the full text, so words never jump to the next line while they type out.</summary>
  string VisibleBody()
  {
   int cut=DisplayedText.Length;if(cut>=fullText.Length)return string.Join("\n",bodyLines);
   var sb=new StringBuilder();int p=0;
   for(int i=0;i<bodyLines.Count&&p<cut;i++)
   {
    string l=bodyLines[i];if(p+l.Length>fullText.Length||string.CompareOrdinal(fullText,p,l,0,l.Length)!=0)return string.Join("\n",PixelText.Wrap(DisplayedText,TextTier.Body,bodyWrap));
    if(i>0)sb.Append('\n');sb.Append(l,0,Mathf.Clamp(cut-p,0,l.Length));p+=l.Length;if(p<fullText.Length&&(fullText[p]==' '||fullText[p]=='\n'))p++;
   }
   return sb.ToString();
  }
  public void Draw()
  {
   if(!IsOpen)return;Layout();var e=Event.current;if(HandlePointer(e))return;RenderedSelectedBounds=Rect.zero;if(controller&&(e.isMouse||e.type==EventType.ScrollWheel))e.Use();
   var ui=PixelUi.UiPx;
   PixelUi.Frame("dialogue",new Rect(PanelRect.x,PanelRect.y+10*ui.y,PanelRect.width,PanelRect.height-10*ui.y));
   if(speaker!=""){PixelUi.Frame("name_tab",NameTabRect);PixelText.Draw(PixelUi.Inset("name_tab",NameTabRect),speaker,TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);}
   // The clip starts on the grid line where the first glyph row lands (the text snaps its top up), so the last whole line keeps its descenders.
   var bodyTop=PixelUi.Snap(TextViewportRect).y;GUI.BeginGroup(new Rect(TextViewportRect.x,bodyTop,TextViewportRect.width,TextViewportRect.height));PixelText.Draw(new Rect(0,-textScroll,TextViewportRect.width,Math.Max(fullTextHeight,TextViewportRect.height)),VisibleBody(),TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);GUI.EndGroup();StoryUi.Rail(TextViewportRect,textScroll,fullTextHeight);
   var hint=new Rect(TextViewportRect.x,ContinueRect.y,(ready?PanelRect.xMax-12*ui.x:ContinueRect.x-10*ui.x)-TextViewportRect.x,ContinueRect.height);
   if(ready)
   {
    GUI.BeginGroup(ChoiceViewportRect);float y=-choiceScroll;
    for(int i=0;i<choices.Count;i++)
    {
     var r=Row(0,y,i);y+=rowHeights[i];if(i==selected)RenderedSelectedBounds=new Rect(r.x+ChoiceViewportRect.x,r.y+ChoiceViewportRect.y,r.width,r.height);if(r.yMax<0||r.y>ChoiceViewportRect.height)continue;
     PixelUi.ButtonFace(r,"",i==selected);PixelText.Draw(PixelUi.Inset("button_normal",r),string.Join("\n",rowLines[i]),TextTier.Body,UiTones.Ink,null,TextAnchor.MiddleLeft,false);
    }
    GUI.EndGroup();StoryUi.Rail(ChoiceViewportRect,choiceScroll,rowHeights.Sum());
    PixelText.Draw(hint,T("↑ ↓ kiezen · ","↑ ↓ choose · ")+binding("ui_accept")+T(" bevestigen · "," confirm · ")+binding("ui_cancel")+T(" sluiten"," close"),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.MiddleLeft,false);
   }
   else
   {
    PixelText.Draw(hint,(Math.Max(0,lineIndex)+1)+" / "+Math.Max(1,view.Lines.Count)+" · "+binding("ui_accept")+T(" / klik verder · "," / click continue · ")+binding("ui_cancel")+T(" sluiten"," close"),TextTier.Small,UiTones.InkQuiet,null,TextAnchor.MiddleLeft,false);
    PixelUi.ButtonFace(ContinueRect,ContinueLabel,controller,true,TextTier.Small);
   }
  }
 }
}
