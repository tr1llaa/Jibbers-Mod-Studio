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
   System.Numerics.Vector3[] Convert(Vector3[] vertices)=>vertices.Select(v=>new System.Numerics.Vector3(v.x,v.y,v.z)).ToArray();
   var m=GarmentShapeMetrics.Measure(Convert(a.vertices),Convert(b.vertices),a.indices);
   L.LogInfo($"WARDROBE_SHAPE_AUDIT layer={layer} edges={m.Edges} median={m.Median:F3} p95={m.P95:F3} areaRatio={m.AreaRatio:F3} extentBefore={WardrobeShapeExtent(a)} extentAfter={WardrobeShapeExtent(b)}");
   // Detect stretching and surface area inflation; unfolding without stretching still requires visual checks.
   if(!m.Acceptable)throw new InvalidOperationException("Unchanged garment failed shape audit: "+layer);
 }
 static void WardrobeLogShape(MpClothSnapshot snapshot,string phase){
   foreach(var p in snapshot.pieces)L.LogInfo($"WARDROBE_SHAPE_{phase} layer={p.layer} count={p.vertices.Length} extent={WardrobeShapeExtent(p)}");
 }
}
