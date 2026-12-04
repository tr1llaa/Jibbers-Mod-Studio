using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 // Conservative per-avatar body occlusion. Only remove triangles fully covered
 // by the sender's upper garment in its capture pose; never mutate stock mesh.
 static void MpMaskBodyUnderTop(GameObject go,MpClothSnapshot snapshot){
   var top=snapshot.pieces.FirstOrDefault(p=>p.layer==1);if(top==null)return;
   var body=go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r!=null&&r.sharedMesh!=null&&r.sharedMesh.name=="Body");
   if(body==null){L.LogInfo("MP_BODY_COVERAGE_SKIP no body");return;}
   Mesh? copy=null;
   try{
     var mesh=body.sharedMesh;if(mesh.subMeshCount<1||mesh.subMeshCount>8||mesh.vertexCount>5000){L.LogInfo($"MP_BODY_COVERAGE_SKIP mesh submeshes={mesh.subMeshCount} vertices={mesh.vertexCount}");return;}
     var vertices=mesh.vertices;var weights=mesh.boneWeights;var bind=mesh.bindposes;var bones=body.bones;
     if(vertices.Length!=weights.Length||bind.Length!=bones.Length){L.LogInfo($"MP_BODY_COVERAGE_SKIP weights={weights.Length} vertices={vertices.Length} bind={bind.Length} bones={bones.Length}");return;}
     var matrices=new Matrix4x4[bones.Length];var eligible=new bool[bones.Length];
     if(!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))return;
     var ids=nodes.ToDictionary(k=>k.Value.GetInstanceID(),k=>k.Key);
     for(int i=0;i<bones.Length;i++){
       if(bones[i]==null||!ids.TryGetValue(bones[i].GetInstanceID(),out var id)||!snapshot.bones.TryGetValue(id,out var joint)){L.LogInfo("MP_BODY_COVERAGE_SKIP joint "+i);return;}
       matrices[i]=Matrix4x4.TRS(joint.p,joint.q,joint.scale)*bind[i];
       string name=bones[i].name.ToLowerInvariant();
       eligible[i]=(name.Contains("spine")||name.Contains("shoulder")||name.Contains("arm")||name.Contains("hips"))&&!name.Contains("hand")&&!name.Contains("neck")&&!name.Contains("head");
     }
     // Spatial bins keep one-time coverage testing cheap on larger garments.
     const float cell=.10f;
     (int,int,int) Cell(Vector3 p)=>(Mathf.FloorToInt(p.x/cell),Mathf.FloorToInt(p.y/cell),Mathf.FloorToInt(p.z/cell));
     var grid=new Dictionary<(int,int,int),List<Vector3>>();
     foreach(var p in top.vertices){var k=Cell(p);if(!grid.TryGetValue(k,out var list))grid[k]=list=new();list.Add(p);}
     var covered=new bool[vertices.Length];
     for(int i=0;i<vertices.Length;i++){
       var w=weights[i];var v=vertices[i];float influence=0;Vector3 p=Vector3.zero;bool valid=true;
       void Add(int b,float weight){if(weight<=0)return;if(b<0||b>=matrices.Length){valid=false;return;}p+=matrices[b].MultiplyPoint3x4(v)*weight;if(eligible[b])influence+=weight;}
       Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
       if(!valid||influence<.80f)continue;
       var (x,y,z)=Cell(p);float best=.10f*.10f;
       for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++)
         if(grid.TryGetValue((x+dx,y+dy,z+dz),out var points))foreach(var q in points)best=Math.Min(best,(p-q).sqrMagnitude);
       covered[i]=best<.10f*.10f;
     }
     var kept=new List<int[]>();int total=0,removed=0;
     for(int sub=0;sub<mesh.subMeshCount;sub++){
       var tris=mesh.GetTriangles(sub);var keep=new List<int>(tris.Length);
       for(int i=0;i+2<tris.Length;i+=3){int a=tris[i],b=tris[i+1],c=tris[i+2];if(covered[a]&&covered[b]&&covered[c])continue;keep.Add(a);keep.Add(b);keep.Add(c);}
       total+=tris.Length/3;removed+=(tris.Length-keep.Count)/3;kept.Add(keep.ToArray());
     }
     if(removed==0||removed>total*3/4){L.LogInfo($"MP_BODY_COVERAGE_SKIP removed={removed}/{total} covered={covered.Count(x=>x)} eligible={eligible.Count(x=>x)}");return;}
     copy=Object.Instantiate(mesh).TryCast<Mesh>();if(copy==null)return;copy.name="Independent covered body";
     for(int sub=0;sub<kept.Count;sub++)copy.SetTriangles(new Il2CppStructArray<int>(kept[sub]),sub,false);
     if(!mpOwnedMeshes.TryGetValue(go.GetInstanceID(),out var owned))mpOwnedMeshes[go.GetInstanceID()]=owned=new();
     owned.Add(copy);body.sharedMesh=copy;copy=null;
     L.LogInfo($"MP_BODY_COVERAGE removed={removed}/{total}");
   }catch(Exception ex){L.LogWarning("MP_BODY_COVERAGE_FAILED "+ex.GetType().Name);}
   finally{if(copy!=null)Object.Destroy(copy);}
 }
}
