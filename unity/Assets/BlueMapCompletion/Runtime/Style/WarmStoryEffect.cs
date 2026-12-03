using UnityEngine;
namespace BlueMapMigration.Completion
{
 /// <summary>
 /// Puts the "warm story" look over what the world camera draws: warm highlights, cool shadows, a soft glow on
 /// bright spots and darker corners. Menus and the HUD are drawn afterwards and stay as they are.
 /// </summary>
 [RequireComponent(typeof(Camera))]
 public sealed class WarmStoryEffect : MonoBehaviour
 {
  /// <summary>Off until the game switches it on; an inactive effect passes the picture through untouched.</summary>
  public bool Active;
  public float Strength=1;
  public int Applied {get;private set;}
  Material material;bool missing;
  public bool Ready{get{EnsureMaterial();return material!=null;}}
  void EnsureMaterial()
  {
   if(material!=null||missing)return;var shader=Resources.Load<Shader>("BlueMapWarmStory");
   if(shader==null||!shader.isSupported){missing=true;return;}
   material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  }
  void OnRenderImage(RenderTexture source,RenderTexture destination)
  {
   if(!Active||Strength<=0){Graphics.Blit(source,destination);return;}
   EnsureMaterial();if(material==null){Graphics.Blit(source,destination);return;}
   int width=Mathf.Max(1,source.width/4),height=Mathf.Max(1,source.height/4);
   var bright=RenderTexture.GetTemporary(width,height,0,source.format);var blurred=RenderTexture.GetTemporary(width,height,0,source.format);
   bright.filterMode=FilterMode.Bilinear;blurred.filterMode=FilterMode.Bilinear;
   Graphics.Blit(source,bright,material,0);
   for(int i=0;i<2;i++)
   {
    material.SetVector("_Direction",new Vector4(1,0,0,0));Graphics.Blit(bright,blurred,material,1);
    material.SetVector("_Direction",new Vector4(0,1,0,0));Graphics.Blit(blurred,bright,material,1);
   }
   material.SetTexture("_GlowTex",bright);material.SetFloat("_Strength",Mathf.Clamp01(Strength));
   Graphics.Blit(source,destination,material,2);
   RenderTexture.ReleaseTemporary(bright);RenderTexture.ReleaseTemporary(blurred);Applied++;
  }
  void OnDestroy(){if(material!=null)Destroy(material);}
 }
}
