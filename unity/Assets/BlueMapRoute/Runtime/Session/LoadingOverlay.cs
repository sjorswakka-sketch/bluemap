using System;
using BlueMapMigration.Completion;
using UnityEngine;

namespace BlueMapMigration.Route
{
    /// <summary>
    /// Draws a LoadingDirector above everything else (GUI.depth -1000): the fade, the style 2 loading screen (LoadingScreen,
    /// variant B, six layers) with the place name under the caption, and after an error two buttons (Enter / A: try again,
    /// Escape / B: title screen). Until the style 2 drawings are loaded (start-up) it draws a plain variant with built-in
    /// colours and font only, so drawing it never loads the drawings itself. The compass (or the plain dots) moves every frame.
    /// </summary>
    public sealed class LoadingOverlay : MonoBehaviour
    {
        public LoadingDirector Director {get;set;}
        /// <summary>False in automated proofs (they compare plain pictures) unless the perf proof runs.</summary>
        public bool Allowed {get;set;}=true;
        public int Draws {get;private set;}
        public int PanelDraws {get;private set;}
        public int PlainDraws {get;private set;}
        public int FadeDraws {get;private set;}
        public static readonly LoadingCaption Failed=new LoadingCaption("Laden is niet gelukt.","Loading did not work.");
        public static readonly LoadingCaption Retry=new LoadingCaption("Opnieuw","Try again");
        public static readonly LoadingCaption ToTitle=new LoadingCaption("Naar het titelscherm","To the title screen");
        private static readonly Color Slot=new Color32(70,66,88,255);
        private GUIStyle plain;
        private int focus;

        private void Update()
        {
            var director=Director;if(director==null||!Allowed||!director.AwaitingChoice){focus=0;return;}
            var keys=UnityEngine.InputSystem.Keyboard.current;var pad=UnityEngine.InputSystem.Gamepad.current;
            if(keys!=null&&(keys.leftArrowKey.wasPressedThisFrame||keys.rightArrowKey.wasPressedThisFrame||keys.tabKey.wasPressedThisFrame)||pad!=null&&(pad.dpad.left.wasPressedThisFrame||pad.dpad.right.wasPressedThisFrame))focus=1-focus;
            bool accept=keys!=null&&(keys.enterKey.wasPressedThisFrame||keys.spaceKey.wasPressedThisFrame)||pad!=null&&pad.buttonSouth.wasPressedThisFrame;
            bool back=keys!=null&&keys.escapeKey.wasPressedThisFrame||pad!=null&&pad.buttonEast.wasPressedThisFrame;
            if(back)director.ChooseTitle();else if(accept){if(focus==0)director.ChooseRetry();else director.ChooseTitle();}
        }

        private void OnGUI()
        {
            var director=Director;
            if(director==null||!Allowed||!director.Visible||Event.current==null)return;
            GUI.depth=-1000;
            bool repaint=Event.current.type==EventType.Repaint;
            if(!repaint&&!director.AwaitingChoice)return;
            var matrix=GUI.matrix;var colour=GUI.color;
            try
            {
                GUI.matrix=Matrix4x4.Scale(new Vector3(Screen.width/1152f,Screen.height/648f,1));
                string locale=director.Locale?.Invoke()??"nl";
                if(director.Booting||director.PanelShown||director.AwaitingChoice)
                {
                    string caption=director.AwaitingChoice?Failed.Text(locale):director.DisplayCaption.Text(locale);
                    // The drawings are never loaded from here: until they are in, the plain variant is drawn.
                    if(PixelArtLibrary.Warm)Styled(director,caption,locale,repaint);else Plain(director,caption,locale,repaint);
                }
                else if(repaint){GUI.color=new Color(UiTones.ScreenClear.r,UiTones.ScreenClear.g,UiTones.ScreenClear.b,director.Cover);GUI.DrawTexture(new Rect(0,0,1152,648),Texture2D.whiteTexture);FadeDraws++;}
                if(repaint)Draws++;
            }
            finally{GUI.matrix=matrix;GUI.color=colour;}
        }

        private void Styled(LoadingDirector director,string caption,string locale,bool repaint)
        {
            LoadingScreen.Draw(director.DisplayProgress,caption,Time.unscaledTime);
            if(repaint)
            {
                PanelDraws++;
                if(director.Title.Length>0&&PixelText.Ready)
                {
                    // One line under the caption (layer 6), inside the card and above the bar slot.
                    PixelUi.Map();float u=PixelUi.Unit;float cx=Mathf.Floor(Screen.width/u/2),cy=Mathf.Floor(Screen.height/u/2);
                    PixelText.Draw(PixelUi.FromPx((cx-100)*u,(cy+4)*u,200*u,14*u),director.Title,TextTier.Small,UiTones.InkQuiet,null,TextAnchor.UpperCenter,false);
                }
            }
            if(!director.AwaitingChoice)return;
            var ui=PixelUi.UiPx;float top=324+70*ui.y,height=Math.Max(30,18*ui.y);
            var retry=new Rect(576-212,top,204,height);var title=new Rect(576+8,top,204,height);
            if(PixelUi.Button(retry,Retry.Text(locale),focus==0))director.ChooseRetry();
            if(PixelUi.Button(title,ToTitle.Text(locale),focus==1))director.ChooseTitle();
        }

        private void Plain(LoadingDirector director,string caption,string locale,bool repaint)
        {
            if(plain==null)plain=new GUIStyle(GUI.skin.label){alignment=TextAnchor.UpperCenter,fontSize=18,wordWrap=false};
            var white=Texture2D.whiteTexture;
            if(repaint)
            {
                PlainDraws++;
                GUI.color=UiTones.ScreenClear;GUI.DrawTexture(new Rect(0,0,1152,648),white);
                int lit=(int)Math.Floor(Math.Max(0,Time.unscaledTime)*6)%4;
                for(int i=0;i<4;i++){GUI.color=i==lit?UiTones.GoldFocus:Slot;GUI.DrawTexture(new Rect(548+i*16,280,10,10),white);}
                var bar=new Rect(396,332,360,12);GUI.color=Slot;GUI.DrawTexture(bar,white);
                GUI.color=UiTones.GoldFocus;GUI.DrawTexture(new Rect(bar.x+2,bar.y+2,(bar.width-4)*Mathf.Clamp01(director.DisplayProgress),bar.height-4),white);
                GUI.color=UiTones.InkOnWood;GUI.Label(new Rect(276,296,600,28),caption,plain);
                if(director.Title.Length>0){GUI.color=UiTones.InkQuietOnWood;GUI.Label(new Rect(276,352,600,28),director.Title,plain);}
                GUI.color=Color.white;
            }
            if(!director.AwaitingChoice)return;
            GUI.color=Color.white;
            if(GUI.Button(new Rect(576-212,390,204,34),(focus==0?"> ":"")+Retry.Text(locale)))director.ChooseRetry();
            if(GUI.Button(new Rect(576+8,390,204,34),(focus==1?"> ":"")+ToTitle.Text(locale)))director.ChooseTitle();
        }
    }
}
