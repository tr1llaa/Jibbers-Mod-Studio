using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 static readonly Dictionary<int,List<Material>> mpOwnedMaterials=new();
 static int MpAddClothing(GameObject go,Transform hips,Func<Transform,Transform> node,List<Mesh> owned){
   if(mpRigController==null)return 0;
   foreach(var manager in Resources.FindObjectsOfTypeAll<ClothManager>()){
     if(manager==null||!manager.gameObject.activeInHierarchy||!manager.gameObject.scene.IsValid()||manager.lkr!=mpRigController)continue;
     var buffer=manager.llg;
     if(buffer==null||buffer.stride!=48||buffer.count<10||buffer.count>50000)continue;
     var particles=new Il2CppStructArray<ClothParticle>(buffer.count);
     buffer.GetData(new Il2CppSystem.Array(particles.Pointer));
     Vector3 average=Vector3.zero;
     for(int i=0;i<particles.Length;i++)average+=particles[i].pos;
     average/=particles.Length;
     var anchor=manager.lkt;
     L.LogInfo($"MP_CLOTH_GPU count={particles.Length} center={average} anchor={(anchor!=null?anchor.position.ToString():"none")} hip={hips.position}");
     var inv=Quaternion.Inverse(hips.rotation);
     Func<Vector3,Vector3> world;
     if((average-hips.position).sqrMagnitude<16)world=p=>p;
     else if(anchor!=null&&(anchor.TransformPoint(average)-hips.position).sqrMagnitude<16)world=p=>anchor.TransformPoint(p);
     else if(average.sqrMagnitude<16)world=p=>hips.position+p;
     else{L.LogWarning("MP_CLOTH_COORDINATES_UNRECOGNIZED");continue;}
     var sourceBones=mpRigSources.Values.Where(t=>t!=null&&t.name.Contains("QuickRig")&&t.gameObject.activeInHierarchy).Distinct().ToArray();
     if(sourceBones.Length<5)continue;
     var bones=new Il2CppReferenceArray<Transform>(sourceBones.Length);
     var binds=new Il2CppStructArray<Matrix4x4>(sourceBones.Length);
     var locations=new Vector3[sourceBones.Length];
     for(int i=0;i<sourceBones.Length;i++){
       bones[i]=node(sourceBones[i]);binds[i]=bones[i].worldToLocalMatrix*go.transform.localToWorldMatrix;
       locations[i]=inv*(sourceBones[i].position-hips.position);
     }
     if(!mpOwnedMaterials.TryGetValue(go.GetInstanceID(),out var materials))mpOwnedMaterials[go.GetInstanceID()]=materials=new List<Material>();
     var shader=Shader.Find("Universal Render Pipeline/Lit");
     if(shader==null)shader=Shader.Find("Custom/CustomObjectLit");
     if(shader==null){L.LogWarning("MP_CLOTH_NO_SHADER");return 0;}
     int offset=0,created=0;
     foreach(var item in manager.ljx){
       if(item==null||item.lpd==null)continue;
       int n=item.lpd.Length,start=offset;offset+=n;
       if(n<10||offset>particles.Length||item.lpm==null||item.lpk==null||item.lpk.Length!=n)continue;
       var mesh=new Mesh();owned.Add(mesh);
       var verts=new Il2CppStructArray<Vector3>(n*2);
       var uv=new Il2CppStructArray<Vector2>(n*2);
       var weights=new Il2CppStructArray<BoneWeight>(n*2);
       for(int i=0;i<n;i++){
         var pos=inv*(world(particles[start+i].pos)-hips.position);
         verts[i]=verts[i+n]=pos;uv[i]=uv[i+n]=item.lpk[i];
         var best=new int[4];var distances=new float[]{float.MaxValue,float.MaxValue,float.MaxValue,float.MaxValue};
         for(int j=0;j<locations.Length;j++){
           var d=(pos-locations[j]).sqrMagnitude;
           for(int k=0;k<4;k++)if(d<distances[k]){
             for(int z=3;z>k;z--){distances[z]=distances[z-1];best[z]=best[z-1];}
             distances[k]=d;best[k]=j;break;
           }
         }
         var w=new float[4];float sum=0;
         for(int j=0;j<4;j++){w[j]=1f/(distances[j]+.015f);sum+=w[j];}
         weights[i]=weights[i+n]=new BoneWeight{boneIndex0=best[0],boneIndex1=best[1],boneIndex2=best[2],boneIndex3=best[3],
             weight0=w[0]/sum,weight1=w[1]/sum,weight2=w[2]/sum,weight3=w[3]/sum};
       }
       var indices=item.lpm;int len=indices.Length;
       if(len%3!=0)continue;
       var tri=new Il2CppStructArray<int>(len*2);
       bool valid=true;
       for(int i=0;i<len;i+=3){
         int a=indices[i],b=indices[i+1],c=indices[i+2];
         if(a<0||b<0||c<0||a>=n||b>=n||c>=n){valid=false;break;}
         tri[i]=a;tri[i+1]=b;tri[i+2]=c;tri[len+i]=a+n;tri[len+i+1]=c+n;tri[len+i+2]=b+n;
       }
       if(!valid)continue;
       mesh.vertices=verts;mesh.uv=uv;mesh.triangles=tri;mesh.bindposes=binds;mesh.boneWeights=weights;
       mesh.RecalculateNormals();mesh.RecalculateBounds();
       var mat=new Material(shader);mat.name="MP material cloth "+created;materials.Add(mat);
       var original=manager.lka.Count>created?manager.lka[created]:null;
       if(original!=null){
         foreach(var prop in new[]{"_BaseMap","_MainTex","_NormalMap","_BumpMap"})if(original.HasProperty(prop)&&mat.HasProperty(prop))mat.SetTexture(prop,original.GetTexture(prop));
         foreach(var prop in new[]{"_BaseColor","_Color"})if(original.HasProperty(prop)&&mat.HasProperty(prop))mat.SetColor(prop,original.GetColor(prop));
       }
       var piece=new GameObject("Remote garment "+created);piece.transform.SetParent(go.transform,false);
       var dst=piece.AddComponent<SkinnedMeshRenderer>();if(dst==null)throw new InvalidOperationException("Cloth renderer unavailable");
       dst.sharedMesh=mesh;dst.bones=bones;dst.rootBone=node(hips);dst.sharedMaterial=mat;dst.localBounds=new Bounds(Vector3.zero,new Vector3(8,8,8));dst.updateWhenOffscreen=true;
       L.LogInfo($"MP_CLOTH_CREATED item={created} vertices={verts.Length} bounds={mesh.bounds} shader={shader.name} material={(original!=null?original.name:"none")}");
       created++;
     }
     return created;
   }
   L.LogWarning("MP_CLOTH_NOT_FOUND");
   return 0;
 }
}
