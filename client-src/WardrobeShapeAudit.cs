using UnityEngine;
public sealed partial class MenuPlugin {
 // A count match cannot establish that the original garment retained its shape.
 static MpClothSnapshot? wardrobeBaselineShape;
 static string WardrobeShapeExtent(MpClothPiece p){
   var min=p.vertices[0];var max=min;
   foreach(var v in p.vertices){min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
   return (max-min).ToString("F3");
 }
 static void WardrobeAuditShape(MpClothSnapshot before,MpClothSnapshot after,int layer){
   var a=before.pieces.Single(x=>x.layer==layer);var b=after.pieces.Single(x=>x.layer==layer);
   if(a.vertices.Length!=b.vertices.Length||!a.indices.SequenceEqual(b.indices))throw new InvalidOperationException("Unchanged garment topology differs: "+layer);
   var ratios=new List<float>();var seen=new HashSet<(int,int)>();
   for(int i=0;i<a.indices.Length;i+=3){
     for(int j=0;j<3;j++){
       int x=a.indices[i+j],y=a.indices[i+(j+1)%3];
       if(!seen.Add((Math.Min(x,y),Math.Max(x,y))))continue;
       float l=Vector3.Distance(a.vertices[x],a.vertices[y]),n=Vector3.Distance(b.vertices[x],b.vertices[y]);
       if(!float.IsFinite(l)||!float.IsFinite(n))throw new InvalidOperationException("Non-finite garment edge");
       if(l>.003f)ratios.Add(n/l);
     }
   }
   if(ratios.Count<30)throw new InvalidOperationException("Insufficient garment shape evidence");
   ratios.Sort();float median=ratios[ratios.Count/2],p95=ratios[(int)((ratios.Count-1)*.95f)];
   L.LogInfo($"WARDROBE_SHAPE_AUDIT layer={layer} edges={ratios.Count} median={median:F3} p95={p95:F3} extentBefore={WardrobeShapeExtent(a)} extentAfter={WardrobeShapeExtent(b)}");
   // Conservative provisional thresholds: reject gross mesh stretching, not ordinary articulation.
   // Unfolding/bagginess without edge stretch still needs visual validation.
   if(median>1.20f||median<.75f||p95>1.80f)throw new InvalidOperationException("Unchanged garment failed shape audit: "+layer);
 }
 static void WardrobeLogShape(MpClothSnapshot snapshot,string phase){
   foreach(var p in snapshot.pieces)L.LogInfo($"WARDROBE_SHAPE_{phase} layer={p.layer} count={p.vertices.Length} extent={WardrobeShapeExtent(p)}");
 }
}
