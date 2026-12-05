using UnityEngine;
public sealed partial class MenuPlugin {
 static PendingAvatar? mpPendingAvatar;
 sealed class PendingAvatar : IDisposable {
   public readonly string Id,Reason;
   readonly Peer source;
   readonly string? frame,clothHash;
   readonly MpClothSnapshot? cloth;
   readonly string visualKey;
   readonly double started=MpClock;
   GameObject? candidate;
   IEnumerator<string>? clothWork;
   int phase;
   double mismatchSince=double.NaN;
   public PendingAvatar(Peer peer,string reason){
     source=peer;Id=peer.id;Reason=reason;var p=peer.pose!;
     frame=p.rig2??p.rig;visualKey=MpVisualKey(frame,p.parts,p.look);
     cloth=MpPeerCloth(peer);clothHash=cloth==null?null:p.cloth;
   }
   public bool Matches(Peer current){
     var p=current.pose;var old=source.pose!;
     if(p==null)return false;
     bool same=visualKey==MpVisualKey(p.rig2??p.rig,p.parts,p.look)
       &&MultiplayerProtocol.EquipmentIdentity.Equivalent(old.equipment2??old.equipment,old.equipment2!=null,p.equipment2??p.equipment,p.equipment2!=null,false)
       &&(clothHash==null||clothHash==p.cloth);
     if(same){mismatchSince=double.NaN;return true;}
     if(Reason=="new")return true;
     if(double.IsNaN(mismatchSince))mismatchSince=MpClock;
     return MpClock-mismatchSince<1;
   }
   GameObject Make(bool skip){
     var p=source.pose!;
     var go=MpMakeVisual("MP Rider "+source.name,MpFindRider(),frame==null?null:MpDecodeRig(frame).Keys.ToHashSet(),p.rig2==null?null:MpDecodeParts(p.parts),p.rig2!=null,(p.equipment2??p.equipment)!=null,frame,skip);
     go.SetActive(false);return go;
   }
   public bool Advance(Peer latest,MpTrack track){
     var p=source.pose!;
     if(phase==0){
       candidate=Make(cloth!=null);
       if(cloth!=null)clothWork=MpBuildStitchedClothSteps(candidate,cloth,clothHash).GetEnumerator();
       phase=1;return false;
     }
     if(phase==1){
       if(clothWork!=null){
         try{
           if(clothWork.MoveNext())return false;
           mpRenderedCloth[candidate!.GetInstanceID()]=clothHash!;
           clothWork?.Dispose();clothWork=null;
         }catch(Exception ex){
           clothWork?.Dispose();clothWork=null;
           if(candidate!=null)MpDestroyVisual(candidate);candidate=null;
           mpClothRenderRetry[Id]=(clothHash!,Time.realtimeSinceStartup+10);
           L.LogWarning("MP_REMOTE_STITCH_FAILED "+ex.GetType().Name);
           phase=4;return false;
         }
       }
       phase=2;return false;
     }
     if(phase==4){candidate=Make(false);phase=2;return false;}
     if(phase==2){
       MpInstallIndependentEquipment(candidate!,p.equipment2??p.equipment,frame,p.equipment2!=null);
       phase=3;return false;
     }
     var go=candidate!;
     var live=latest.pose!;
     go.transform.position=new Vector3(live.position[0],live.position[1],live.position[2]);
     // Keep the previous avatar until its replacement is completely assembled.
     if(mpMarkers.TryGetValue(Id,out var previous)&&previous!=null)MpDestroyVisual(previous);
     MpRememberVisual(go,frame,p.parts,p.look);
     if(Reason=="rig-or-look"||Reason=="equipment")mpVisualRetry[go.GetInstanceID()]=Time.realtimeSinceStartup+6;
     track.visualGate.Reset();track.displayedLook=p.look;track.nextAppearance=0;
     track.Render(go,MpClock);go.SetActive(true);mpMarkers[Id]=go;candidate=null;
     L.LogInfo($"MP_REMOTE_VISUAL {Id} reason={Reason} staged=true elapsed_ms={(MpClock-started)*1000:F1}");
     return true;
   }
   public void Dispose(){
     try{clothWork?.Dispose();}finally{clothWork=null;if(candidate!=null)MpDestroyVisual(candidate);candidate=null;}
   }
 }
 static void MpCancelPendingAvatar(){
   var work=mpPendingAvatar;mpPendingAvatar=null;
   if(work!=null)try{work.Dispose();}catch(Exception ex){L.LogWarning("MP_BUILD_CANCEL_FAILED "+ex.GetType().Name);}
 }
 static bool MpAdvanceAvatar(Peer[] peers){
   var work=mpPendingAvatar;if(work==null)return false;
   var current=peers.FirstOrDefault(p=>p.id==work.Id);
   if(current==null||!mpTracks.TryGetValue(work.Id,out var track)||!work.Matches(current)){MpCancelPendingAvatar();return false;}
   double began=MpClock;
   try{if(work.Advance(current,track))MpCancelPendingAvatar();}
   catch(Exception ex){MpCancelPendingAvatar();track.nextBuildAttempt=Time.realtimeSinceStartup+5;L.LogWarning("MP_STAGED_BUILD_FAILED "+ex.GetType().Name);}
   finally{MpPerf("BUILD_SLICE",began);}
   return true;
 }
}

