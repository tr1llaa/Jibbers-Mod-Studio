using UnityEngine;
public sealed partial class MenuPlugin {
 // Transfer anatomical weights from the native body's posed surface. This is
 // still an approximate skeletal garment, not the native cloth simulation.
 sealed class MpBodyWeightSurface {
   const float CellSize=.12f;
   readonly Dictionary<(int,int,int),List<int>> grid=new();
   readonly List<Vector3> points=new();
   readonly List<BoneWeight> weights=new();
   readonly List<bool> upper=new();
   readonly float[] totals;
   static (int,int,int) Cell(Vector3 p)=>((int)MathF.Floor(p.x/CellSize),(int)MathF.Floor(p.y/CellSize),(int)MathF.Floor(p.z/CellSize));
   public MpBodyWeightSurface(int count){totals=new float[count];}
   public void Add(Vector3 p,BoneWeight w,bool top){
     var key=Cell(p);if(!grid.TryGetValue(key,out var list))grid[key]=list=new();
     list.Add(points.Count);points.Add(p);weights.Add(w);upper.Add(top);
   }
   public bool Sample(Vector3 p,int layer,out BoneWeight result){
     result=default;var (x,y,z)=Cell(p);
     int a=-1,b=-1,c=-1;float da=.24f*.24f,db=da,dc=da;
     for(int dx=-2;dx<=2;dx++)for(int dy=-2;dy<=2;dy++)for(int dz=-2;dz<=2;dz++){
       if(!grid.TryGetValue((x+dx,y+dy,z+dz),out var list))continue;
       foreach(int i in list){
         if(upper[i]!=(layer==1))continue;
         var q=points[i];float px=p.x-q.x,py=p.y-q.y,pz=p.z-q.z;float d=px*px+py*py+pz*pz;
         if(d<da){c=b;dc=db;b=a;db=da;a=i;da=d;}
         else if(d<db){c=b;dc=db;b=i;db=d;}
         else if(d<dc){c=i;dc=d;}
       }
     }
     if(a<0)return false;
     Array.Clear(totals,0,totals.Length);
     void Accumulate(int i,float distance){
       if(i<0)return;var w=weights[i];float f=1f/(distance+.0004f);
       totals[w.boneIndex0]+=w.weight0*f;totals[w.boneIndex1]+=w.weight1*f;
       totals[w.boneIndex2]+=w.weight2*f;totals[w.boneIndex3]+=w.weight3*f;
     }
     Accumulate(a,da);Accumulate(b,db);Accumulate(c,dc);
     int i0=0,i1=0,i2=0,i3=0;float w0=0,w1=0,w2=0,w3=0;
     for(int i=0;i<totals.Length;i++){float w=totals[i];
       if(w>w0){i3=i2;w3=w2;i2=i1;w2=w1;i1=i0;w1=w0;i0=i;w0=w;}
       else if(w>w1){i3=i2;w3=w2;i2=i1;w2=w1;i1=i;w1=w;}
       else if(w>w2){i3=i2;w3=w2;i2=i;w2=w;}
       else if(w>w3){i3=i;w3=w;}
     }
     float sum=w0+w1+w2+w3;if(sum<=0)return false;
     result=new BoneWeight{boneIndex0=i0,boneIndex1=i1,boneIndex2=i2,boneIndex3=i3,weight0=w0/sum,weight1=w1/sum,weight2=w2/sum,weight3=w3/sum};return true;
   }
 }
 // The native body has little or no lower-leg surface to sample. Bind
 // trousers to the actual sender hip/thigh/shin/foot chains instead.
 sealed class MpLegWeights {
   readonly Vector3[] positions;
   readonly int hip;
   readonly int[][] chains;
   readonly bool valid;
   public MpLegWeights(KeyValuePair<uint,(Vector3 p,Quaternion q,Vector3 scale)>[] joints){
     positions=joints.Select(x=>x.Value.p).ToArray();
     int Joint(string name)=>Array.FindIndex(joints,x=>x.Key==MpHashText("joint/QuickRigCharacter_"+name));
     hip=Joint("Hips");chains=new[]{new[]{Joint("LeftUpLeg"),Joint("LeftLeg"),Joint("LeftFoot")},new[]{Joint("RightUpLeg"),Joint("RightLeg"),Joint("RightFoot")}};valid=hip>=0&&chains.All(c=>c.All(i=>i>=0));
   }
   public bool Sample(Vector3 p,out BoneWeight w){
     w=default;if(!valid)return false;
     float Distance(Vector3 a,Vector3 b,out float t){var ab=b-a;t=Math.Clamp(Vector3.Dot(p-a,ab)/Math.Max(.000001f,ab.sqrMagnitude),0,1);return (p-(a+ab*t)).sqrMagnitude;}
     float best=float.MaxValue,tBest=0;int[]? chain=null;int segment=0;
     foreach(var c in chains)for(int k=0;k<2;k++){
       float d=Distance(positions[c[k]],positions[c[k+1]],out var t);
       if(d<best){best=d;chain=c;segment=k;tBest=t;}
     }
     if(chain==null)return false;
     // Anchor the waistband to hips; blend along one leg, never across
     // opposite thighs merely because a crouched pose brings them together.
     float thigh=segment==0?1-Mathf.SmoothStep(0,1,Math.Clamp((tBest-.45f)/.55f,0,1)):0;
     float foot=segment==1?Mathf.SmoothStep(0,1,Math.Clamp((tBest-.70f)/.30f,0,1)):0;
     float waist=segment==0?1-Mathf.SmoothStep(0,1,Math.Clamp((tBest+.04f)/.40f,0,1)):0;
     thigh*=1-waist;foot*=1-waist;float shin=Math.Max(0,1-waist-thigh-foot);
     w=new BoneWeight{boneIndex0=hip,boneIndex1=chain[0],boneIndex2=chain[1],boneIndex3=chain[2],weight0=waist,weight1=thigh,weight2=shin,weight3=foot};
     return true;
   }
 }
 static MpBodyWeightSurface? MpCreateBodyWeightSurface(GameObject go,MpClothSnapshot snapshot,uint[] jointIds){
   try{
     var body=go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r!=null&&r.sharedMesh!=null&&r.sharedMesh.name=="Body");
     if(body==null||body.sharedMesh.vertexCount>5000||!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))return null;
     var mesh=body.sharedMesh;var verts=mesh.vertices;var weights=mesh.boneWeights;var binds=mesh.bindposes;var bones=body.bones;
     if(verts.Length!=weights.Length||binds.Length!=bones.Length)return null;
     var ids=nodes.ToDictionary(k=>k.Value.GetInstanceID(),k=>k.Key);
     var remap=new int[bones.Length];var matrices=new Matrix4x4[bones.Length];var upper=new bool[bones.Length];
     for(int i=0;i<bones.Length;i++){
       if(bones[i]==null||!ids.TryGetValue(bones[i].GetInstanceID(),out var id)||!snapshot.bones.TryGetValue(id,out var pose))return null;
       remap[i]=Array.IndexOf(jointIds,id);if(remap[i]<0)return null;
       matrices[i]=Matrix4x4.TRS(pose.p,pose.q,pose.scale)*binds[i];
       var name=bones[i].name.ToLowerInvariant();
       upper[i]=!name.Contains("leg")&&!name.Contains("foot")&&!name.Contains("toe")&&!name.Contains("hips");
     }
     var surface=new MpBodyWeightSurface(jointIds.Length);
     for(int i=0;i<verts.Length;i++){
       var w=weights[i];var v=verts[i];var p=Vector3.zero;float top=0;
       bool Valid(int b)=>b>=0&&b<bones.Length;
       if(!Valid(w.boneIndex0)||!Valid(w.boneIndex1)||!Valid(w.boneIndex2)||!Valid(w.boneIndex3))continue;
       void Acc(int b,float f){if(f<=0)return;p+=matrices[b].MultiplyPoint3x4(v)*f;if(upper[b])top+=f;}
       Acc(w.boneIndex0,w.weight0);Acc(w.boneIndex1,w.weight1);Acc(w.boneIndex2,w.weight2);Acc(w.boneIndex3,w.weight3);
       if(!MpFinite(p,3))continue;
       // Map original body influences to the independent cloth skeleton.
       w.boneIndex0=remap[w.boneIndex0];w.boneIndex1=remap[w.boneIndex1];w.boneIndex2=remap[w.boneIndex2];w.boneIndex3=remap[w.boneIndex3];
       surface.Add(p,w,top>=.5f);
     }
     return surface;
   }catch(Exception ex){L.LogWarning("MP_CLOTH_SURFACE_FAILED "+ex.GetType().Name);return null;}
 }
}
