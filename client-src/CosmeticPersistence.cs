using UnityEngine;
public sealed partial class MenuPlugin {
 static Dictionary<string,SavedCosmetic>? savedCosmetics;
 static readonly Dictionary<string,int> cosmeticAttempts=new();
 static readonly Dictionary<string,float> cosmeticRetryAt=new();
 static float cosmeticRestoreStarted;
 static bool cosmeticRestoreReported;
 static int CosmeticPriority(string slot)=>slot switch{"top"=>0,"pants"=>1,"helmet"=>2,"goggles"=>3,"mittens"=>4,"boots"=>5,"accessory"=>6,_=>7};
 static void RestartCosmeticQueue(){
   cosmeticAttempts.Clear();cosmeticRetryAt.Clear();cosmeticRestoreStarted=Time.realtimeSinceStartup;cosmeticRestoreReported=false;
 }
 static bool cosmeticRestoring,cosmeticSaveBlocked;
 static float cosmeticRestoreAt;
 static int cosmeticScene=-99,cosmeticRider;
 static string CosmeticFile=>Path.Combine(Root,"saved-cosmetics.json");
 static void LoadCosmeticChoices(){
   if(savedCosmetics!=null)return;
   try{savedCosmetics=CosmeticSaveStore.Read(CosmeticFile);}
   catch(Exception ex){savedCosmetics=new();cosmeticSaveBlocked=true;L.LogWarning("COSMETIC_SAVE_UNREADABLE "+ex.GetType().Name);}
 }
 static void CommitCosmetics(Dictionary<string,SavedCosmetic> next){
   if(cosmeticSaveBlocked){message="Cosmetic save unreadable; existing file preserved.";return;}
   CosmeticSaveStore.Write(CosmeticFile,next);savedCosmetics=next;
 }
 static void SaveCosmetic(Entry e){
   if(cosmeticRestoring||clothReapplying||e.id<=0)return;
   LoadCosmeticChoices();
   try{
     var rec=new SavedCosmetic{id=e.id,slot=e.slot,name=e.name,parent=e.parent,kind=e.kind,compatibility=e.compatibility,choice=e.choice,
       texture=CosmeticSaveStore.Hash(e.path,32*1024*1024),geometry=CosmeticSaveStore.Hash(e.geometry,RigidCacheLimit)};
     string key=e.compatibility=="rigid"?RigidKey(e):e.slot;var next=new Dictionary<string,SavedCosmetic>(savedCosmetics!){[key]=rec};if(key!=e.slot&&next.TryGetValue(e.slot,out var legacy)&&legacy.parent==e.parent)next.Remove(e.slot);
     CommitCosmetics(next);cosmeticAttempts[key]=-1;cosmeticRetryAt.Remove(key);mpNextLook=0;mpRigidCaptureAt=0;
     if(!cosmeticSaveBlocked)L.LogInfo("COSMETIC_SAVED "+e.slot+" "+e.name);
   }catch(Exception ex){message="Equipped, but could not save cosmetic.";L.LogWarning("COSMETIC_SAVE_FAILED "+e.slot+" "+ex.GetType().Name+" "+ex.Message);}
 }
 static void ForgetCosmetic(string slot){
   LoadCosmeticChoices();if(!savedCosmetics!.ContainsKey(slot))return;
   try{var next=new Dictionary<string,SavedCosmetic>(savedCosmetics);next.Remove(slot);CommitCosmetics(next);cosmeticAttempts.Remove(slot);cosmeticRetryAt.Remove(slot);mpNextLook=0;mpRigidCaptureAt=0;L.LogInfo("COSMETIC_FORGOTTEN "+slot);}
   catch(Exception ex){L.LogWarning("COSMETIC_RESET_SAVE_FAILED "+ex.GetType().Name);}
 }
 static void ResetSavedCosmetic(string slot){if(WardrobeHasNative(slot)){WardrobeReturnNative(null,slot);return;}if(slot=="accessory"&&wardrobeAccessoryActive!=null){WardrobeRemoveAccessory();return;}ResetSkin(slot);if(slot=="accessory"){LoadCosmeticChoices();foreach(var key in savedCosmetics!.Keys.Where(k=>k==slot||k.StartsWith("accessory:",StringComparison.Ordinal)).ToArray())ForgetCosmetic(key);}else ForgetCosmetic(slot);}
 static void ResetSavedCosmetics(){
   if(wardrobeAccessoryActive!=null){WardrobeRemoveAccessory();return;}
   if(wardrobeNativeChoices.Count>0){WardrobeReturnNative(null,wardrobeNativeChoices.Keys.First());return;}
   ResetSkins();LoadCosmeticChoices();
   try{CommitCosmetics(new());RestartCosmeticQueue();mpNextLook=0;mpRigidCaptureAt=0;}
   catch(Exception ex){L.LogWarning("COSMETIC_RESET_SAVE_FAILED "+ex.GetType().Name);}
 }
 static Entry? FindSavedCosmetic(SavedCosmetic rec){
   foreach(var e in entries.Where(e=>e.id==rec.id&&e.slot==rec.slot&&e.name==rec.name&&e.parent==rec.parent&&e.kind==rec.kind&&(e.compatibility==rec.compatibility&&e.choice==rec.choice||rec.slot=="pants"&&rec.compatibility=="live"&&e.compatibility=="cloth-skin"&&e.parent.Equals("Pants",StringComparison.OrdinalIgnoreCase)))){
     try{if(CosmeticSaveStore.Hash(e.path,32*1024*1024)==rec.texture&&CosmeticSaveStore.Hash(e.geometry,RigidCacheLimit)==rec.geometry)return e;}catch{}
   }
   return null;
 }
 static bool CosmeticIsActive(Entry e)=>e.compatibility=="rigid"?rigidActive.TryGetValue(RigidKey(e),out var r)&&r.root!=null&&r.entry.name==e.name&&r.entry.geometry==e.geometry&&r.entry.path==e.path:session.TryGetValue(e.slot,out var s)&&s.id==e.id&&s.name==e.name&&s.path==e.path&&s.choice==e.choice;
 static void CosmeticRestoreTick(){
   LoadCosmeticChoices();
   if(lastScene!=cosmeticScene){if(cosmeticScene==3&&lastScene!=3)ResetSkins();cosmeticScene=lastScene;cosmeticRider=0;RestartCosmeticQueue();cosmeticRestoreAt=Time.realtimeSinceStartup+.25f;}
   if(lastScene!=3||savedCosmetics!.Count==0||Time.realtimeSinceStartup<cosmeticRestoreAt)return;
   cosmeticRestoreAt=Time.realtimeSinceStartup+.08f;
   var rider=MpFindRider();if(rider==null)return;
   if(rider.GetInstanceID()!=cosmeticRider){cosmeticRider=rider.GetInstanceID();RestartCosmeticQueue();}
   foreach(var saved in savedCosmetics.OrderBy(r=>CosmeticPriority(r.Value.slot)).ToArray()){var rec=saved.Value;string restoreKey=saved.Key;
     if(cosmeticAttempts.TryGetValue(restoreKey,out int tries)&&tries>=8)continue;
     // Once restored, avoid hashing textures every frame. Rigid previews can
     // disappear on a rider change, which resets the attempt tracking above.
     if(tries<0)continue;
     if(cosmeticRetryAt.TryGetValue(restoreKey,out var retry)&&Time.realtimeSinceStartup<retry)continue;
     var e=FindSavedCosmetic(rec);
     if(e==null){cosmeticAttempts[restoreKey]=8;L.LogWarning("COSMETIC_RESTORE_UNAVAILABLE "+rec.slot);continue;}
     if((e.compatibility=="cloth-skin"||e.compatibility=="cloth-model")&&!SameNativeCloth(e)){cosmeticAttempts[restoreKey]=8;L.LogInfo("COSMETIC_RESTORE_PARENT_CHANGED "+rec.slot);continue;}
     if(e.compatibility=="rigid"&&mpTask!=null&&!mpTask.IsCompleted&&!mpRigidCapable)continue;
     if(e.compatibility=="cloth-model"||e.compatibility=="cloth-skin"){
       var manager=LocalCloth();
       if(manager==null||manager.ljx==null||manager.lka==null||manager.ljx.Count==0||manager.ljx.Count!=manager.lka.Count){
         cosmeticRetryAt[restoreKey]=Time.realtimeSinceStartup+.5f;continue;
       }
     }
     cosmeticRestoring=true;
     try{
       if(!CosmeticIsActive(e)){if(e.compatibility=="rigid")ApplyRigid(e);else if(e.compatibility=="cloth-model"||e.compatibility=="cloth-skin")ApplyClothSkin(e);else ApplySkin(e);}
       if(CosmeticIsActive(e)){cosmeticAttempts[restoreKey]=-1;mpNextLook=0;mpRigidCaptureAt=0;L.LogInfo("COSMETIC_RESTORED "+rec.slot+" "+rec.name);}
       else cosmeticAttempts[restoreKey]=tries+1;
     }catch(Exception ex){cosmeticAttempts[restoreKey]=tries+1;L.LogWarning("COSMETIC_RESTORE_FAILED "+rec.slot+" "+ex.GetType().Name);}
     finally{
       cosmeticRestoring=false;
       cosmeticRetryAt[restoreKey]=Time.realtimeSinceStartup+1;
       // One costly load per tick, with time measured after decoding.
       cosmeticRestoreAt=Time.realtimeSinceStartup+.08f;
     }
     break; // let the game render between texture loads
   }
   if(!cosmeticRestoreReported&&savedCosmetics.Keys.All(k=>cosmeticAttempts.TryGetValue(k,out var n)&&(n<0||n>=8))){
     cosmeticRestoreReported=true;
     int restored=savedCosmetics.Keys.Count(k=>cosmeticAttempts.TryGetValue(k,out var n)&&n<0);
     L.LogInfo($"COSMETIC_RESTORE_BATCH restored={restored}/{savedCosmetics.Count} elapsed={Time.realtimeSinceStartup-cosmeticRestoreStarted:F2}s");
   }
   if(cosmeticRestoreReported)cosmeticRestoreAt=Time.realtimeSinceStartup+.5f;
 }
}
