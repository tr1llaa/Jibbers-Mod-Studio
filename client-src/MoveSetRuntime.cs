using System.Text.Json;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
public sealed partial class MenuPlugin {
 static RagdollPoser? moveOwner;
 static fh? moveOriginal,moveApplied;
 static string moveActive="";
 static int movePending,moveConfirmMid;
 static string moveConfirmToken="";
 sealed class MissingMovePose : Exception {public MissingMovePose(string id):base(id){}}
 static void MoveCancelConfirm(){moveConfirmMid=0;moveConfirmToken="";}

 static bool MoveSetRestore(){
  MoveCancelConfirm();if(moveOriginal==null)return true;
  try{if(moveOwner!=null&&moveOwner.muv!=null&&moveApplied!=null&&moveOwner.muv.Pointer==moveApplied.Pointer){moveOwner.muv=moveOriginal;if(moveOwner.muv.Pointer!=moveOriginal.Pointer)return false;}
   moveOwner=null;moveOriginal=null;moveApplied=null;moveActive="";L.LogInfo("MOVESET_RESTORE_OK");return true;
  }catch(Exception e){L.LogWarning("MOVESET_RESTORE_FAIL "+e.Message);return false;}
 }
 static JsonElement[] MoveArray(JsonElement j,string key,int max=256){int count=j.GetProperty(key+"-count").GetInt32();var o=j.GetProperty(key);if(count<0||count>max||o.ValueKind!=JsonValueKind.Object||o.EnumerateObject().Count()!=count)throw new InvalidDataException("Invalid "+key+" count");return Enumerable.Range(0,count).Select(i=>o.GetProperty("value-"+i)).ToArray();}
 static float MoveNumber(JsonElement j,float lo,float hi){float f=j.GetSingle();if(!float.IsFinite(f)||f<lo||f>hi)throw new InvalidDataException("Invalid move number");return f;}
 static Il2CppStructArray<float> MoveFloats(JsonElement j,string key,int expected){var vs=MoveArray(j,key);if(vs.Length!=expected&&!(key!="data"&&vs.Length==0))throw new InvalidDataException("Incompatible custom pose array: "+key);var a=new Il2CppStructArray<float>(vs.Length);for(int i=0;i<vs.Length;i++)a[i]=MoveNumber(vs[i],-10,10);return a;}
 static RagdollPoseReference MoveRef(JsonElement j,Dictionary<string,fm> stock,JsonElement custom,JsonElement external,int length,bool optional=false){
  var id=j.GetProperty("pose-id").GetString()??"";int mask=j.GetProperty("mask").GetInt32();if(!Enum.IsDefined(typeof(RagdollPoseMask),mask))throw new InvalidDataException("Unsupported pose mask");
  var r=new RagdollPoseReference();r.poseId=id;r.mirrored=j.GetProperty("mirrored").GetBoolean();r.mask=(RagdollPoseMask)mask;r.weight=MoveNumber(j.GetProperty("weight"),0,4);
  if(id=="none"&&optional)return r;
  if(!Guid.TryParseExact(id,"D",out _))throw new InvalidDataException("Invalid pose ID");
  fm? data=null;
  bool bundled=custom.TryGetProperty(id.ToLowerInvariant(),out var p);
  if(!bundled){if(stock.TryGetValue(id,out var known))data=known;else {data=r.cyu();if(data!=null&&!string.Equals(data.mtj,id,StringComparison.OrdinalIgnoreCase))data=null;}}
  if(bundled||(data==null&&external.TryGetProperty(id.ToLowerInvariant(),out p))){
   string? ver=p.GetProperty("version").GetString();if(ver is not ("0.1" or "0.1.2" or "0.2" or "0.2.0.1" or "0.2.1" or "0.2.1.100" or "0.2.1.200" or "0.3.0.1" or "0.3.0.2" or "0.3.2" or "0.3.4" or "0.4" or "0.4.0.1" or "0.4.1" or "0.5" or "0.5.1"))throw new InvalidDataException("Unknown pose format: "+ver);
   data=new fm();data.mtj=id;data.mtk=p.GetProperty("name").GetString()??"";data.version=ver!;data.mtl=p.TryGetProperty("mod-version",out var mv)?mv.GetString()??"":"";
   data.mtm=MoveFloats(p,"data",length);data.mtn=MoveFloats(p,"left-tweak-data",length);data.mto=MoveFloats(p,"right-tweak-data",length);data.mtp=MoveNumber(p.GetProperty("enter-duration"),0,60);data.mtq=MoveFloats(p,"enter-pose-data",length);data.mtr=MoveNumber(p.GetProperty("exit-duration"),0,60);data.mts=MoveFloats(p,"exit-pose-data",length);
  }
  if(data==null||!string.Equals(data.mtj,id,StringComparison.OrdinalIgnoreCase)||data.mtm==null||data.mtm.Length!=length)throw new MissingMovePose(id);
  r.mti=data;var resolved=r.cyu();if(resolved==null||resolved.Pointer!=data.Pointer)throw new MissingMovePose(id);return r;
 }
 static IEnumerable<RagdollPoseReference> MoveRefs(fh f){foreach(var x in f.mnw)if(x!=null)yield return x;foreach(var a in new[]{f.mnx,f.mny,f.mnz})foreach(var x in a)if(x!=null&&x.poseRef!=null)yield return x.poseRef;foreach(var x in f.moa)if(x!=null&&x.poseRef!=null)yield return x.poseRef;}
 static void MoveApply(int mid){
  if(!TweakEditable){message="Leave multiplayer before applying a moveset.";return;}
  try{var path=Path.Combine(Root,$"moveset-ready-{mid}.json");if(!File.Exists(path)||new FileInfo(path).Length>8*1024*1024)throw new InvalidDataException("Prepared moveset missing");using var doc=JsonDocument.Parse(File.ReadAllText(path));var all=doc.RootElement.GetProperty("sets");if(all.GetArrayLength()!=1)throw new InvalidDataException("Multiple movesets need a selector");var j=all[0];var custom=doc.RootElement.GetProperty("poses");var external=doc.RootElement.GetProperty("external_poses");
   var riders=UnityEngine.Object.FindObjectsOfType<RagdollPoser>().Where(p=>p!=null&&p.isActiveAndEnabled&&p.muv!=null).ToArray();if(riders.Length!=1)throw new InvalidDataException("Need exactly one active local rider");var owner=riders[0];var before=owner.muv;var original=moveOwner!=null&&moveOwner.Pointer==owner.Pointer&&moveOriginal!=null?moveOriginal:before;
   if(moveOriginal!=null&&(moveOwner==null||moveOwner.Pointer!=owner.Pointer))throw new InvalidDataException("Restore previous rider first");
   int type=j.GetProperty("type").GetInt32();if(type!=(int)original.mnv)throw new InvalidDataException("Moveset is for a different sport");
   var stock=new Dictionary<string,fm>(StringComparer.OrdinalIgnoreCase);int length=0;foreach(var r in MoveRefs(original)){if(r.poseId=="none"||string.IsNullOrEmpty(r.poseId))continue;var data=r.cyu();if(data==null||data.mtm==null||data.mtj!=r.poseId)continue;if(length==0)length=data.mtm.Length;if(data.mtm.Length==length)stock[r.poseId]=data;}
   if(length<=0||length>256)throw new InvalidDataException("Stock pose layout unavailable");
   int native=0;foreach(var registry in new[]{ia.oer,ia.oes}){if(registry==null)continue;foreach(var entry in registry){var v=entry.Value;if(v!=null&&v.mtm!=null&&v.mtm.Length==length&&string.Equals(entry.Key,v.mtj,StringComparison.OrdinalIgnoreCase)&&!stock.ContainsKey(entry.Key)){stock[entry.Key]=v;native++;}}}
   int assets=0;foreach(var pose in Resources.FindObjectsOfTypeAll<RagdollPose>()){if(pose==null||string.IsNullOrEmpty(pose.id)||stock.ContainsKey(pose.id))continue;try{var v=pose.bfp();if(v!=null&&v.mtm!=null&&v.mtm.Length==length&&string.Equals(v.mtj,pose.id,StringComparison.OrdinalIgnoreCase)){stock[pose.id]=v;assets++;}}catch{}}
   L.LogInfo($"MOVESET_NATIVE_REGISTRY {native} additional assets={assets}");
var slots=MoveArray(j,"poses");L.LogInfo($"MOVESET_PREFLIGHT stock={stock.Count} length={length} slots={slots.Length}/{original.mnw.Length}");if(slots.Length!=original.mnw.Length){
    int matches=0;for(int i=0;i<Math.Min(slots.Length,original.mnw.Length);i++)if(slots[i].GetProperty("reference").GetProperty("pose-id").GetString()==original.mnw[i]?.poseId)matches++;
    bool known=type==0&&slots.Length==51&&original.mnw.Length==57||type==1&&slots.Length==40&&original.mnw.Length==43;
    if(!known||matches<slots.Length/2)throw new InvalidDataException("Unverified legacy layout: "+slots.Length+" vs "+original.mnw.Length+" ("+matches+" matching stock slots)");L.LogInfo("MOVESET_LEGACY_PAD "+slots.Length+" matches="+matches);
   }
   var next=new fh();next.mns=j.GetProperty("id").GetString()??"";next.mnt=j.GetProperty("name").GetString()??"";next.version=j.GetProperty("version").GetString()??"";next.mnu=j.TryGetProperty("mod-version",out var ver)?ver.GetString()??"":"";next.mnv=original.mnv;
   var missing=new SortedSet<string>(StringComparer.Ordinal);int keptSlots=original.mnw.Length-slots.Length,keptGroups=0,keptActions=0;
   RagdollPoseReference Ref(JsonElement e,bool optional=false)=>MoveRef(e.GetProperty("reference"),stock,custom,external,length,optional);
   RagdollPoseReference ValidOriginal(RagdollPoseReference r,bool optional=false){if(r==null)throw new InvalidDataException("Original pose is unavailable");if(optional&&r.poseId=="none")return r;var data=r.cyu();if(data==null||data.mtm==null||data.mtm.Length!=length||!string.Equals(data.mtj,r.poseId,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Original fallback pose is unavailable");return r;}
   next.mnw=new Il2CppReferenceArray<RagdollPoseReference>(original.mnw.Length);for(int i=0;i<next.mnw.Length;i++){
    if(i>=slots.Length){next.mnw[i]=ValidOriginal(original.mnw[i]);continue;}
    try{next.mnw[i]=Ref(slots[i]);}catch(MissingMovePose e){missing.Add(e.Message);keptSlots++;next.mnw[i]=ValidOriginal(original.mnw[i]);}
   }
   Il2CppReferenceArray<GrabSettings> Grabs(string key,Il2CppReferenceArray<GrabSettings> fallback){var a=MoveArray(j,key,128).Where(e=>key!="double-grabs"||e.GetProperty("reference").GetProperty("pose-id").GetString()!="none").ToArray();var g=new Il2CppReferenceArray<GrabSettings>(a.Length);bool incomplete=false;
    for(int i=0;i<a.Length;i++){var e=a[i];var x=new GrabSettings();x.directionAngle=MoveNumber(e.GetProperty("direction-angle"),-720,720);x.maxAngle=MoveNumber(e.GetProperty("max-angle"),0,360);x.magnitudeMin=MoveNumber(e.GetProperty("magnitude-min"),0,1);x.magnitudeMax=MoveNumber(e.GetProperty("magnitude-max"),0,1);if(x.magnitudeMin>x.magnitudeMax)throw new InvalidDataException("Grab range");try{x.poseRef=Ref(e);}catch(MissingMovePose ex){missing.Add(ex.Message);incomplete=true;}g[i]=x;}
    if(!incomplete)return g;keptGroups++;foreach(var x in fallback){if(x==null||x.poseRef==null)throw new InvalidDataException("Original grab unavailable");ValidOriginal(x.poseRef,true);}return fallback;
   }
   next.mnx=Grabs("left-grabs",original.mnx);next.mny=Grabs("right-grabs",original.mny);next.mnz=Grabs("double-grabs",original.mnz);var actions=MoveArray(j,"special-actions");if(actions.Length!=original.moa.Length)throw new InvalidDataException("Special action layout mismatch");next.moa=new Il2CppReferenceArray<SpecialActionSettings>(actions.Length);for(int i=0;i<actions.Length;i++){var a=new SpecialActionSettings();try{a.poseRef=Ref(actions[i],true);next.moa[i]=a;}catch(MissingMovePose e){missing.Add(e.Message);keptActions++;var old=original.moa[i];if(old==null)throw new InvalidDataException("Original special action unavailable");ValidOriginal(old.poseRef,true);next.moa[i]=old;}}
   string summary=$"{keptSlots} stock pose slots, {keptGroups} grab groups, {keptActions} actions retained";
   bool partial=keptSlots>0||keptGroups>0||keptActions>0;
   if(partial){
    // Refuse if nothing substantive can be imported, even in compatibility mode.
    if(keptSlots>=original.mnw.Length&&keptGroups==3&&keptActions>=original.moa.Length)throw new InvalidDataException("No compatible changes available");
    var token=owner.Pointer.ToString()+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))+":"+summary+":"+string.Join(",",missing);
    if(moveConfirmMid!=mid||moveConfirmToken!=token){moveConfirmMid=mid;moveConfirmToken=token;message=$"{missing.Count} unresolved IDs; {summary}. Click again to apply compatible parts.";L.LogInfo("MOVESET_COMPAT_PREVIEW "+mid+" "+summary+" missing="+string.Join(",",missing));return;}
   }
   MoveCancelConfirm();
   // Swap only after the complete candidate is resolved. Retain original object for rollback.
   try{owner.muv=next;if(owner.muv.Pointer!=next.Pointer)throw new InvalidOperationException("Native assignment rejected");}catch{owner.muv=before;throw;}moveOwner=owner;moveOriginal=original;moveApplied=next;
   moveActive=next.mnt;message="Applied "+moveActive+(partial?" (compatible: "+summary+").":".")+" Restore Default to undo.";L.LogInfo("MOVESET_APPLY_OK "+mid+" "+next.mnw.Length+" partial="+partial+" "+summary);
  }catch(Exception e){MoveCancelConfirm();message="MoveSet not applied: "+e.Message;L.LogWarning("MOVESET_APPLY_REJECT "+e.Message);}
 }
}
