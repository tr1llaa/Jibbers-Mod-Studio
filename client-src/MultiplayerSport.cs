using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Security.Cryptography;
using MultiplayerProtocol;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 static volatile bool mpSportCapable;
 static ClothSession? mpSportSeen;
 static Task<string>? mpSportUpload;
 static Task<(string peer,string hash,SportMeshCodec.Piece[] data)>? mpSportFetch;
 static string? mpSportLocalKey;
 static float mpSportCaptureAt;
 static readonly Dictionary<string,(string hash,SportMeshCodec.Piece[] data)> mpSportCache=new();
 static readonly Dictionary<string,float> mpSportFetchRetry=new();
 static readonly Dictionary<int,SportVisual> mpSportVisuals=new();
 static readonly Dictionary<int,float> mpSportRenderRetry=new();
 sealed class SportVisual{
   public string Hash="";
   public readonly Dictionary<uint,Transform> Nodes=new();
   public GameObject? Root;
   public readonly List<Mesh> Meshes=new();
   public readonly List<Material> Materials=new();
   public readonly List<SkinnedMeshRenderer> Hidden=new();
 }
 static float[] SportV(Vector3 v)=>new[]{v.x,v.y,v.z};
 static float[] SportV2(Vector2 v)=>new[]{v.x,v.y};
 static float[] SportV4(Vector4 v)=>new[]{v.x,v.y,v.z,v.w};
 static float[] SportM(Matrix4x4 m)=>new[]{m.m00,m.m01,m.m02,m.m03,m.m10,m.m11,m.m12,m.m13,m.m20,m.m21,m.m22,m.m23,m.m30,m.m31,m.m32,m.m33};
 static Vector3 SportV(float[] v)=>new(v[0],v[1],v[2]);
 static Matrix4x4 SportM(float[] m)=>new Matrix4x4(new Vector4(m[0],m[4],m[8],m[12]),new Vector4(m[1],m[5],m[9],m[13]),new Vector4(m[2],m[6],m[10],m[14]),new Vector4(m[3],m[7],m[11],m[15]));
 static SkinnedMeshRenderer[] MpNativeSportRenderers(){
   if(mpRigController==null)return Array.Empty<SkinnedMeshRenderer>();
   return mpRigController.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(s=>s!=null&&s.enabled&&s.gameObject.activeInHierarchy&&s.sharedMesh!=null&&s.sharedMesh.name=="SkiMesh").Take(3).ToArray();
 }
 static string? MpSportTextureProperty(Material m){
   foreach(var prop in m.GetTexturePropertyNames()){
     var tex=m.GetTexture(prop);if(tex==null)continue;
     if(IsTarget(tex,targets["skis"])||IsTarget(tex,targets["board"])||tex.name.StartsWith("MP stock ",StringComparison.Ordinal)||tex.name.StartsWith("MP remote ",StringComparison.Ordinal))return prop;
   }
   foreach(var prop in new[]{"_BaseMap","_MainTex","_BaseColorMap"})if(m.HasProperty(prop))return prop;
   return null;
 }
 static byte MpSportSlot(SkinnedMeshRenderer r,int count){
   foreach(var mat in r.sharedMaterials){
     if(mat==null)continue;
     foreach(var prop in mat.GetTexturePropertyNames()){
       string name=mat.GetTexture(prop)?.name??"";
       if(name.StartsWith("Skis_",StringComparison.OrdinalIgnoreCase)||name.StartsWith("JibbersMenu/skis/",StringComparison.Ordinal))return 0;
       if(name.StartsWith("Board_",StringComparison.OrdinalIgnoreCase)||name.StartsWith("JibbersMenu/board/",StringComparison.Ordinal))return 1;
     }
   }
   return (byte)(count==2?0:1);
 }
 static string MpSportKey(SkinnedMeshRenderer[] renderers){
   var root=mpRigController!.transform;
   var native=mpRigController.GetComponentsInChildren<SegmentSki>(false);
   var shapes=string.Join(";",native.Where(s=>s!=null).Select(s=>$"{s.GetInstanceID()}:{s.baseSize}:{s.segmentAmount}:{s.meshSections}:{s.meshWidthMultiplier:R}:{s.tipWidthRatio:R}:{s.tailWidthRatio:R}:{s.tipTaperFraction:R}:{s.tailTaperFraction:R}:{s.roundingShape:R}:{s.fishtailDepthFraction:R}:{s.fishtailOpeningRatio:R}:{s.rockerFraction:R}:{s.rockerHeight:R}:{s.camber:R}:{s.endHeight:R}:{s.thicknessTaperFraction:R}:{s.roundingSteps}:{s.meshTailExtraLength:R}"));
   return string.Join(";",renderers.Select(r=>$"{MpStableBoneId(r.transform,root):x8}:{r.sharedMesh.GetInstanceID()}:{r.sharedMesh.vertexCount}:{r.sharedMesh.subMeshCount}:{MpSportSlot(r,renderers.Length)}"))+"|"+shapes;
 }
 static SportMeshCodec.Piece[] MpCaptureSport(SkinnedMeshRenderer[] renderers){
   var root=mpRigController!.transform;
   var pieces=new List<SportMeshCodec.Piece>();
   foreach(var r in renderers){
     var mesh=r.sharedMesh;int n=mesh.vertexCount;
     var bones=r.bones;var bind=mesh.bindposes;
     if(n<3||n>SportMeshCodec.MaxVertices||bones.Length<1||bones.Length>64||bind.Length!=bones.Length||mesh.subMeshCount<1||mesh.subMeshCount>4)throw new InvalidDataException("Unsupported native sport mesh");
     uint node=MpStableBoneId(r.transform,root);
     if(!mpStableSources.ContainsKey(node))throw new InvalidDataException("Sport renderer pose missing");
     var jointData=new SportMeshCodec.Bone[bones.Length];
     for(int i=0;i<bones.Length;i++){
       if(bones[i]==null)throw new InvalidDataException("Sport bone missing");
       uint id=MpStableBoneId(bones[i],root);
       if(!mpStableSources.ContainsKey(id))throw new InvalidDataException("Sport joint pose missing");
       jointData[i]=new(id,SportV(bones[i].lossyScale),SportM(bind[i]));
     }
     var verts=mesh.vertices;var norms=mesh.normals;var tangents=mesh.tangents;var uv=mesh.uv;var weights=mesh.boneWeights;
     if(verts.Length!=n||weights.Length!=n||uv.Length!=n)throw new InvalidDataException("Sport geometry unavailable");
     var vertices=new SportMeshCodec.Vertex[n];
     for(int i=0;i<n;i++){
       var w=weights[i];
       // Zero-weight indices are not meaningful; canonicalize them safely.
       byte B(int index,float weight)=>weight==0?(byte)0:checked((byte)index);
       vertices[i]=new(SportV(verts[i]),norms.Length==n?SportV(norms[i]):new float[3],tangents.Length==n?SportV4(tangents[i]):new float[4],SportV2(uv[i]),new[]{B(w.boneIndex0,w.weight0),B(w.boneIndex1,w.weight1),B(w.boneIndex2,w.weight2),B(w.boneIndex3,w.weight3)},new[]{w.weight0,w.weight1,w.weight2,w.weight3});
     }
     var subs=new int[mesh.subMeshCount][];
     for(int i=0;i<subs.Length;i++)subs[i]=mesh.GetTriangles(i).ToArray();
     pieces.Add(new(node,MpSportSlot(r,renderers.Length),SportV(r.transform.lossyScale),jointData,vertices,subs));
   }
   return pieces.ToArray();
 }
 static Task<string> MpUploadSport(ClothSession session,SportMeshCodec.Piece[] pieces)=>Task.Run(async()=>{
   var bytes=SportMeshCodec.Encode(pieces);string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
   return await MpWithAsset(session,async(ssl,ct)=>{
     await MpSend(ssl,new{type="sport-put",version=1,token=session.token,id=session.id,asset_key=session.key,sha256=hash,size=bytes.Length},ct);
     await ssl.WriteAsync(bytes.AsMemory(),ct);await ssl.FlushAsync(ct);
     using var reply=await MpReadAssetHeader(ssl,ct);
     if(reply.RootElement.GetProperty("type").GetString()!="sport-ok"||reply.RootElement.GetProperty("sha256").GetString()!=hash)throw new IOException("Sport upload rejected");
     return hash;
   });
 });
 static Task<(string peer,string hash,SportMeshCodec.Piece[] data)> MpFetchSport(ClothSession session,string peer,string hash)=>Task.Run(()=>MpWithAsset(session,async(ssl,ct)=>{
   await MpSend(ssl,new{type="sport-get",version=1,token=session.token,id=session.id,asset_key=session.key,peer,sha256=hash},ct);
   using var reply=await MpReadAssetHeader(ssl,ct);var r=reply.RootElement;
   if(r.GetProperty("type").GetString()!="sport-data"||r.GetProperty("sha256").GetString()!=hash)throw new IOException("Sport unavailable");
   int size=r.GetProperty("size").GetInt32();if(size<5||size>SportMeshCodec.MaxBytes)throw new IOException("Sport size invalid");
   byte[] bytes=new byte[size];int off=0;while(off<size){int n=await ssl.ReadAsync(bytes.AsMemory(off,size-off),ct);if(n==0)throw new IOException("Sport truncated");off+=n;}
   if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new IOException("Sport digest mismatch");
   return (peer,hash,SportMeshCodec.Decode(bytes));
 }));
 static void MpSportTick(Peer[] peers){
   ClothSession? session;lock(mpLock)session=mpClothSession;
   if(!mpSportCapable)session=null;
   if(!ReferenceEquals(session,mpSportSeen)){
     if(mpSportUpload!=null)_=mpSportUpload.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
     if(mpSportFetch!=null)_=mpSportFetch.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
     mpSportUpload=null;mpSportFetch=null;mpSportCache.Clear();mpSportFetchRetry.Clear();mpSportLocalKey=null;mpSportSeen=session;mpSportCaptureAt=Time.realtimeSinceStartup+3;
   }
   if(session==null||session.ct.IsCancellationRequested)return;
   foreach(var id in mpSportCache.Keys.ToArray())if(!peers.Any(p=>p.id==id))mpSportCache.Remove(id);
   foreach(var id in mpSportFetchRetry.Keys.ToArray())if(!peers.Any(p=>p.id==id))mpSportFetchRetry.Remove(id);
   if(mpSportUpload?.IsCompleted==true){
     try{L.LogInfo("MP_SPORT_UPLOADED "+mpSportUpload.GetAwaiter().GetResult()[..12]);}
     catch(Exception ex){mpSportLocalKey=null;mpSportCaptureAt=Time.realtimeSinceStartup+10;L.LogWarning("MP_SPORT_UPLOAD_FAILED "+ex.GetType().Name);}
     mpSportUpload=null;
   }
   if(mpSportFetch?.IsCompleted==true){
     try{var f=mpSportFetch.GetAwaiter().GetResult();if(peers.Any(p=>p.id==f.peer&&p.pose?.sport==f.hash)){mpSportCache[f.peer]=(f.hash,f.data);L.LogInfo("MP_SPORT_FETCHED pieces="+f.data.Length);}}
     catch(Exception ex){L.LogWarning("MP_SPORT_FETCH_FAILED "+ex.GetType().Name);}
     mpSportFetch=null;
   }
   if(mpSportUpload==null&&mpClothUpload==null&&Time.realtimeSinceStartup>=mpSportCaptureAt){
     mpSportCaptureAt=Time.realtimeSinceStartup+2;
     try{
       var renderers=MpNativeSportRenderers();if(renderers.Length is >=1 and <=2){
         var key=MpSportKey(renderers);
         if(key!=mpSportLocalKey){var pieces=MpCaptureSport(renderers);mpSportLocalKey=key;mpSportCaptureAt=Time.realtimeSinceStartup+6;mpSportUpload=MpUploadSport(session,pieces);L.LogInfo("MP_SPORT_CAPTURED pieces="+pieces.Length+" vertices="+pieces.Sum(p=>p.Vertices.Length));}
       }
     }catch(Exception ex){mpSportCaptureAt=Time.realtimeSinceStartup+8;L.LogWarning("MP_SPORT_CAPTURE_FAILED "+ex.Message);}
   }
   if(mpSportFetch==null&&mpClothFetch==null){
     foreach(var p in peers){string? hash=p.pose?.sport;if(hash==null||!MpDigest(hash)||mpSportCache.TryGetValue(p.id,out var cached)&&cached.hash==hash||mpSportFetchRetry.TryGetValue(p.id,out var until)&&Time.realtimeSinceStartup<until)continue;
       mpSportFetchRetry[p.id]=Time.realtimeSinceStartup+8;mpSportFetch=MpFetchSport(session,p.id,hash);break;}
   }
 }
 static void MpDisposeSportVisual(SportVisual visual){
   if(visual.Root!=null)Object.Destroy(visual.Root);
   foreach(var m in visual.Meshes)if(m!=null)Object.Destroy(m);
   foreach(var m in visual.Materials)if(m!=null)Object.Destroy(m);
   foreach(var r in visual.Hidden)if(r!=null)r.enabled=true;
 }
 static void MpReleaseSport(int id){
   mpSportRenderRetry.Remove(id);
   if(mpSportVisuals.Remove(id,out var visual)){
     if(mpOwnedMaterials.TryGetValue(id,out var mats))foreach(var mat in visual.Materials)mats.Remove(mat);
     MpDisposeSportVisual(visual);
   }
 }
 static void MpApplyRemoteSport(GameObject go,Peer peer){
   int id=go.GetInstanceID();string? hash=peer.pose?.sport;
   if(hash==null){if(mpSportVisuals.ContainsKey(id)){MpReleaseSport(id);mpAppliedLooks.Remove(id);}return;}
   if(mpSportVisuals.TryGetValue(id,out var old)&&old.Hash==hash)return;
   if(mpSportRenderRetry.TryGetValue(id,out float retry)&&Time.realtimeSinceStartup<retry)return;
   if(!mpSportCache.TryGetValue(peer.id,out var cached)||cached.hash!=hash)return;
   var pose=MpDecodeRig(peer.pose!.rig2??peer.pose.rig);
   if(cached.data.Any(p=>!pose.ContainsKey(p.Node)||p.Bones.Any(b=>!pose.ContainsKey(b.Id))))return;
   var source=MpNativeSportRenderers().FirstOrDefault();if(source==null||source.sharedMaterials.Length==0)return;
   var visual=new SportVisual{Hash=hash};
   try{
     visual.Root=new GameObject("MP generated sport");visual.Root.SetActive(false);visual.Root.transform.SetParent(go.transform,false);
     Transform Node(uint node,float[] scale){
       if(visual.Nodes.TryGetValue(node,out var t))return t;
       var sent=pose[node];t=new GameObject("MP sport joint").transform;t.SetParent(visual.Root.transform,false);t.localPosition=sent.p;t.localRotation=sent.q;t.localScale=SportV(scale);visual.Nodes.Add(node,t);return t;
     }
     foreach(var piece in cached.data){
       var target=Node(piece.Node,piece.Scale);var mesh=new Mesh();visual.Meshes.Add(mesh);mesh.name="MP native generated sport";
       int n=piece.Vertices.Length;
       var vertices=new Vector3[n];var normals=new Vector3[n];var tangents=new Vector4[n];var uv=new Vector2[n];var weights=new BoneWeight[n];
       for(int i=0;i<n;i++){
         var v=piece.Vertices[i];vertices[i]=SportV(v.Position);normals[i]=SportV(v.Normal);tangents[i]=new(v.Tangent[0],v.Tangent[1],v.Tangent[2],v.Tangent[3]);uv[i]=new(v.Uv[0],v.Uv[1]);
         weights[i]=new BoneWeight{boneIndex0=v.Bones[0],boneIndex1=v.Bones[1],boneIndex2=v.Bones[2],boneIndex3=v.Bones[3],weight0=v.Weights[0],weight1=v.Weights[1],weight2=v.Weights[2],weight3=v.Weights[3]};
       }
       var binds=new Matrix4x4[piece.Bones.Length];var bones=new Il2CppReferenceArray<Transform>(piece.Bones.Length);
       for(int i=0;i<binds.Length;i++){var b=piece.Bones[i];bones[i]=Node(b.Id,b.Scale);binds[i]=SportM(b.Bind);}
       mesh.vertices=new Il2CppStructArray<Vector3>(vertices);mesh.uv=new Il2CppStructArray<Vector2>(uv);mesh.bindposes=new Il2CppStructArray<Matrix4x4>(binds);mesh.boneWeights=new Il2CppStructArray<BoneWeight>(weights);
       mesh.subMeshCount=piece.Triangles.Length;for(int i=0;i<piece.Triangles.Length;i++)mesh.SetTriangles(new Il2CppStructArray<int>(piece.Triangles[i]),i,false);
       if(normals.Any(v=>v.x!=0||v.y!=0||v.z!=0))mesh.normals=new Il2CppStructArray<Vector3>(normals);else mesh.RecalculateNormals();
       if(tangents.Any(v=>v.x!=0||v.y!=0||v.z!=0))mesh.tangents=new Il2CppStructArray<Vector4>(tangents);else mesh.RecalculateTangents();
       mesh.RecalculateBounds();
       var child=new GameObject("Remote generated "+(piece.Slot==0?"skis":"board"));child.transform.SetParent(target,false);
       var dst=child.AddComponent<SkinnedMeshRenderer>();dst.sharedMesh=mesh;dst.bones=bones;dst.rootBone=visual.Root.transform;dst.localBounds=new Bounds(Vector3.zero,new Vector3(12,12,12));dst.updateWhenOffscreen=true;
       var sourceMats=source.sharedMaterials;var destMats=new Il2CppReferenceArray<Material>(piece.Triangles.Length);
       for(int i=0;i<destMats.Length;i++){
         var src=sourceMats[Math.Min(i,sourceMats.Length-1)];if(src==null)throw new InvalidOperationException("Sport material missing");
         var one=new Il2CppReferenceArray<Material>(1);one[0]=src;var copy=MpCloneMaterials(one,visual.Materials)[0];copy.name="MP generated sport "+(piece.Slot==0?"skis":"board");destMats[i]=copy;
       }
       dst.sharedMaterials=destMats;
     }
     MpReleaseSport(id);
     // Hide only the obsolete native ski/board mesh after the replacement is ready.
     foreach(var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))if(r!=null&&r.sharedMesh!=null&&r.sharedMesh.name=="SkiMesh"&&r.enabled){visual.Hidden.Add(r);r.enabled=false;}
     if(!mpOwnedMaterials.TryGetValue(id,out var mats))mpOwnedMaterials[id]=mats=new();mats.AddRange(visual.Materials);
     mpSportVisuals[id]=visual;visual.Root.SetActive(true);mpAppliedLooks.Remove(id);
     L.LogInfo("MP_SPORT_RENDERED pieces="+cached.data.Length);
   }catch(Exception ex){MpDisposeSportVisual(visual);mpSportRenderRetry[id]=Time.realtimeSinceStartup+10;L.LogWarning("MP_SPORT_RENDER_FAILED "+ex.GetType().Name);}
 }
 static void MpPreviewNativeSport(GameObject go,string? frame){
   const string peerId="local-sport-preview";
   try{
     var renderers=MpNativeSportRenderers();
     if(renderers.Length is <1 or >2)throw new InvalidDataException("Native sport renderers unavailable");
     var bytes=SportMeshCodec.Encode(MpCaptureSport(renderers));
     string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
     mpSportCache[peerId]=(hash,SportMeshCodec.Decode(bytes));
     MpApplyRemoteSport(go,new Peer{id=peerId,name="Local sport preview",pose=new Pose{rig2=frame,sport=hash}});
     L.LogInfo(mpSportVisuals.ContainsKey(go.GetInstanceID())?"MP_SPORT_PREVIEW_OK bytes="+bytes.Length:"MP_SPORT_PREVIEW_NOT_RENDERED");
   }catch(Exception ex){L.LogWarning("MP_SPORT_PREVIEW_FAILED "+ex.Message);}
   finally{mpSportCache.Remove(peerId);}
 }
 static void MpInterpolateSport(GameObject go,Dictionary<uint,(Vector3 p,Quaternion q)> a,Dictionary<uint,(Vector3 p,Quaternion q)> b,float t){
   if(!mpSportVisuals.TryGetValue(go.GetInstanceID(),out var visual))return;
   foreach(var item in visual.Nodes){
     bool ha=a.TryGetValue(item.Key,out var v),hb=b.TryGetValue(item.Key,out var w);if(!ha&&!hb||item.Value==null)continue;
     if(!ha)v=w;if(!hb)w=v;
     item.Value.localPosition=Vector3.Lerp(v.p,w.p,t);item.Value.localRotation=Quaternion.Slerp(v.q,w.q,t);
   }
 }
}
