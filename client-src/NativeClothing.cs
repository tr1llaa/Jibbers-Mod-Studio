using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 static int clothDiagManager;
 static int clothAppliedManager;
 static readonly Dictionary<string,Entry> clothChoices=new();
 static Entry? ClothChoice(string slot)=>clothChoices.GetValueOrDefault(slot);
 static void SetClothChoice(string slot,Entry? value){if(value==null)clothChoices.Remove(slot);else clothChoices[slot]=value;}
 static Entry? clothSessionChoice=>ClothChoice("top");
 static bool clothReapplying;
 static float clothDiagNext;
 static ClothManager? LocalCloth(){
   var hips=MpFindRider();var rider=hips==null?null:hips.GetComponentInParent<RagdollController>();
   if(rider==null)return null;
   foreach(var m in Resources.FindObjectsOfTypeAll<ClothManager>())
     if(m!=null&&m.gameObject.activeInHierarchy&&m.gameObject.scene.IsValid()&&m.lkr==rider)return m;
   return null;
 }
 static void ClothDiagnosticTick(){
   if(lastScene!=3||Time.realtimeSinceStartup<clothDiagNext)return;
   clothDiagNext=Time.realtimeSinceStartup+3;
   try{
     var m=LocalCloth();if(m==null||m.ljx==null||m.lka==null||m.ljx.Count==0||m.lka.Count!=m.ljx.Count||m.GetInstanceID()==clothDiagManager)return;
     for(int i=0;i<m.ljx.Count;i++){
       var item=m.ljx[i];var mat=m.lka[i];
       if(item==null||item.lpb==null||mat==null)continue;
       L.LogInfo($"CLOTH_BINDING index={i} layer={item.lpb.lpy} size={item.lpb.lpw} material={mat.name} id={mat.GetInstanceID()} base={(mat.HasProperty("_BaseMap")?mat.GetTexture("_BaseMap")?.name:"none")}");
     }
     clothDiagManager=m.GetInstanceID();
     foreach(var slot in new[]{"top","pants"}){
       var choice=ClothChoice(slot);
       if(choice==null&&installed.TryGetValue(slot,out var rec)&&rec.TryGetProperty("cloth_choice",out var saved))
         choice=entries.FirstOrDefault(x=>x.choice.Length>0&&x.choice==saved.GetString()&&x.slot==slot);
       if(choice!=null&&SameNativeCloth(choice)){clothReapplying=true;try{ApplyClothSkin(choice);}finally{clothReapplying=false;}}
     }
     clothAppliedManager=clothDiagManager;
   }catch(Exception ex){L.LogWarning("CLOTH_DIAGNOSTIC "+ex.GetType().Name);}
 }
 static string NativeTopParent()=>WardrobeNativeParent();
 static void SelectNativeCloth(Entry e){
   if(WardrobeTransactionPending){message="A garment change is in progress.";return;}
   if(e.kind=="model"&&string.Equals(WardrobeNativeParent(e.slot),e.parent,StringComparison.OrdinalIgnoreCase)){
     message=e.name+" geometry is already equipped. Choose any matching skin to swap live.";return;
   }
   if(!string.Equals(WardrobeNativeParent(e.slot),e.parent,StringComparison.OrdinalIgnoreCase)){
     if(e.id<=0||e.choice.Length!=64){message="Garment identity unavailable.";return;}
     if(WardrobeNativeEnabled()){WardrobeBeginNative(e);return;}if(e.slot=="pants"){message="Enable experimental live clothing models in Settings first.";return;}if(mpTask!=null&&!mpTask.IsCompleted){message="Native geometry rebuild is not validated in this profile.";return;}MpGearRestart("cloth-equip",e.id,e.slot,e.choice);return;
   }
   ApplyClothSkin(e);
 }
 sealed class ClothArtState{
   public Material mat=null!;public Texture? baseline;public Color color;public float smooth,metal;
   public bool hasColor,hasSmooth,hasMetal;public string colorProp="";public Texture2D? owned;
   public void Restore(){if(mat!=null){mat.SetTexture("_BaseMap",baseline);if(hasColor)mat.SetColor(colorProp,color);if(hasSmooth)mat.SetFloat("_Smoothness",smooth);if(hasMetal)mat.SetFloat("_Metallic",metal);}if(owned!=null)ReleaseClothTexture(owned);}
 }
 static readonly Dictionary<string,ClothArtState> clothArts=new();
 static readonly HashSet<Texture2D> retainedClothTextures=new();
 static ClothArtState? clothArt=>clothArts.GetValueOrDefault("top");
 static void ReleaseClothTexture(Texture2D tex){
   if(wardrobeBaselines.Values.Any(b=>b.art.textures.Values.Any(t=>t==tex))){retainedClothTextures.Add(tex);return;}
   Object.Destroy(tex);
 }
 static void RebindClothArt(ClothManager manager,string slot){if(clothArts.TryGetValue(slot,out var art))art.mat=WardrobeMaterial(manager,WardrobeLayer(slot));}
 static void ReleaseRebuiltClothArt(string slot){
   if(clothArts.Remove(slot,out var art)&&art.owned!=null)ReleaseClothTexture(art.owned);
   SetClothChoice(slot,null);
 }
 static void ResetClothArt(string slot="top"){if(clothArts.Remove(slot,out var art))art.Restore();if(!clothReapplying)SetClothChoice(slot,null);}
 static bool SameNativeCloth(Entry e)=>e.kind=="skin"&&(e.slot is "top" or "pants")&&string.Equals(e.parent,WardrobeNativeParent(e.slot),StringComparison.OrdinalIgnoreCase);
 static void ApplyClothSkin(Entry e){
   Texture2D? tex=null;
   try{
     if(lastScene!=3||!SameNativeCloth(e))throw new InvalidOperationException("This skin requires the matching garment geometry.");
     var m=LocalCloth();
     if(m==null||m.ljx==null||m.lka==null||m.ljx.Count!=m.lka.Count)throw new InvalidOperationException("Native cloth not ready");
     int layer=WardrobeLayer(e.slot);var upper=new List<Material>();
     for(int i=0;i<m.ljx.Count;i++){
       var item=m.ljx[i];var mat=m.lka[i];
       if(item!=null&&item.lpb!=null&&mat!=null&&item.lpb.lpy==layer&&mat.HasProperty("_BaseMap"))upper.Add(mat);
     }
     if(upper.Count!=1)throw new InvalidOperationException("Could not uniquely identify garment");
     var target=upper[0];
     for(int i=0;i<m.ljx.Count;i++)if(m.ljx[i]!=null&&m.ljx[i].lpb!=null&&m.ljx[i].lpb.lpy!=layer&&m.lka[i]==target)throw new InvalidOperationException("Garment shares a material with another garment");
     if(e.path.Length>0){
       if(!File.Exists(e.path)||new FileInfo(e.path).Length>32*1024*1024)throw new InvalidDataException("Skin unavailable");
       tex=new Texture2D(2,2,TextureFormat.RGBA32,true);tex.name="JibbersMenu/"+e.slot+"/"+e.name;
       if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(File.ReadAllBytes(e.path)),false)||tex.width>4096||tex.height>4096)throw new InvalidDataException("Skin decode failed");
       tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;
     }
     var color=Color.white;if(!ColorUtility.TryParseHtmlString(e.color,out color))color=Color.white;
     var prop=target.HasProperty("_BaseColor")?"_BaseColor":target.HasProperty("_Color")?"_Color":"";
     if(tex==null&&prop.Length==0)throw new InvalidOperationException("Color-only variant has no native color property");
     // Capture the unmodified material once per native material instance.
     var clothArt=clothArts.GetValueOrDefault(e.slot);
     if(clothArt!=null&&clothArt.mat!=target){clothArt.Restore();clothArts.Remove(e.slot);clothArt=null;}
     if(clothArt==null)clothArt=new ClothArtState{mat=target,baseline=target.GetTexture("_BaseMap"),colorProp=prop,hasColor=prop.Length>0,color=prop.Length>0?target.GetColor(prop):Color.white,
       hasSmooth=target.HasProperty("_Smoothness"),smooth=target.HasProperty("_Smoothness")?target.GetFloat("_Smoothness"):0,
       hasMetal=target.HasProperty("_Metallic"),metal=target.HasProperty("_Metallic")?target.GetFloat("_Metallic"):0};
     clothArts[e.slot]=clothArt;
     var prior=target.GetTexture("_BaseMap");var priorColor=prop.Length>0?target.GetColor(prop):Color.white;
     var priorSmooth=clothArt.hasSmooth?target.GetFloat("_Smoothness"):0;var priorMetal=clothArt.hasMetal?target.GetFloat("_Metallic"):0;
     try{
       target.SetTexture("_BaseMap",tex!=null?tex:clothArt.baseline);
       if(prop.Length>0)target.SetColor(prop,color);
       if(clothArt.hasSmooth)target.SetFloat("_Smoothness",1-Math.Clamp(e.roughness,0,1));
       if(clothArt.hasMetal)target.SetFloat("_Metallic",Math.Clamp(e.metallic,0,1));
     }catch{target.SetTexture("_BaseMap",prior);if(prop.Length>0)target.SetColor(prop,priorColor);if(clothArt.hasSmooth)target.SetFloat("_Smoothness",priorSmooth);if(clothArt.hasMetal)target.SetFloat("_Metallic",priorMetal);throw;}
     if(clothArt.owned!=null)ReleaseClothTexture(clothArt.owned);
     clothArt.owned=tex;tex=null;session[e.slot]=e;SetClothChoice(e.slot,e);
     L.LogInfo("CLOTH_SKIN_APPLIED "+e.name+" layer="+layer+" LIVE");message=e.name+" applied live (no restart).";SaveCosmetic(e);
   }catch(Exception ex){if(tex!=null)Object.Destroy(tex);message="Cloth skin: "+ex.Message;L.LogWarning("CLOTH_SKIN_FAILED "+ex.Message);}
 }
}
