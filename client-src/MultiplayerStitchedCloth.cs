using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 // A native stitched cloth snapshot, in sender hip space, independent of receiver clothing.
 // This is an experimental visual-only skinning path, not ongoing native cloth physics.
 sealed class MpClothSnapshot {
   public Dictionary<uint,(Vector3 p,Quaternion q,Vector3 scale)> bones=new();
   public List<MpClothPiece> pieces=new();
 }
 sealed class MpClothPiece {
   public int layer;public Color tint=Color.white;public float smoothness=.2f,metallic;public Vector3[] vertices=Array.Empty<Vector3>();public Vector2[] uv=Array.Empty<Vector2>();public int[] indices=Array.Empty<int>();
 }
 static bool MpFinite(Vector3 p,float bound)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&Math.Abs(p.x)<=bound&&Math.Abs(p.y)<=bound&&Math.Abs(p.z)<=bound;
 static MpClothSnapshot MpCaptureStitchedCloth(Transform hips){
   if(!MpRigSource(hips)||mpRigController==null)throw new InvalidOperationException("Rider not ready");
   var manager=LocalCloth();if(manager==null||manager.ljx==null)throw new InvalidOperationException("Native cloth not ready");
   var buffer=manager.llg;if(buffer==null||buffer.stride!=48||buffer.count<10||buffer.count>24000)throw new InvalidOperationException("Unsupported cloth buffer");
   var particles=new Il2CppStructArray<ClothParticle>(buffer.count);buffer.GetData(new Il2CppSystem.Array(particles.Pointer));
   Vector3 average=Vector3.zero;for(int i=0;i<particles.Length;i++)average+=particles[i].pos;average/=particles.Length;
   // Only the verified world-coordinate native buffer layout is accepted.
   if((average-hips.position).sqrMagnitude>16)throw new InvalidOperationException("Cloth coordinate frame not verified");
   var inv=Quaternion.Inverse(hips.rotation);var snapshot=new MpClothSnapshot();
   foreach(var pair in mpStableSources){
     var t=pair.Value;if(t==null||!t.name.StartsWith("QuickRigCharacter_",StringComparison.Ordinal)||!t.gameObject.activeInHierarchy)continue;
     var p=inv*(t.position-hips.position);var scale=t.lossyScale;
     if(!MpFinite(p,3)||!MpFinite(scale,20)||Math.Abs(scale.x)<.001f||Math.Abs(scale.y)<.001f||Math.Abs(scale.z)<.001f)continue;
     snapshot.bones.Add(pair.Key,(p,inv*t.rotation,scale));
   }
   if(snapshot.bones.Count<5)throw new InvalidOperationException("Insufficient cloth joints");
   int offset=0,materialIndex=0;var layers=new HashSet<int>();
   foreach(var item in manager.ljx){
     if(item==null||item.lpd==null)throw new InvalidOperationException("Incomplete cloth topology");
     int n=item.lpd.Length,start=offset;offset+=n;
     if(item.lpb==null||n<10||n>12000||offset>particles.Length||item.lpk==null||item.lpk.Length!=n||item.lpm==null||item.lpm.Length%3!=0||item.lpm.Length>72000)throw new InvalidOperationException("Invalid cloth topology");
     int layer=item.lpb.lpy;if(layer!=0&&layer!=1||!layers.Add(layer))throw new InvalidOperationException("Unexpected cloth layer");
     var piece=new MpClothPiece{layer=layer,vertices=new Vector3[n],uv=new Vector2[n],indices=new int[item.lpm.Length]};
     var native=manager.lka!=null&&materialIndex<manager.lka.Count?manager.lka[materialIndex]:null;materialIndex++;
     if(native!=null){
       if(native.HasProperty("_BaseColor"))piece.tint=native.GetColor("_BaseColor");
       else if(native.HasProperty("_Color"))piece.tint=native.GetColor("_Color");
       if(native.HasProperty("_Smoothness"))piece.smoothness=native.GetFloat("_Smoothness");
       if(native.HasProperty("_Metallic"))piece.metallic=native.GetFloat("_Metallic");
       L.LogInfo($"MP_CLOTH_NATIVE_ART layer={layer} shader={native.shader.name} tint={piece.tint} smooth={piece.smoothness:F3} metallic={piece.metallic:F3} base={(native.HasProperty("_BaseMap")?native.GetTexture("_BaseMap")?.name:"none")}");
     }
     for(int i=0;i<n;i++){
       var p=inv*(particles[start+i].pos-hips.position);var uv=item.lpk[i];
       if(!MpFinite(p,3)||!float.IsFinite(uv.x)||!float.IsFinite(uv.y)||Math.Abs(uv.x)>8||Math.Abs(uv.y)>8)throw new InvalidOperationException("Invalid cloth vertex");
       piece.vertices[i]=p;piece.uv[i]=uv;
     }
     for(int i=0;i<piece.indices.Length;i++){int index=item.lpm[i];if(index<0||index>=n)throw new InvalidOperationException("Invalid cloth index");piece.indices[i]=index;}
     snapshot.pieces.Add(piece);
   }
   if(offset!=particles.Length||snapshot.pieces.Count==0)throw new InvalidOperationException("Cloth buffer layout mismatch");
   L.LogInfo($"MP_STITCH_CAPTURE pieces={snapshot.pieces.Count} verts={offset} joints={snapshot.bones.Count}");
   return snapshot;
 }
 // The exact verified capture and body/bone mapping are the cache identity.
 // Only immutable generated meshes are shared, never the avatar's transforms,
 // materials, live native cloth, or mutable covered-body mesh.
 static readonly MultiplayerProtocol.SharedAssetCache<Mesh> mpClothMeshCache=new(96L*1024*1024,32,m=>{if(m!=null)Object.Destroy(m);});
 static readonly Dictionary<int,List<string>> mpClothMeshRefs=new();
 static string? MpClothMeshIdentity(GameObject go,string? digest,uint[] orderedJoints){
   if(digest==null||!MpDigest(digest)||!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))return null;
   var body=go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r!=null&&r.sharedMesh!=null&&r.sharedMesh.name=="Body");
   if(body==null||body.sharedMesh==null)return null;
   var ids=nodes.ToDictionary(k=>k.Value.GetInstanceID(),k=>k.Key);
   var mapping=new List<string>();
   foreach(var bone in body.bones){
     if(bone==null||!ids.TryGetValue(bone.GetInstanceID(),out uint id))return null;
     mapping.Add(id.ToString("x8")+":"+bone.name);
   }
   return digest+"|"+body.sharedMesh.GetInstanceID()+"|"+string.Join(",",orderedJoints)+"|"+string.Join(",",mapping);
 }
 static void MpReleaseClothMeshes(int id){
   if(mpClothMeshRefs.Remove(id,out var keys))foreach(var key in keys)mpClothMeshCache.Release(key);
 }
 static int MpBuildStitchedCloth(GameObject go,MpClothSnapshot snapshot,string? verifiedDigest=null){
   using var work=MpBuildStitchedClothSteps(go,snapshot,verifiedDigest).GetEnumerator();
   while(work.MoveNext()){}
   return snapshot.pieces.Count;
 }
 static IEnumerable<string> MpBuildStitchedClothSteps(GameObject go,MpClothSnapshot snapshot,string? verifiedDigest=null){
   int id=go.GetInstanceID();if(!mpRigTargets.TryGetValue(id,out var nodes))throw new InvalidOperationException("Remote skeleton missing");
   var joints=snapshot.bones.Where(b=>nodes.TryGetValue(b.Key,out var t)&&t!=null&&t.parent==go.transform).ToArray();
   if(joints.Length<5||joints.Length!=snapshot.bones.Count)throw new InvalidOperationException("Remote cloth joints missing");
   var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new InvalidOperationException("Cloth shader unavailable");
   var bones=new Il2CppReferenceArray<Transform>(joints.Length);var binds=new Il2CppStructArray<Matrix4x4>(joints.Length);
   for(int i=0;i<joints.Length;i++){
     var b=joints[i];bones[i]=nodes[b.Key];
     // Bind to the sender capture pose, not to the observer or current playback pose.
     binds[i]=Matrix4x4.TRS(b.Value.p,b.Value.q,b.Value.scale).inverse;
   }
   var orderedJoints=joints.Select(j=>j.Key).ToArray();
   string? identity=null;
   try{identity=MpClothMeshIdentity(go,verifiedDigest,orderedJoints);}
   catch(Exception ex){L.LogWarning("MP_CLOTH_CACHE_KEY_SKIPPED "+ex.GetType().Name);}
   MpBodyWeightSurface? surface=null;MpLegWeights? legWeights=null;bool prepared=false;
   var meshes=new List<Mesh>();var refs=new List<string>();var mats=new List<Material>();var children=new List<GameObject>();
   bool committed=false;
   try{
     yield return "cloth-bind";
     foreach(var piece in snapshot.pieces){
       int n=piece.vertices.Length;int transferred=0,legTransferred=0;
       string? cacheKey=identity==null?null:identity+"|"+piece.layer;
       var mesh=cacheKey==null?null:mpClothMeshCache.Acquire(cacheKey);
       if(mesh!=null){refs.Add(cacheKey!);L.LogInfo("MP_CLOTH_MESH_REUSED layer="+piece.layer);}
       else{
       if(!prepared){surface=MpCreateBodyWeightSurface(go,snapshot,orderedJoints);legWeights=new MpLegWeights(joints);prepared=true;yield return "cloth-surface";}
       mesh=new Mesh();meshes.Add(mesh);mesh.name="Independent stitched cloth "+piece.layer;
       // Fill managed arrays first, then copy each array to IL2CPP once.
       var verts=new Vector3[n*2];var uv=new Vector2[n*2];var weights=new BoneWeight[n*2];
       var nearest=new int[4];var distances=new float[4];var w=new float[4];
       double slice=MpClock;
       for(int i=0;i<n;i++){
         if(i>0&&i%64==0&&(MpClock-slice>=.003||i%512==0)){yield return "cloth-weights";slice=MpClock;}
         var p=piece.vertices[i];verts[i]=verts[i+n]=p;uv[i]=uv[i+n]=piece.uv[i];
         if(surface!=null&&surface.Sample(p,piece.layer,out var anatomical)){weights[i]=weights[i+n]=anatomical;transferred++;continue;}
         if(piece.layer==0&&legWeights!.Sample(p,out var leg)){weights[i]=weights[i+n]=leg;legTransferred++;continue;}
         Array.Fill(distances,float.MaxValue);
         for(int j=0;j<joints.Length;j++){
           var q=joints[j].Value.p;float dx=p.x-q.x,dy=p.y-q.y,dz=p.z-q.z;float d=dx*dx+dy*dy+dz*dz;
           for(int k=0;k<4;k++)if(d<distances[k]){
             for(int z=3;z>k;z--){distances[z]=distances[z-1];nearest[z]=nearest[z-1];}
             distances[k]=d;nearest[k]=j;break;
           }
         }
         float total=0;for(int k=0;k<4;k++){w[k]=1f/(distances[k]+.015f);total+=w[k];}
         weights[i]=weights[i+n]=new BoneWeight{boneIndex0=nearest[0],boneIndex1=nearest[1],boneIndex2=nearest[2],boneIndex3=nearest[3],weight0=w[0]/total,weight1=w[1]/total,weight2=w[2]/total,weight3=w[3]/total};
       }
       L.LogInfo($"MP_CLOTH_ANATOMICAL layer={piece.layer} transferred={transferred}/{n} legChain={legTransferred}/{n}");
       var indices=piece.indices;var tris=new int[indices.Length*2];
       for(int i=0;i<indices.Length;i+=3){tris[i]=indices[i];tris[i+1]=indices[i+1];tris[i+2]=indices[i+2];tris[i+indices.Length]=indices[i]+n;tris[i+1+indices.Length]=indices[i+2]+n;tris[i+2+indices.Length]=indices[i+1]+n;}
       yield return "cloth-arrays";
       mesh.vertices=new Il2CppStructArray<Vector3>(verts);mesh.uv=new Il2CppStructArray<Vector2>(uv);
       yield return "cloth-vertices";
       mesh.triangles=new Il2CppStructArray<int>(tris);mesh.bindposes=binds;mesh.boneWeights=new Il2CppStructArray<BoneWeight>(weights);
       yield return "cloth-indices";
       mesh.RecalculateNormals();mesh.RecalculateBounds();
       if(cacheKey!=null){
         mpClothMeshCache.Add(cacheKey,mesh,(long)n*2*128+(long)indices.Length*8);
         meshes.Remove(mesh);refs.Add(cacheKey);
       }
       }
       var material=new Material(shader);mats.Add(material);material.name="MP independent cloth "+(piece.layer==1?"top":"pants");
       material.SetColor("_BaseColor",piece.layer==0?Color.white:piece.tint);
       if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",piece.smoothness);
       // Native cloth metallic is not physically equivalent to URP Lit metallic.
         // Pants use diffuse artwork; fully metallic URP suppresses that artwork.
         if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",piece.layer==0?0f:piece.metallic);
         if(piece.layer==0)L.LogInfo($"MP_PANTS_SHADING metallic=0 nativeMetallic={piece.metallic:F3} smoothness={piece.smoothness:F3}");
       var child=new GameObject("Independent garment "+piece.layer);children.Add(child);child.transform.SetParent(go.transform,false);
       var dst=child.AddComponent<SkinnedMeshRenderer>();dst.sharedMesh=mesh;dst.bones=bones;dst.rootBone=go.transform;dst.sharedMaterial=material;dst.localBounds=new Bounds(Vector3.zero,new Vector3(6,6,6));dst.updateWhenOffscreen=true;
       yield return "cloth-renderer";
     }
     MpMaskBodyUnderTop(go,snapshot);
     if(!mpOwnedMeshes.TryGetValue(id,out var owned))mpOwnedMeshes[id]=owned=new();owned.AddRange(meshes);
     if(!mpOwnedMaterials.TryGetValue(id,out var materials))mpOwnedMaterials[id]=materials=new();materials.AddRange(mats);
     if(refs.Count>0){if(!mpClothMeshRefs.TryGetValue(id,out var keys))mpClothMeshRefs[id]=keys=new();keys.AddRange(refs);}
     committed=true;
     L.LogInfo($"MP_STITCH_RENDER pieces={children.Count} verts={snapshot.pieces.Sum(p=>p.vertices.Length)}");
   }finally{
     if(!committed){
       foreach(var child in children)Object.Destroy(child);foreach(var mesh in meshes)Object.Destroy(mesh);foreach(var mat in mats)Object.Destroy(mat);foreach(var key in refs)mpClothMeshCache.Release(key);
     }
   }
 }
 static void MpToggleStitchedPreview(){
   if(lastScene!=3){message="Load a mountain first.";return;}
   if(mpStitchPreview!=null){MpDestroyVisual(mpStitchPreview);mpStitchPreview=null;message="Independent cloth preview removed.";return;}
   GameObject? go=null;
   try{
     var hips=MpFindRider()??throw new InvalidOperationException("Rider not ready");
     var raw=MpCaptureStitchedCloth(hips);
     var payload=MpEncodeStitch(raw);var snapshot=MpDecodeStitch(payload);
     L.LogInfo($"MP_STITCH_ROUNDTRIP bytes={payload.Length} verts={snapshot.pieces.Sum(p=>p.vertices.Length)}");
     var frame=MpCaptureRig(hips,true);var pose=MpDecodeRig(frame);
     // Exercise the same skinned equipment constructor used by remote riders.
     go=MpBuildRig("Independent cloth diagnostic",hips,pose.Keys.ToHashSet(),MpDecodeParts(MpCaptureParts()),true,true,frame,true)
       ??throw new InvalidOperationException("Independent rider template unavailable");
     if(!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))throw new InvalidOperationException("Independent skeleton unavailable");
     foreach(var b in snapshot.bones)if(!nodes.ContainsKey(b.Key)){var t=new GameObject("Independent cloth joint").transform;t.SetParent(go.transform,false);t.localPosition=b.Value.p;t.localRotation=b.Value.q;t.localScale=b.Value.scale;nodes.Add(b.Key,t);}
     MpBuildStitchedCloth(go,snapshot);
     MpInstallIndependentEquipment(go,MpCaptureWideEquipment(),frame,true);
     MpPreviewNativeSport(go,frame);
     mpStitchPreviewRigid=MpCaptureRigid();mpStitchPreviewLook=MpLocalLook();MpApplyRemoteLook(go,mpStitchPreviewLook);
     mpStitchPreview=go;go=null;message="Independent cloth preview active (diagnostic, local only).";
   }catch(Exception ex){if(go!=null)MpDestroyVisual(go);message="Cloth preview failed: "+ex.Message;L.LogWarning("MP_STITCH_FAILED "+ex.Message);}
 }
 static GameObject? mpStitchPreview;static string? mpStitchPreviewLook,mpStitchPreviewRigid;
 static void MpStitchPreviewTick(){
   if(mpStitchPreview==null)return;
   if(lastScene!=3||mpTask!=null&&!mpTask.IsCompleted){MpDestroyVisual(mpStitchPreview);mpStitchPreview=null;return;}
   var hips=MpFindRider();if(hips==null)return;
   var cam=MpCamera();mpStitchPreview.transform.position=hips.position+(cam!=null?cam.transform.right:Vector3.right)*1.6f;
   mpStitchPreview.transform.rotation=hips.rotation;
   var frame=MpCaptureRig(hips,true);
   MpApplyRig(mpStitchPreview,frame,1);
   if(mpSportVisuals.ContainsKey(mpStitchPreview.GetInstanceID())){var pose=MpDecodeRig(frame);MpInterpolateSport(mpStitchPreview,pose,pose,1);}
   MpApplyRemoteLook(mpStitchPreview,mpStitchPreviewLook);MpApplyRemoteRigid(mpStitchPreview,mpStitchPreviewRigid);
 }
}
