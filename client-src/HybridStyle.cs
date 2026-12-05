using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
public sealed partial class MenuPlugin {
 static readonly Color uiBorder=new(.21f,.25f,.34f,1),uiSoft=new(.72f,.64f,1,1),uiPanel=new(.09f,.115f,.17f,1),uiNav=new(.065f,.085f,.125f,1);
 static readonly Dictionary<string,Sprite> uiSprites=new();
 static readonly Dictionary<string,Texture2D> uiThumbCache=new();
 static readonly string[] uiIcons={"shirt","mountain","sliders","layers","users","settings","home","sun","cube"};
 static Sprite? UiSprite(string name){
  if(uiSprites.TryGetValue(name,out var sprite))return sprite;
  try{using var s=typeof(MenuPlugin).Assembly.GetManifestResourceStream("JibbersUI."+name+".png");if(s==null)return null;using var m=new MemoryStream();s.CopyTo(m);var tex=new Texture2D(2,2,TextureFormat.RGBA32,false);if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(m.ToArray()),true)){UnityEngine.Object.Destroy(tex);return null;}
   var border=name=="rounded"?new Vector4(10,10,10,10):Vector4.zero;
   sprite=Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,border);
   uiSprites[name]=sprite;return sprite;
  }catch(Exception e){L.LogWarning("UI_ART "+name+" "+e.Message);return null;}
 }
 static void UiRound(Image im,float w,float h,string name){
  if(w<22||h<22||name is "Hybrid shell" or "Panel" or "Sidebar" or "Scrollbar track" or "Scrollbar thumb" or "Session hero" or "Hero accent" or "Thumbnail")return;
  var s=UiSprite("rounded");if(s==null)return;im.sprite=s;im.type=Image.Type.Sliced;
 }
 static Image UiIcon(Transform parent,string key,float x,float y,float sz,Color col){
  var g=new GameObject("Icon "+key);g.transform.SetParent(parent,false);var im=g.AddComponent<Image>();im.raycastTarget=false;im.sprite=UiSprite(key);im.color=col;im.preserveAspect=true;Position(im.rectTransform,x,y,sz,sz);if(im.sprite==null)g.SetActive(false);return im;
 }
 static RawImage UiPicture(Transform parent,string name,float x,float y,float w,float h){
  var g=new GameObject(name);g.transform.SetParent(parent,false);var im=g.AddComponent<RawImage>();im.raycastTarget=false;Position(im.rectTransform,x,y,w,h);im.color=new Color(1,1,1,0);return im;
 }
 static Texture2D? UiThumbnail(string name){
  if(string.IsNullOrEmpty(name)||name!=Path.GetFileName(name))return null;
  if(uiThumbCache.TryGetValue(name,out var cached))return cached;
  try{var path=Path.Combine(Root,"ui-thumbnails",name);var info=new FileInfo(path);if(!info.Exists||info.Length>2*1024*1024)return null;
   if(uiThumbCache.Count>=48)return null;
   var t=new Texture2D(2,2,TextureFormat.RGBA32,false);if(!ImageConversion.LoadImage(t,new Il2CppStructArray<byte>(File.ReadAllBytes(path)),true)||t.width>1600||t.height>900){UnityEngine.Object.Destroy(t);return null;}uiThumbCache[name]=t;return t;
  }catch(Exception e){L.LogWarning("UI_THUMB "+e.GetType().Name);return null;}
 }
 static void UiSetPicture(RawImage im,string file,bool crop=true){
  var tex=UiThumbnail(file);im.texture=tex;im.color=tex==null?new Color(1,1,1,0):Color.white;
  if(tex==null)return;float target=im.rectTransform.sizeDelta.x/Math.Max(1,im.rectTransform.sizeDelta.y),source=(float)tex.width/tex.height;
  float w=source>target?target/source:1,h=source<target?source/target:1;
  im.uvRect=crop?new Rect((1-w)*.5f,(1-h)*.5f,w,h):new Rect(0,0,1,1);
 }
 static string UiMapArt(string map){var e=entries.FirstOrDefault(x=>x.kind=="map"&&x.name==map);return e!=null?"mod-"+e.id+".jpg":map=="Demo Map"?"demo.jpg":"";}
 static Text UiTitle(Transform t,string name,string value,float x,float y,float w,float h,int size){var label=Label(t,name,value,x,y,w,h,size,white);label.fontStyle=FontStyle.Bold;return label;}
 static void UiButton(Transform t,string name,string text,float x,float y,float w,float h,bool primary=false){var b=Box(t,name,x,y,w,h,primary?accent:card);var l=Label(b.transform,"Title",text,8,0,w-16,h,15,white,TextAnchor.MiddleCenter);l.fontStyle=FontStyle.Bold;}
}