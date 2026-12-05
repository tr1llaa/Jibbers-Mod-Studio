using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
public sealed partial class MenuPlugin {
 static Dictionary<int,ClothShapeData[]>? wardrobeFitBaseline;
 static Dictionary<int,ClothShapeData[]> WardrobeCaptureShapeFit(ClothManager m){
   if(m.lnd==null||m.ljx==null||m.lnd.Count<1||m.lnd.Count>128)throw new InvalidOperationException("Cloth shape data unavailable");
   // Fail before touching the live outfit unless CPU/GPU shape identity is proven.
   var (_,verified)=WardrobeShapeBuffer(m);
   var result=new Dictionary<int,ClothShapeData[]>();
   for(int piece=0;piece<m.ljx.Count;piece++){
     var values=new List<ClothShapeData>();for(int i=0;i<m.lnd.Count;i++){var p=verified[i];if(!float.IsFinite(p.bagginess)||p.bagginess<0||p.bagginess>2||p.piece>=m.ljx.Count)throw new InvalidOperationException("Invalid native shape fit");if(p.piece==piece)values.Add(p);}
     if(values.Count==0||!result.TryAdd(m.ljx[piece].lpb.lpy,values.ToArray()))throw new InvalidOperationException("Ambiguous shape mapping");
   }
   return result;
 }
 static bool WardrobeShapeEquals(ClothShapeData a,ClothShapeData b)=>a.bagginess==b.bagginess&&a.radius==b.radius&&a.drag==b.drag&&a.friction==b.friction&&a.spacing==b.spacing&&a.layer==b.layer&&a.piece==b.piece&&a.stack==b.stack&&a.carried==b.carried&&a.pushable==b.pushable&&a.obstacle==b.obstacle;
 static (ComputeBuffer buffer,Il2CppStructArray<ClothShapeData> data) WardrobeShapeBuffer(ClothManager m){
   var candidates=new[]{m.llg,m.llh,m.lli,m.llj,m.llk,m.lll,m.llm,m.lln,m.llo,m.llp,m.llq,m.llr,m.lls,m.llt,m.llu,m.llv};
   ComputeBuffer? selected=null;Il2CppStructArray<ClothShapeData>? selectedData=null;
   foreach(var b in candidates){
     if(b==null||b.stride!=44||b.count!=m.lnd.Count)continue;
     var data=new Il2CppStructArray<ClothShapeData>(b.count);b.GetData(new Il2CppSystem.Array(data.Pointer));bool match=true;
     for(int i=0;i<data.Length;i++)if(!WardrobeShapeEquals(data[i],m.lnd[i])){match=false;break;}
     if(!match)continue;if(selected!=null)throw new InvalidOperationException("Ambiguous shape GPU buffer");selected=b;selectedData=data;
   }
   if(selected==null||selectedData==null)throw new InvalidOperationException("Native shape GPU buffer not verified");
   return(selected,selectedData);
 }
 static void WardrobeRestoreShapeFit(ClothManager m,Dictionary<int,ClothShapeData[]> wanted){
   // Restore only the bagginess parameter; all authored geometry and other solver fields stay unchanged.
   var (buffer,data)=WardrobeShapeBuffer(m);
   var indices=new Dictionary<int,List<int>>();
   for(int i=0;i<data.Length;i++){
     var s=data[i];if(s.piece>=m.ljx.Count)throw new InvalidOperationException("Invalid shape piece index");
     int layer=m.ljx[(int)s.piece].lpb.lpy;if(!indices.TryGetValue(layer,out var list))indices[layer]=list=new();list.Add(i);
   }
   var updates=new List<(int i,ClothShapeData value)>();
   foreach(var p in wanted){
     if(!indices.TryGetValue(p.Key,out var list)||list.Count!=p.Value.Length)throw new InvalidOperationException("Preserved garment shape count differs");
     for(int j=0;j<list.Count;j++){
       int i=list[j];var current=data[i];var old=p.Value[j];
       if(current.layer!=old.layer||Math.Abs(current.spacing-old.spacing)>.00001f||Math.Abs(current.radius-old.radius)>.00001f||!float.IsFinite(old.bagginess)||old.bagginess<0||old.bagginess>2)throw new InvalidOperationException("Preserved shape identity differs");
       current.bagginess=old.bagginess;updates.Add((i,current));
     }
   }
   foreach(var u in updates){data[u.i]=u.value;m.lnd[u.i]=u.value;}
   buffer.SetData(new Il2CppSystem.Array(data.Pointer));
   var verified=new Il2CppStructArray<ClothShapeData>(data.Length);buffer.GetData(new Il2CppSystem.Array(verified.Pointer));
   for(int i=0;i<data.Length;i++)if(!WardrobeShapeEquals(data[i],verified[i]))throw new InvalidOperationException("GPU shape fit readback mismatch");
   L.LogInfo($"WARDROBE_SHAPE_FIT_RESTORED shapes={updates.Count} layers={string.Join(",",wanted.Keys)}");
 }
}
