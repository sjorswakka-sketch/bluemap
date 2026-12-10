using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Story;
using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>The ending: the king falls, the village speaks, your adventure in numbers, the credits and a thank you.</summary>
 public sealed class EndingPanel
 {
  public sealed class Page{public string Type,Speaker;public string[] Lines;}
  /// <summary>The credits of scripts/data/credits.gd: style and text, in order.</summary>
  public static readonly (string style,string text)[] Credits={
   ("title","Bluemap Quest"),("",""),("heading","Een spel voor de WTP-community"),("",""),("heading","Bedacht door"),("text","de eigenaar van WTP"),("",""),
   ("heading","Gebouwd met"),("text","Claude (Anthropic)"),("",""),("heading","Verhaal en personages"),("text","Oudste Bram, Greta, Tobias, Mila, Pim,"),
   ("text","Wachter Hein, Anja, Joost, Tessa, Wilfred en Muis"),("",""),("heading","Pixel art"),("text","Zelf getekend met code (tools/make_art.py)"),("",""),
   ("heading","Muziek en geluid"),("text","Zelf gesynthetiseerd (tools/make_audio.py)"),("",""),("heading","Techniek"),("text","Godot Engine 4 (MIT-licentie)"),
   ("text","Python, Pillow en NumPy"),("",""),("heading","Diep onder de tempel..."),("text","...slaapt De Vergeten Wachter nog. Voorlopig."),("",""),("",""),
   ("heading","Speciale dank"),("text","Aan jou, voor het spelen!")};
  public const float TypeSpeed=45,CreditsSpeed=46,CreditsLine=40;
  readonly Phase6Catalog catalog;readonly Func<string,string> translate,binding;readonly Func<string,string,string> bilingual;
  readonly List<Page> pages=new List<Page>();InputFrame lastHandled,openingFrame;double typed,scroll,time;int line;
  /// <summary>"ending" for the epilogue, "intro" for the opening pages of a new adventure.</summary>
  public string Kind {get;private set;}="ending";
  public bool IsOpen {get;private set;} public int PageIndex {get;private set;} public int Draws {get;private set;} public bool LayoutFits {get;private set;}=true;
  public IReadOnlyList<Page> Pages=>pages;public Page Current=>IsOpen&&PageIndex<pages.Count?pages[PageIndex]:null;
  public IReadOnlyList<(string label,string value)> Stats {get;private set;}=Array.Empty<(string,string)>();
  public double CreditsHeight=>Credits.Length*CreditsLine+648;public bool CreditsDone=>scroll>=CreditsHeight;
  public event Action Finished;
  public EndingPanel(Phase6Catalog sourceCatalog,Func<string,string> translator,Func<string,string,string> textTranslator,Func<string,string> bindingLabel)
  {catalog=sourceCatalog;translate=translator??(s=>s);bilingual=textTranslator??((nl,en)=>nl);binding=bindingLabel??(s=>s);}
  public void Open(IReadOnlyList<(string label,string value)> stats)
  {
   Kind="ending";Stats=stats??Array.Empty<(string,string)>();pages.Clear();
   pages.Add(new Page{Type="text",Speaker="",Lines=new[]{"Met een enorme plof zakt de Slijmkoning in elkaar.","Het groene gel trekt weg uit de tempel, sijpelt als een rivier door het land... en verdwijnt.","Het wordt heel stil in de Kristaltempel."}});
   pages.Add(new Page{Type="text",Speaker="",Lines=new[]{"De Blauwe Kaart is weer heel."}});
   pages.Add(new Page{Type="text",Speaker="Oudste Bram",Lines=new[]{"Dankzij jou is Azura weer veilig. De Blauwe Kaart laat weer zien waar het land rustig is."}});
   pages.Add(new Page{Type="text",Speaker="Greta",Lines=new[]{"Ik smeed vanaf nu zwaarden voor op het feest. Nou ja, voor het snijden van de taart."}});
   pages.Add(new Page{Type="text",Speaker="Tobias",Lines=new[]{"Mijn winkel draait beter dan ooit! De eerste helddrank van de week is voor jou. Gratis. Ehm... bijna gratis."}});
   pages.Add(new Page{Type="text",Speaker="Mila",Lines=new[]{"De herberg zit vol. Iedereen wil de held van Dageraadsdorp zien."}});
   pages.Add(new Page{Type="text",Speaker="Pim",Lines=new[]{"Muis en ik gaan ook slijmen verslaan. Als ze groter worden dan Muis, rennen we weg."}});
   pages.Add(new Page{Type="stats"});pages.Add(new Page{Type="credits"});pages.Add(new Page{Type="end"});
   IsOpen=true;PageIndex=0;line=0;typed=0;scroll=0;time=0;
  }
  /// <summary>The opening pages of scripts/ui/intro.gd: one page for a first adventure, the legend of the map in New Game+.</summary>
  public void OpenIntro(long ngPlus)
  {
   Kind="intro";Stats=Array.Empty<(string,string)>();pages.Clear();
   if(ngPlus==0)pages.Add(new Page{Type="text",Speaker="",Lines=new[]{"Je komt aan in Dageraadsdorp. Brood wordt bezorgd, de smid is aan het werk… maar op het plein sputtert de fontein. Een hovenier kan je hulp gebruiken."}});
   else
   {
    foreach(string line in new[]{"Azura is een land vol bossen, ruïnes en grotten. Eeuwenlang werd het beschermd door de Blauwe Kaart.","De kaart is gemaakt van gloeiend kristal. Hij houdt de slijmen rustig en laat zien waar het land veilig is.","Maar op een nacht barstte de kaart. De drie grote kristallen vlogen het land in, en overal werden de slijmen wild.",
     "Jij komt aan in Dageraadsdorp, het dorpje onder de tempel waar de kaart hangt. Daar begint je avontuur... Maar let op: dit is Nieuw spel+. De slijmen zijn sterker geworden, en jij hebt je beste spullen mee!"})
     pages.Add(new Page{Type="text",Speaker="",Lines=new[]{line}});
   }
   IsOpen=true;PageIndex=0;line=0;typed=0;scroll=0;time=0;
  }
  public void Skip(){if(!IsOpen)return;IsOpen=false;Finished?.Invoke();}
  public void NotifyOpened(InputFrame frame){openingFrame=frame;lastHandled=null;}
  public void Close(){IsOpen=false;}
  string LineText=>Current?.Type=="text"?translate(Current.Lines[line]):"";
  public bool LineComplete=>Current?.Type!="text"||typed>=StoryUi.RuneCount(LineText);
  public void Tick(double delta)
  {
   if(!IsOpen||!(delta>0))return;time+=delta;
   if(Current.Type=="text")typed=Math.Min(StoryUi.RuneCount(LineText),typed+delta*TypeSpeed);
   else if(Current.Type=="credits"){scroll+=delta*CreditsSpeed;if(CreditsDone)NextPage();}
  }
  void NextPage(){if(PageIndex>=pages.Count-1){IsOpen=false;Finished?.Invoke();return;}PageIndex++;line=0;typed=0;scroll=0;time=0;}
  /// <summary>One press: finish the line, go to the next line or page; on the last page it closes the ending.</summary>
  public void Advance()
  {
   if(!IsOpen)return;
   if(Current.Type=="text"){if(!LineComplete){typed=StoryUi.RuneCount(LineText);return;}if(line<Current.Lines.Length-1){line++;typed=0;return;}}
   NextPage();
  }
  public void HandleInput(InputFrame frame)
  {
   if(!IsOpen||frame==null||ReferenceEquals(lastHandled,frame))return;lastHandled=frame;if(ReferenceEquals(openingFrame,frame))return;
   if(Kind=="intro"&&(frame.Pressed("ui_cancel")||frame.Pressed("pause"))){Skip();return;}
   if(frame.Pressed("ui_accept")||frame.Pressed("interact")||frame.Pressed("attack"))Advance();
  }
  /// <summary>The dialogue box of a text page, the window of the numbers and the window of the end page.</summary>
  public static readonly Rect TextBox=new Rect(126,224,900,200),EndBox=new Rect(156,222,840,256);
  public Rect StatsBox=>new Rect(296,188,560,Stats.Count*46+36);
  string EndThanks=>translate("Bedankt voor het spelen!");string EndKept=>translate("Je voortgang is bewaard: je kunt verder in het dorp.");
  string EndPlus=>bilingual("Vanuit \"Opslaan en naar profielen\" in het pauzemenu begin je een Nieuw spel+ met je beste spullen.","From \"Save and return to profiles\" in the pause menu you can start a New Game+ with your best gear.");
  string HintFor(string type)=>binding("ui_accept")+bilingual(type=="end"?" verder in het dorp":type=="credits"?" overslaan":" verder",type=="end"?" continue in the village":type=="credits"?" skip":" continue");
  /// <summary>Every text this screen can show in the current language (for the glyph census).</summary>
  public IEnumerable<string> Texts=>pages.Where(p=>p.Type=="text").SelectMany(p=>p.Lines.Select(translate).Concat(new[]{translate(p.Speaker)}))
   .Concat(Credits.Select(c=>translate(c.text))).Concat(Stats.SelectMany(s=>new[]{s.label,s.value}))
   .Concat(new[]{translate("Jouw avontuur"),EndThanks,EndKept,EndPlus,HintFor("text"),HintFor("credits"),HintFor("end"),binding("ui_cancel")+bilingual(" = overslaan"," = skip")});
  /// <summary>The tier the text of the current page uses: Large, smaller while the whole line does not fit (FitTier rule of the ending).</summary>
  public TextTier BodyTier {get;private set;}=TextTier.Large;
  public void Draw()
  {
   if(!IsOpen)return;Draws++;var e=Event.current;if(e.type==EventType.MouseUp&&e.button==0){e.Use();Advance();if(!IsOpen)return;}
   var screen=new Rect(0,0,1152,648);var page=Current;bool fits=true;
   if(page.Type=="credits")PixelUi.Fill(screen,UiTones.ScreenClear);else PixelUi.TitleBackdrop();
   void Centered(Rect r,string text,TextTier tier,Color ink,bool wrap=false)=>PixelText.DrawAuto(r,text,tier,ink,TextAnchor.MiddleCenter,wrap);
   if(page.Type=="text")
   {
    var box=TextBox;PixelUi.Frame("dialogue",box);var area=PixelUi.Inset("dialogue",box);var ui=PixelUi.UiPx;
    if(page.Speaker!="")
    {
     string who=translate(page.Speaker);float tabH=18*ui.y,tabW=PixelText.Measure(who,TextTier.Body).x+12*ui.x;
     var tab=new Rect(box.x+12*ui.x,box.y-tabH+4*ui.y,Math.Min(tabW+ui.x,box.width-24*ui.x),tabH);PixelUi.Frame("name_tab",tab);
     PixelText.Draw(PixelUi.Inset("name_tab",tab),who,TextTier.Body,UiTones.Ink,null,TextAnchor.UpperLeft,false);
     area.yMin+=4*ui.y;
    }
    string full=LineText;var tier=TextTier.Large;while(tier>TextTier.Small&&PixelText.Height(full,tier,area.width)>area.height)tier--;
    BodyTier=tier;fits=PixelText.Height(full,tier,area.width)<=area.height+.5f;
    // The whole line is wrapped once, so words do not jump while it is typed.
    var lines=PixelText.Wrap(full,tier,area.width);float lh=PixelText.LineHeight(tier);int left=(int)typed;
    for(int i=0;i<lines.Count&&left>0;i++)
    {
     int runes=StoryUi.RuneCount(lines[i]);PixelText.Draw(new Rect(area.x,area.y+i*lh,area.width,lh),StoryUi.Prefix(lines[i],Math.Min(left,runes)),tier,UiTones.Ink,null,TextAnchor.UpperLeft,false);
     left-=runes+1;
    }
   }
   else if(page.Type=="stats")
   {
    Centered(new Rect(0,80,1152,90),translate("Jouw avontuur"),PixelText.FitTier(90),UiTones.GoldFocus);var box=StatsBox;PixelUi.Frame("window",box);fits=StoryUi.Contains(screen,box)&&box.yMax<=560;
    // The rows share the window's inset evenly (46 logical each at 1152x648), so they stay inside it at 960x540 as well.
    var inner=PixelUi.Inset("window",box);float step=Stats.Count>0?inner.height/Stats.Count:0;
    for(int i=0;i<Stats.Count;i++)
    {
     var row=new Rect(inner.x+10,inner.y+i*step,inner.width-20,step);var tier=TextTier.Body;
     while(tier>TextTier.Small&&PixelText.Measure(Stats[i].label,tier).x+PixelText.Measure(Stats[i].value,tier).x+16>row.width)tier--;
     fits&=PixelText.Measure(Stats[i].label,tier).x+PixelText.Measure(Stats[i].value,tier).x+16<=row.width&&StoryUi.Contains(inner,new Rect(row.x,row.center.y-PixelText.LineHeight(tier)/2,row.width,PixelText.LineHeight(tier)));
     if(i>0)PixelUi.Fill(new Rect(row.x,row.y,row.width,PixelUi.UiPx.y*1.5f),UiTones.Tone("linen",2));
     PixelText.Draw(row,Stats[i].label,tier,UiTones.Ink,null,TextAnchor.MiddleLeft,false);
     PixelText.Draw(row,Stats[i].value,tier,UiTones.GoldOnParchment,null,TextAnchor.MiddleRight,false);
    }
   }
   else if(page.Type=="credits")
   {
    var tier=PixelText.FitTier(CreditsLine);
    for(int i=0;i<Credits.Length;i++)
    {
     float y=648-(float)scroll+i*CreditsLine;if(y<-140||y>660||Credits[i].text=="")continue;string text=translate(Credits[i].text);
     if(Credits[i].style=="title")PixelUi.Logo(new Rect(0,y-54,1152,120));
     else if(Credits[i].style=="heading")Centered(new Rect(0,y,1152,CreditsLine),text,tier,UiTones.GoldFocus);
     else Centered(new Rect(0,y,1152,CreditsLine),text,tier,UiTones.InkOnWood);
    }
   }
   else
   {
    var box=EndBox;PixelUi.Frame("window",box);var inner=PixelUi.Inset("window",box);
    Centered(new Rect(inner.x,250,inner.width,80),EndThanks,PixelText.FitTier(80),UiTones.Ink);
    var kept=new Rect(inner.x,340,inner.width,40);var keptTier=TextTier.Body;while(keptTier>TextTier.Small&&PixelText.Measure(EndKept,keptTier).x>kept.width)keptTier--;
    Centered(kept,EndKept,keptTier,UiTones.Ink);
    var plus=new Rect(inner.x,386,inner.width,60);var plusTier=TextTier.Body;while(plusTier>TextTier.Small&&PixelText.Height(EndPlus,plusTier,plus.width)>plus.height)plusTier--;
    fits=PixelText.Measure(EndKept,keptTier).x<=kept.width&&PixelText.Height(EndPlus,plusTier,plus.width)<=plus.height+.5f&&StoryUi.Contains(inner,new Rect(plus.x,plus.y,plus.width,plus.height));
    Centered(plus,EndPlus,plusTier,UiTones.InkQuiet,true);
   }
   if(page.Type!="credits"||time>1.5)
   {var hint=Mathf.Sin((float)time*3)>-.3f?UiTones.InkOnWood:UiTones.InkQuietOnWood;Centered(new Rect(0,592,1152,30),HintFor(page.Type),PixelText.FitTier(30),hint);}
   if(Kind=="intro")Centered(new Rect(0,620,1152,24),binding("ui_cancel")+bilingual(" = overslaan"," = skip"),TextTier.Small,UiTones.InkQuietOnWood);
   LayoutFits=fits;
  }
 }
}
