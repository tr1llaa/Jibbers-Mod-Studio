extern alias maptools;
using UnityEngine;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Security.Cryptography;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using OutfitEntries=Il2CppSystem.Collections.Generic.List<Il2CppSystem.ValueTuple<df,ef>>;
using OutfitPair=Il2CppSystem.ValueTuple<df,ef>;

// Experimental native transaction, gated to an isolated profile.
// No writes to loaded assets, no modification of shared stock df objects.
public sealed partial class MenuPlugin {
 sealed class WardrobeChange {
   public ClothManager Manager=null!;
   public OutfitEntries Before=null!,After=null!;
   public cd Original=null!,Candidate=null!;
   public Entry Selection=null!;
   public Entry? PriorChoice;
   public int OldVertices,ExpectedVertices,Frame;public float SettleAt;public MpClothSnapshot? BeforeShape;
   public float Deadline;public ClothSimState OriginalMode;
   public bool Rollback,ReturnToBaseline,NativeSettleTried;public int ShapePasses;public WardrobeArt? PantsArt,TopArt;
 }
 static WardrobeChange? wardrobeChange;
 static Entry? wardrobeNativeChoice;
 static ClothManager? wardrobeNativeManager;
 static bool wardrobeNativeFault;
 static ClothManager? wardrobeBaselineManager;
 static OutfitEntries? wardrobeBaselineEntries,wardrobeCommittedEntries;
 static WardrobeArt? wardrobeBaselineArt;
 static cd? wardrobeBaselinePiece;
 static string wardrobeBaselineParent="";
 static int wardrobeBaselineVertices;
 static bool WardrobeTransactionPending=>wardrobeChange!=null||wardrobeAccessoryPending!=null;
 static void WardrobeToggleNative(){
   if(WardrobeTransactionPending||wardrobeNativeChoice!=null){message="Restore your starting garment before changing this setting.";return;}
   var home=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME");if(string.IsNullOrEmpty(home)){message="Profile unavailable.";return;}
   var marker=Path.Combine(home,"work","enable-native-wardrobe-dev");
   if(File.Exists(marker)){File.Delete(marker);message="Experimental live garment switching disabled.";}else{Directory.CreateDirectory(Path.GetDirectoryName(marker)!);File.WriteAllText(marker,"1");message="Experimental live garment switching enabled. Multiplayer appearance is not fully validated.";}
 }
 static bool WardrobeNativeEnabled(){
   var home=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME");
   return !string.IsNullOrEmpty(home)&&File.Exists(Path.Combine(home,"work","enable-native-wardrobe-dev"));
 }
 static string WardrobeNativeParent()=>wardrobeNativeManager!=null&&wardrobeNativeManager==LocalCloth()&&wardrobeNativeChoice!=null?wardrobeNativeChoice.parent:
     installed.TryGetValue("top",out var rec)&&rec.TryGetProperty("cloth_parent",out var p)?p.GetString()??"TShirt":"TShirt";
 static byte[] WardrobeReadPiece(Entry e,int? accessoryLayer=null){
   if(e.slot!=(accessoryLayer.HasValue?"accessory":"top")||e.id<=0||!Guid.TryParse(e.parent,out _)||e.choice.Length!=64||!MpDigest(e.choice))
     throw new InvalidDataException("Invalid garment identity");
   var path=Path.GetFullPath(e.geometry);var root=Path.GetFullPath(Path.Combine(Root,"cloth-models"))+Path.DirectorySeparatorChar;
   if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase)||!File.Exists(path)||new FileInfo(path).Length>1024*1024||
      (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Verified garment definition unavailable");
   var bytes=File.ReadAllBytes(path);string digest=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
   if(Path.GetFileNameWithoutExtension(path)!=digest)throw new InvalidDataException("Garment checksum mismatch");
   using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=20});var j=doc.RootElement;WardrobeValidateJson(j);
   if(j.GetProperty("layer").GetInt32()!=(accessoryLayer??1))throw new InvalidDataException("Incorrect native cloth layer");
   foreach(var pair in new[]{("panels",16),("seams",64),("pins",64),("angle-pins",64)}){
     int n=j.GetProperty(pair.Item1+"-count").GetInt32();
     var items=j.GetProperty(pair.Item1);
     if(n<0||n>pair.Item2||items.ValueKind!=JsonValueKind.Object||items.EnumerateObject().Count()!=n||pair.Item1=="panels"&&n==0)
       throw new InvalidDataException("Invalid garment "+pair.Item1);
     for(int i=0;i<n;i++)if(!items.TryGetProperty("item-"+i,out _))throw new InvalidDataException("Invalid garment item");
   }
   foreach(var key in new[]{"size-x","size-y","mask-step"}){
     float n=j.GetProperty(key).GetSingle();if(!float.IsFinite(n)||n<=0||n>4||key=="mask-step"&&n<.006f)throw new InvalidDataException("Invalid cloth dimensions");
   }
   return bytes;
 }
 static void WardrobeValidateJson(JsonElement node){
   switch(node.ValueKind){
     case JsonValueKind.Object: var keys=new HashSet<string>();foreach(var field in node.EnumerateObject()){if(keys.Count>=16000||!keys.Add(field.Name)||field.Name.Length>8192)throw new InvalidDataException("Invalid garment object");WardrobeValidateJson(field.Value);}break;
     case JsonValueKind.Array: if(node.GetArrayLength()>16000)throw new InvalidDataException("Oversized garment array");foreach(var value in node.EnumerateArray())WardrobeValidateJson(value);break;
     case JsonValueKind.Number: if(!node.TryGetDouble(out var number)||!double.IsFinite(number)||Math.Abs(number)>1000000)throw new InvalidDataException("Invalid garment number");break;
     case JsonValueKind.String: if((node.GetString()?.Length??0)>8192)throw new InvalidDataException("Oversized garment string");break;
   }
 }
 static cd WardrobeParseNative(byte[] bytes){
   var json=System.Text.Encoding.UTF8.GetString(bytes);
   using var expected=JsonDocument.Parse(bytes);
   var reader=new maptools::JsonSerializer();
   reader.isWriting=false;reader.mainObject=JObject.Parse(json);
   reader.blockStack=new Il2CppSystem.Collections.Generic.Stack<JObject>();reader.blockStack.Push(reader.mainObject);
   if(!reader.IsReader)throw new InvalidOperationException("Native serializer not in read mode");
   var piece=new cd();piece.Serialize(reader.Cast<maptools::ISerializer>());
   if(piece.lpy!=expected.RootElement.GetProperty("layer").GetInt32()||piece.lqb==null||piece.lqb.Count!=expected.RootElement.GetProperty("panels-count").GetInt32()||
      Math.Abs(piece.lpw.x-expected.RootElement.GetProperty("size-x").GetSingle())>.001||
      Math.Abs(piece.lpw.y-expected.RootElement.GetProperty("size-y").GetSingle())>.001)
     throw new InvalidOperationException("Native garment parse mismatch");
   L.LogInfo($"WARDROBE_NATIVE_PARSE_OK panels={piece.lqb.Count} size={piece.lpw} layer={piece.lpy}");
   return piece;
 }
 static df WardrobeCopyModel(df original,cd piece){
   return new df{lvg=original.lvg,lvh=original.lvh,version=original.version,lvi=original.lvi,lvj=original.lvj,lvk=original.lvk,
     lvl=original.lvl,lvm=original.lvm,lvn=original.lvn,lvo=original.lvo,lvp=original.lvp,lvq=original.lvq,lvr=original.lvr,
     lvs=original.lvs,lvt=original.lvt,lvu=original.lvu,lvv=piece,lvw=original.lvw,lvx=original.lvx,lvy=original.lvy,lvz=original.lvz,lwa=original.lwa};
 }
 sealed class WardrobeArt {
   public Dictionary<string,Texture?> textures=new();public Dictionary<string,Color> colors=new();public Dictionary<string,float> floats=new();
 }
 static WardrobeArt CaptureWardrobeArt(ClothManager m,int layer){
   return CaptureWardrobeMaterialArt(WardrobeMaterial(m,layer));}
 static WardrobeArt CaptureWardrobeMaterialArt(Material mat){var a=new WardrobeArt();
   foreach(var k in new[]{"_BaseMap","_MainTex","_NormalMap","_BumpMap","_MaskMap","_MetallicGlossMap"})if(mat.HasProperty(k))a.textures[k]=mat.GetTexture(k);
   foreach(var k in new[]{"_BaseColor","_Color"})if(mat.HasProperty(k))a.colors[k]=mat.GetColor(k);
   foreach(var k in new[]{"_Smoothness","_Metallic","_Roughness"})if(mat.HasProperty(k))a.floats[k]=mat.GetFloat(k);
   return a;
 }
 static Material WardrobeMaterial(ClothManager m,int layer){Material? result=null;for(int i=0;i<m.ljx.Count;i++)if(m.ljx[i]?.lpb?.lpy==layer){if(result!=null)throw new InvalidOperationException("Ambiguous cloth material");result=m.lka[i];}return result??throw new InvalidOperationException("Missing cloth material");}
 static void RestoreWardrobeArt(ClothManager m,int layer,WardrobeArt? a){
   if(a==null)return;RestoreWardrobeMaterialArt(WardrobeMaterial(m,layer),a);L.LogInfo($"WARDROBE_ART_RESTORE layer={layer}");}
 static void RestoreWardrobeMaterialArt(Material mat,WardrobeArt a){
   foreach(var p in a.textures)if(mat.HasProperty(p.Key))mat.SetTexture(p.Key,p.Value);
   foreach(var p in a.colors)if(mat.HasProperty(p.Key))mat.SetColor(p.Key,p.Value);
   foreach(var p in a.floats)if(mat.HasProperty(p.Key))mat.SetFloat(p.Key,p.Value);

 }
 static OutfitEntries WardrobeOutfitEntries(ClothManager m){
   if(wardrobeNativeManager==m&&wardrobeCommittedEntries!=null)return wardrobeCommittedEntries;
   L.LogInfo($"WARDROBE_OUTFIT_SOURCE lkq={m.lkq?.Count} outfit={m.lki!=null} current={m.lkj!=null}");
   var result=m.lkq; if(result==null||result.Count==0){if(m.lki==null)throw new InvalidOperationException("Native outfit unavailable");result=m.bju(m.lki);L.LogInfo("WARDROBE_OUTFIT_RESOLVED count="+result?.Count);}
   if(result==null||result.Count<1||result.Count>16)throw new InvalidOperationException("Native outfit entries unavailable");return result;
 }
 static OutfitEntries WardrobeCloneEntries(OutfitEntries source){
   var copy=new OutfitEntries();for(int i=0;i<source.Count;i++)WardrobeAddPair(copy,source[i]);return copy;
 }
 static unsafe void WardrobeAddPair(OutfitEntries list,OutfitPair pair){
   var cls=IL2CPP.il2cpp_object_get_class(pair.Pointer);if(cls!=Il2CppClassPointerStore<OutfitPair>.NativeClassPtr||!IL2CPP.il2cpp_class_is_valuetype(cls))throw new InvalidOperationException("Invalid native outfit tuple");
   var method=IL2CPP.il2cpp_class_get_method_from_name(IL2CPP.il2cpp_object_get_class(list.Pointer),"Add",1);if(method==IntPtr.Zero)throw new InvalidOperationException("Native list Add unavailable");
   var data=IL2CPP.il2cpp_object_unbox(pair.Pointer);if(data==IntPtr.Zero)throw new InvalidOperationException("Outfit tuple not boxed");int before=list.Count;
   void** args=stackalloc void*[1];args[0]=(void*)data;IntPtr error=IntPtr.Zero;IL2CPP.il2cpp_runtime_invoke(method,list.Pointer,args,ref error);Il2CppException.RaiseExceptionIfNecessary(error);
   if(list.Count!=before+1||list[before].Item1!=pair.Item1||list[before].Item2!=pair.Item2)throw new InvalidOperationException("Native outfit tuple copy failed verification");
 }
 static bool WardrobePieceMatches(cd? a,cd? b){return a!=null&&b!=null&&a.lpy==b.lpy&&Vector2.Distance(a.lpw,b.lpw)<.0001f&&Math.Abs(a.lpx-b.lpx)<.00001f&&a.lqb!=null&&b.lqb!=null&&a.lqb.Count==b.lqb.Count&&a.lqc?.Count==b.lqc?.Count&&a.lqd?.Count==b.lqd?.Count&&a.lqe?.Count==b.lqe?.Count;}
 static int WardrobeValidateCloth(ClothManager manager,cd expected){
   if(manager==null||manager.ljx==null||manager.lka==null||manager.ljx.Count!=manager.lka.Count||manager.llg==null)return 0;
   int total=0,upper=0;
   foreach(var cloth in manager.ljx){
     if(cloth==null||cloth.lpb==null||cloth.lpd==null||cloth.lpm==null||cloth.lpk==null||cloth.lpd.Length!=cloth.lpk.Length)return 0;
     total+=cloth.lpd.Length;
     if(cloth.lpb.lpy==1){if(!WardrobePieceMatches(cloth.lpb,expected)||upper!=0)return 0;upper=cloth.lpd.Length;}
   }
   return upper>=10&&total==manager.llg.count&&manager.llg.stride==48?upper:0;
 }
 static void WardrobeBeginNative(Entry selection){
   if(wardrobeAccessoryActive!=null||wardrobeAccessoryPending!=null){message="Remove the simulated accessory before changing top geometry (development).";return;}
   if(!WardrobeNativeEnabled()||wardrobeNativeFault){message="Native live garment rebuild is not enabled in this profile.";return;}
   if(wardrobeChange!=null){message="A garment change is already in progress.";return;}
   if(mpTask!=null&&!mpTask.IsCompleted&&mpClothSession==null){message="This room has not negotiated garment geometry sync.";return;}
   if(wardrobeNativeChoice!=null&&selection.geometry.Length==0&&string.Equals(selection.parent,wardrobeBaselineParent,StringComparison.OrdinalIgnoreCase)){WardrobeReturnNative(selection);return;}
   try{
     var e=selection.kind=="model"?entries.FirstOrDefault(x=>x.kind=="skin"&&x.slot==selection.slot&&x.parent==selection.parent&&x.geometry==selection.geometry)??selection:selection;
     var bytes=WardrobeReadPiece(e);var piece=WardrobeParseNative(bytes);
     var m=LocalCloth()??throw new InvalidOperationException("Native cloth manager not ready");
     var outfit=WardrobeOutfitEntries(m);if(m.ljx==null)throw new InvalidOperationException("Native cloth items unavailable");
     var upperList=new List<cc>();foreach(var x in m.ljx)if(x!=null&&x.lpb!=null&&x.lpb.lpy==1)upperList.Add(x);var upper=upperList.ToArray();
     if(upper.Length!=1)throw new InvalidOperationException("Could not uniquely bind current top");
     var old=upper[0].lpb;int oldVertices=WardrobeValidateCloth(m,old);if(oldVertices==0)throw new InvalidOperationException("Original cloth layout not ready");
     for(int i=0;i<outfit.Count;i++){var p=outfit[i];L.LogInfo($"WARDROBE_OUTFIT_RAW i={i} model={p.Item1?.lvg} name={p.Item1?.lvh} layer={p.Item1?.lvv?.lpy} entry={p.Item2?.lzc}");}var originals=WardrobeCloneEntries(outfit);var candidate=new OutfitEntries();int count=0;int expectedVertices=0;
     for(int pairIndex=0;pairIndex<originals.Count;pairIndex++){var pair=originals[pairIndex];
       L.LogInfo($"WARDROBE_OUTFIT_PAIR df={pair.Item1!=null} ef={pair.Item2!=null} id={pair.Item1?.lvg} name={pair.Item1?.lvh} piece={pair.Item1?.lvv!=null} layer={pair.Item1?.lvv?.lpy} efid={pair.Item2?.lzc} efskin={pair.Item2?.lzd}");
       if(pair.Item1!=null&&pair.Item1.lvv!=null&&pair.Item1.lvv.lpy==1){
         if(!WardrobePieceMatches(pair.Item1.lvv,old))throw new InvalidOperationException("Native outfit/top binding differs");
         var model=WardrobeCopyModel(pair.Item1,piece);model.lvg=e.parent;model.lvh=e.name;
         var trial=ClothManager.blc(model,out bool cached);L.LogInfo($"WARDROBE_DETACHED cached={cached} exists={trial!=null} exact={trial?.lpb==piece} verts={trial?.lpd?.Length} indices={trial?.lpm?.Length} matches={WardrobePieceMatches(trial?.lpb,piece)} size={trial?.lpb?.lpw} panels={trial?.lpb?.lqb?.Count}");
         if(trial==null||!WardrobePieceMatches(trial.lpb,piece)||trial.lpd==null||trial.lpd.Length<10||trial.lpd.Length>12000||
            trial.lpm==null||trial.lpm.Length<3||trial.lpm.Length%3!=0)throw new InvalidOperationException("Detached native cloth topology build failed");
         for(int i=0;i<trial.lpm.Length;i++)if(trial.lpm[i]<0||trial.lpm[i]>=trial.lpd.Length)throw new InvalidOperationException("Detached native index outside garment");
         expectedVertices=trial.lpd.Length;var replacement=new OutfitPair();replacement.Item1=model;replacement.Item2=pair.Item2??throw new InvalidOperationException("Missing native outfit skin entry");WardrobeAddPair(candidate,replacement);count++;
       }else WardrobeAddPair(candidate,pair);
     }
     if(count!=1)throw new InvalidOperationException("Native outfit has no unique top entry");
     var beforeShape=MpCaptureStitchedCloth(MpFindRider()??throw new InvalidOperationException("Rider missing before rebuild"));WardrobeLogShape(beforeShape,"BEFORE");
     if(wardrobeBaselineManager!=m){wardrobeBaselineShape=beforeShape;wardrobeBaselineManager=m;wardrobeBaselineEntries=originals;wardrobeBaselinePiece=old;wardrobeBaselineParent=NativeTopParent();wardrobeBaselineVertices=oldVertices;wardrobeBaselineArt=CaptureWardrobeArt(m,1);}
     wardrobeChange=new WardrobeChange{Manager=m,Before=originals,After=candidate,Original=old,Candidate=piece,Selection=e,PriorChoice=clothSessionChoice,OriginalMode=m.ljv,BeforeShape=beforeShape,SettleAt=Time.realtimeSinceStartup+.8f,OldVertices=oldVertices,ExpectedVertices=expectedVertices,PantsArt=CaptureWardrobeArt(m,0),TopArt=CaptureWardrobeArt(m,1),Frame=Time.frameCount,Deadline=Time.realtimeSinceStartup+12};
     L.LogInfo($"WARDROBE_NATIVE_REBUILD_BEGIN old={oldVertices} candidate={expectedVertices}");
     WardrobeRebuild(m,candidate);
     message="Rebuilding native garment...";
   }catch(Exception ex){
     L.LogWarning("WARDROBE_NATIVE_BEGIN_FAIL "+ex);
     if(wardrobeChange!=null)WardrobeRollback(wardrobeChange);
     else message="Garment not changed: "+ex.Message;
   }
 }
 static void WardrobeReturnNative(Entry? selected=null){
   if(wardrobeAccessoryActive!=null||wardrobeAccessoryPending!=null){message="Remove the simulated accessory first.";return;}
   if(!WardrobeNativeEnabled()||wardrobeNativeFault||wardrobeChange!=null||wardrobeNativeChoice==null){message="No live garment to restore.";return;}
   if(mpTask!=null&&!mpTask.IsCompleted&&mpClothSession==null){message="This room has not negotiated garment geometry sync.";return;}
   try{
     var m=LocalCloth();if(m==null||m!=wardrobeBaselineManager||wardrobeBaselineEntries==null||wardrobeBaselinePiece==null)throw new InvalidOperationException("Original garment no longer available");
     cd? prior=null;foreach(var x in m.ljx)if(x!=null&&x.lpb!=null&&x.lpb.lpy==1){if(prior!=null)throw new InvalidOperationException("Ambiguous top");prior=x.lpb;}
     if(prior==null)throw new InvalidOperationException("Current top unavailable");int n=WardrobeValidateCloth(m,prior);if(n==0)throw new InvalidOperationException("Current garment invalid");
     var before=WardrobeCloneEntries(WardrobeOutfitEntries(m));var after=WardrobeCloneEntries(wardrobeBaselineEntries);
     var beforeShape=MpCaptureStitchedCloth(MpFindRider()??throw new InvalidOperationException("Rider missing before restore"));WardrobeLogShape(beforeShape,"BEFORE_RESTORE");
     wardrobeChange=new WardrobeChange{Manager=m,Before=before,After=after,Original=prior,Candidate=wardrobeBaselinePiece,Selection=selected??new Entry{kind="stock",slot="top",parent=wardrobeBaselineParent,name="Starting garment"},PriorChoice=clothSessionChoice,OriginalMode=m.ljv,BeforeShape=beforeShape,SettleAt=Time.realtimeSinceStartup+.8f,OldVertices=n,ExpectedVertices=wardrobeBaselineVertices,PantsArt=CaptureWardrobeArt(m,0),TopArt=CaptureWardrobeArt(m,1),Frame=Time.frameCount,Deadline=Time.realtimeSinceStartup+12,ReturnToBaseline=true};
     WardrobeRebuild(m,after);message="Restoring starting garment...";
   }catch(Exception ex){L.LogWarning("WARDROBE_NATIVE_RETURN_FAIL "+ex.Message);if(wardrobeChange!=null)WardrobeRollback(wardrobeChange);else message=ex.Message;}
 }
 static void WardrobeRebuild(ClothManager manager,OutfitEntries entries){
   var home=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME");bool alternate=!string.IsNullOrEmpty(home)&&File.Exists(Path.Combine(home,"work","diagnose-native-cloth-rebuild-false"));
   L.LogInfo($"WARDROBE_REBUILD_MODE before={manager.ljv} flag={!alternate}");manager.bjy(entries,!alternate);L.LogInfo($"WARDROBE_REBUILD_MODE after={manager.ljv}");
 }
 static void WardrobeRollback(WardrobeChange state){
   state.Rollback=true;state.NativeSettleTried=false;state.ShapePasses=0;state.Frame=Time.frameCount;state.SettleAt=Time.realtimeSinceStartup+.8f;state.Deadline=Time.realtimeSinceStartup+12;
   try{WardrobeRebuild(state.Manager,state.Before);message="Restoring previous garment...";L.LogWarning("WARDROBE_NATIVE_ROLLBACK_BEGIN");}
   catch(Exception ex){wardrobeNativeFault=true;wardrobeChange=null;message="Native rollback failed. Close the isolated game.";L.LogWarning("WARDROBE_NATIVE_ROLLBACK_FAIL "+ex);}
 }
 static void WardrobeInvalidateAppearance(){
   wardrobeKey="";mpGarmentNext=0;mpNextLook=0;mpRigidCaptureAt=0;mpRigRescan=0;
   mpClothLocalKey=null;mpClothCaptureAt=Time.realtimeSinceStartup+.5f;
 }
 static void WardrobeNativeTick(){
   WardrobeAccessoryTick();if(wardrobeAccessoryPending!=null)return;
   var state=wardrobeChange;
   if(state==null){
     if(wardrobeNativeManager!=null&&(lastScene!=3||wardrobeNativeManager!=LocalCloth())){
       wardrobeNativeManager=null;wardrobeNativeChoice=null;wardrobeBaselineManager=null;wardrobeBaselineEntries=null;wardrobeBaselinePiece=null;wardrobeCommittedEntries=null;wardrobeBaselineArt=null;wardrobeBaselineShape=null;WardrobeInvalidateAppearance();
     }
     return;
   }
   try{
     if(lastScene!=3||state.Manager==null||state.Manager!=LocalCloth()){wardrobeChange=null;wardrobeNativeFault=true;message="Rider changed during garment rebuild. Close this isolated game.";L.LogWarning("WARDROBE_NATIVE_RIDER_CHANGED");return;}
     if(Time.frameCount-state.Frame<3||Time.realtimeSinceStartup<state.SettleAt)return;
     int n=WardrobeValidateCloth(state.Manager,state.Rollback?state.Original:state.Candidate);
     if(n==(state.Rollback?state.OldVertices:state.ExpectedVertices)){
       // Native Settle is not yet verified in gameplay. Enable only for isolated diagnostic runs.
       var home=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME");
       if(!state.NativeSettleTried&&!string.IsNullOrEmpty(home)&&File.Exists(Path.Combine(home,"work","diagnose-native-cloth-settle"))){
         state.NativeSettleTried=true;
         var initial=state.Manager.ljv;
         if(initial!=ClothSimState.Running)throw new InvalidOperationException("Native cloth not running before settle");
         var timer=System.Diagnostics.Stopwatch.StartNew();
         state.Manager.Settle();
         L.LogInfo($"WARDROBE_NATIVE_SETTLE_DIAGNOSTIC before={initial} after={state.Manager.ljv} ms={timer.ElapsedMilliseconds}");
         if(state.Manager.ljv!=initial)throw new InvalidOperationException("Native Settle changed simulation state");
         state.SettleAt=Time.realtimeSinceStartup+.8f;return;
       }
       RestoreWardrobeArt(state.Manager,0,state.PantsArt);
       if(state.Rollback)RestoreWardrobeArt(state.Manager,1,state.TopArt);else if(state.ReturnToBaseline)RestoreWardrobeArt(state.Manager,1,wardrobeBaselineArt);
       var hips=MpFindRider()??throw new InvalidOperationException("Rider missing during verification");
       var snapshot=MpCaptureStitchedCloth(hips);var top=snapshot.pieces.SingleOrDefault(x=>x.layer==1);
       if(top==null||top.vertices.Length!=n)throw new InvalidOperationException("Live geometry snapshot differs from candidate");
       WardrobeLogShape(snapshot,state.Rollback?"ROLLBACK":"AFTER");
       if(state.BeforeShape==null)throw new InvalidOperationException("Missing pre-rebuild cloth shape");
       WardrobeAuditShape(state.BeforeShape,snapshot,0);
       if(wardrobeBaselineShape!=null&&!ReferenceEquals(wardrobeBaselineShape,state.BeforeShape))WardrobeAuditShape(wardrobeBaselineShape,snapshot,0);
       if(state.Rollback)WardrobeAuditShape(state.BeforeShape,snapshot,1);
       else if(state.ReturnToBaseline&&wardrobeBaselineShape!=null)WardrobeAuditShape(wardrobeBaselineShape,snapshot,1);
       if(state.Manager.ljv!=state.OriginalMode)throw new InvalidOperationException("Native cloth mode changed: "+state.OriginalMode+" -> "+state.Manager.ljv);
       if(++state.ShapePasses<2){state.SettleAt=Time.realtimeSinceStartup+.5f;return;}
       MpDecodeStitch(MpEncodeStitch(snapshot));
       wardrobeChange=null;
       if(state.Rollback){if(state.PriorChoice!=null)ApplyClothSkin(state.PriorChoice);message="Previous garment restored.";L.LogInfo("WARDROBE_NATIVE_ROLLBACK_OK");}
       else{
         wardrobeCommittedEntries=state.ReturnToBaseline?null:state.After;wardrobeNativeManager=state.ReturnToBaseline?null:state.Manager;wardrobeNativeChoice=state.ReturnToBaseline?null:state.Selection;
         // The native rebuild replaced its old materials; avoid restoring an obsolete material into the new outfit.
         if(clothArt?.owned!=null)UnityEngine.Object.Destroy(clothArt.owned);
         clothArt=null;clothSessionChoice=null;session.Remove("top");
         if(state.ReturnToBaseline)ForgetCosmetic("top");
         if(state.Selection.kind=="skin")ApplyClothSkin(state.Selection);
         else if(!state.ReturnToBaseline){session["top"]=state.Selection;clothSessionChoice=state.Selection;}
         L.LogInfo($"WARDROBE_NATIVE_SWAP_OK pid={Environment.ProcessId} old={state.OldVertices} new={n} model={state.Selection.name}");
         message=state.Selection.name+" native geometry applied live (development).";
       }
       WardrobeInvalidateAppearance();if(open)Refresh();return;
     }
     if(Time.realtimeSinceStartup>state.Deadline)throw new InvalidOperationException("Native garment layout did not settle");
   }catch(Exception ex){
     L.LogWarning("WARDROBE_NATIVE_VERIFY_FAIL "+ex.Message);
     if(!state.Rollback)WardrobeRollback(state);
     else{wardrobeNativeFault=true;wardrobeChange=null;message="Native rollback could not be verified. Close isolated game.";}
   }
 }
}
