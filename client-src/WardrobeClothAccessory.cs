using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Text.Json;
using OutfitEntries=Il2CppSystem.Collections.Generic.List<Il2CppSystem.ValueTuple<df,ef>>;
using OutfitPair=Il2CppSystem.ValueTuple<df,ef>;

public sealed partial class MenuPlugin {
 sealed class AccessoryClothState {
   public ClothManager manager=null!;
   public OutfitEntries before=null!,after=null!;
   public cd top=null!,pants=null!,extra=null!;
   public int topCount,pantsCount,extraCount,frame;
   public float deadline;
   public WardrobeArt topArt=null!,pantsArt=null!;
   public Entry choice=null!;
   public bool remove,rollback;
 }
 static AccessoryClothState? wardrobeAccessoryActive,wardrobeAccessoryPending;
 static Entry? wardrobeAccessoryChoice;
 static int WardrobePieceIndex(ClothManager m,cd piece,int count){
   int index=-1;
   for(int i=0;i<m.ljx.Count;i++){
     var item=m.ljx[i];
     if(item?.lpd?.Length==count&&WardrobePieceMatches(item.lpb,piece)){if(index>=0)return -1;index=i;}
   }return index;
 }
 static bool WardrobeAccessoryLayout(AccessoryClothState s,bool include,out int t,out int p,out int a){
   var m=s.manager;t=p=a=-1;
   if(m==null||m.ljx==null||m.lka==null||m.llg==null||m.ljx.Count!=(include?3:2)||m.lka.Count!=m.ljx.Count)return false;
   if(m.llg.stride!=48||m.llg.count!=s.topCount+s.pantsCount+(include?s.extraCount:0)||m.llg.count>24000)return false;
   t=WardrobePieceIndex(m,s.top,s.topCount);p=WardrobePieceIndex(m,s.pants,s.pantsCount);
   if(include)a=WardrobePieceIndex(m,s.extra,s.extraCount);
   if(t<0||p<0||t==p||(include&&(a<0||a==t||a==p)))return false;
   var materials=new HashSet<int>();for(int i=0;i<m.lka.Count;i++)if(m.lka[i]==null||!materials.Add(m.lka[i].GetInstanceID()))return false;
   return true;
 }
 static bool WardrobeAccessoryParticles(ClothManager m){
   var hips=MpFindRider();if(hips==null)return false;
   var data=new Il2CppStructArray<ClothParticle>(m.llg.count);m.llg.GetData(new Il2CppSystem.Array(data.Pointer));
   for(int i=0;i<data.Length;i++)if(!MpFinite(data[i].pos-hips.position,3))return false;
   return true;
 }
 static void WardrobeAccessoryColor(AccessoryClothState state,Entry e,int index){
   if(e.path.Length!=0)throw new InvalidDataException("Only color-only simulated accessory variants are enabled");
   if(!ColorUtility.TryParseHtmlString(e.color,out var color))throw new InvalidDataException("Invalid accessory color");
   var mat=state.manager.lka[index];var prop=mat.HasProperty("_BaseColor")?"_BaseColor":mat.HasProperty("_Color")?"_Color":"";
   if(prop.Length==0||!mat.HasProperty("_BaseMap"))throw new InvalidOperationException("Accessory material has no color binding");
   mat.SetTexture("_BaseMap",Texture2D.whiteTexture);mat.SetColor(prop,color);
   if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",1-Math.Clamp(e.roughness,0,1));
   if(mat.HasProperty("_Metallic"))mat.SetFloat("_Metallic",Math.Clamp(e.metallic,0,1));
 }
 static void WardrobeEquipAccessory(Entry selection){
   // A third native cloth piece passed count checks but distorted the base outfit. Fail closed until solver isolation is verified.
   if(!File.Exists(Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")??"","work","enable-additive-cloth-diagnostics"))){message="Gold chain temporarily disabled: native cloth interference is under investigation.";return;}
   if(!WardrobeNativeEnabled()||wardrobeNativeFault||WardrobeTransactionPending||lastScene!=3){message="Native accessory is not ready.";return;}
   if(mpTask!=null&&!mpTask.IsCompleted){message="Simulated accessories are local-only for now.";return;}
   try{
     var e=selection.kind=="model"?entries.FirstOrDefault(x=>x.kind=="skin"&&x.compatibility=="cloth-accessory"&&x.parent==selection.parent&&x.name=="Default")??selection:selection;
     var bytes=WardrobeReadPiece(e,0);using var doc=JsonDocument.Parse(bytes);var root=doc.RootElement;
     if(root.GetProperty("hidden-parts").GetString()!=""||root.GetProperty("pins-count").GetInt32()<1||root.GetProperty("pins").EnumerateObject().Any(p=>p.Value.GetProperty("pin-to").GetString()!="neck"))throw new InvalidDataException("Only neck-pinned accessories without hidden body parts are enabled");
     if(e.path.Length!=0)throw new InvalidDataException("Only color-only simulated accessories are enabled");
     if(wardrobeAccessoryActive!=null){
       var active=wardrobeAccessoryActive;
       if(active.choice.parent!=e.parent||active.choice.geometry!=e.geometry){message="Remove the current simulated accessory first.";return;}
       if(!WardrobeAccessoryLayout(active,true,out _,out _,out var index))throw new InvalidOperationException("Accessory material not ready");
       WardrobeAccessoryColor(active,e,index);active.choice=e;wardrobeAccessoryChoice=e;WardrobeInvalidateAppearance();message=e.name+" applied live.";return;
     }
     var piece=WardrobeParseNative(bytes);
     var m=LocalCloth()??throw new InvalidOperationException("Native cloth not ready");
     if(m.ljx==null||m.ljx.Count!=2||m.lka==null||m.lka.Count!=2)throw new InvalidOperationException("Expected exactly two base garments");
     var top=m.ljx[0].lpb.lpy==1?m.ljx[0]:m.ljx[1];var pants=m.ljx[0].lpb.lpy==0?m.ljx[0]:m.ljx[1];
     if(top.lpb.lpy!=1||pants.lpb.lpy!=0||WardrobeValidateCloth(m,top.lpb)!=top.lpd.Length)throw new InvalidOperationException("Base cloth invalid");
     var before=WardrobeCloneEntries(WardrobeOutfitEntries(m));if(before.Count!=2)throw new InvalidOperationException("Expected two native outfit entries");
     var after=WardrobeCloneEntries(before);df? template=null;ef? skin=null;
     for(int i=0;i<before.Count;i++){var pair=before[i];if(pair.Item1?.lvv?.lpy==1){template=pair.Item1;skin=pair.Item2;}}
     if(template==null||skin==null)throw new InvalidOperationException("Base template unavailable");
     var model=WardrobeCopyModel(template,piece);model.lvg=e.parent;model.lvh=e.name;
     var trial=ClothManager.blc(model,out bool cached);
     if(trial==null||!WardrobePieceMatches(trial.lpb,piece)||trial.lpd==null||trial.lpd.Length<10||trial.lpd.Length>4000||trial.lpm==null||trial.lpm.Length<3||trial.lpm.Length%3!=0||trial.lpm.Length>24000)throw new InvalidOperationException("Accessory detached topology failed");
     for(int i=0;i<trial.lpm.Length;i++)if(trial.lpm[i]<0||trial.lpm[i]>=trial.lpd.Length)throw new InvalidOperationException("Accessory index invalid");
     if(m.llg.count+trial.lpd.Length>24000)throw new InvalidOperationException("Combined cloth exceeds budget");
     var pairNew=new OutfitPair();pairNew.Item1=model;pairNew.Item2=skin;WardrobeAddPair(after,pairNew);
     var s=new AccessoryClothState{manager=m,before=before,after=after,top=top.lpb,pants=pants.lpb,extra=piece,topCount=top.lpd.Length,pantsCount=pants.lpd.Length,extraCount=trial.lpd.Length,topArt=CaptureWardrobeArt(m,1),pantsArt=CaptureWardrobeArt(m,0),choice=e,frame=Time.frameCount,deadline=Time.realtimeSinceStartup+12};
     wardrobeAccessoryPending=s;
     L.LogInfo($"WARDROBE_ACCESSORY_BEGIN base={s.topCount+s.pantsCount} extra={s.extraCount} cached={cached}");
     m.bjy(after,true);message="Building simulated accessory...";
   }catch(Exception ex){L.LogWarning("WARDROBE_ACCESSORY_BEGIN_FAIL "+ex);if(wardrobeAccessoryPending!=null)WardrobeAccessoryRollback(wardrobeAccessoryPending);else message=ex.Message;}
 }
 static void WardrobeRemoveAccessory(){
   if(wardrobeAccessoryPending!=null||wardrobeAccessoryActive==null)return;
   var s=wardrobeAccessoryActive;
   try{
     if(s.manager!=LocalCloth()||!WardrobeAccessoryLayout(s,true,out int t,out int p,out _))throw new InvalidOperationException("Live accessory layout changed");
     s.topArt=CaptureWardrobeMaterialArt(s.manager.lka[t]);s.pantsArt=CaptureWardrobeMaterialArt(s.manager.lka[p]);s.remove=true;s.rollback=false;s.frame=Time.frameCount;s.deadline=Time.realtimeSinceStartup+12;
     wardrobeAccessoryPending=s;s.manager.bjy(s.before,true);message="Removing simulated accessory...";
   }catch(Exception ex){L.LogWarning("WARDROBE_ACCESSORY_REMOVE_FAIL "+ex);if(wardrobeAccessoryPending!=null)WardrobeAccessoryRollback(s);else message=ex.Message;}
 }
 static void WardrobeAccessoryRollback(AccessoryClothState s){
   s.rollback=true;s.frame=Time.frameCount;s.deadline=Time.realtimeSinceStartup+12;
   try{s.manager.bjy(s.remove?s.after:s.before,true);message="Restoring original cloth layout...";L.LogWarning("WARDROBE_ACCESSORY_ROLLBACK_BEGIN");}
   catch(Exception ex){wardrobeNativeFault=true;wardrobeAccessoryPending=null;message="Accessory rollback failed; close isolated game.";L.LogWarning("WARDROBE_ACCESSORY_ROLLBACK_FAIL "+ex);}
 }
 static void WardrobeAccessoryTick(){
   var s=wardrobeAccessoryPending;
   if(s==null){
     if(wardrobeAccessoryActive!=null&&(lastScene!=3||wardrobeAccessoryActive.manager!=LocalCloth())){wardrobeAccessoryActive=null;wardrobeAccessoryChoice=null;WardrobeInvalidateAppearance();}
     return;
   }
   try{
     if(lastScene!=3||s.manager!=LocalCloth()){wardrobeAccessoryPending=null;wardrobeAccessoryActive=null;wardrobeAccessoryChoice=null;wardrobeNativeFault=true;message="Rider changed during accessory rebuild.";return;}
     if(Time.frameCount-s.frame<3)return;
     bool include=s.remove==s.rollback;
     if(WardrobeAccessoryLayout(s,include,out int t,out int p,out int a)&&WardrobeAccessoryParticles(s.manager)){
       RestoreWardrobeMaterialArt(s.manager.lka[t],s.topArt);RestoreWardrobeMaterialArt(s.manager.lka[p],s.pantsArt);
       if(include)WardrobeAccessoryColor(s,s.choice,a);
       wardrobeAccessoryPending=null;wardrobeAccessoryActive=include?s:null;wardrobeAccessoryChoice=include?s.choice:null;
       if(clothArt!=null)clothArt.mat=s.manager.lka[t];
       L.LogInfo($"WARDROBE_ACCESSORY_{(s.rollback?"ROLLBACK_OK":include?"EQUIP_OK":"REMOVE_OK")} pid={Environment.ProcessId} top={s.topCount} pants={s.pantsCount} extra={(include?s.extraCount:0)}");
       message=s.rollback?"Previous outfit restored.":include?s.choice.name+" equipped live.":"Simulated accessory removed.";
       WardrobeInvalidateAppearance();if(open)Refresh();return;
     }
     if(Time.realtimeSinceStartup>s.deadline)throw new InvalidOperationException("Accessory layout did not settle");
   }catch(Exception ex){L.LogWarning("WARDROBE_ACCESSORY_VERIFY_FAIL "+ex.Message);if(!s.rollback)WardrobeAccessoryRollback(s);else{wardrobeNativeFault=true;wardrobeAccessoryPending=null;message="Accessory rollback not verified; close isolated game.";}}
 }
}
