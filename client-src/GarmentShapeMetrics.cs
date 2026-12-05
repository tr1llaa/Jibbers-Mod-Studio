using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

internal static class GarmentShapeMetrics {
 internal readonly record struct Result(int Edges,float Median,float P95,float AreaRatio) {
   public bool Acceptable=>Median>=.75f&&Median<=1.20f&&P95<=1.80f&&AreaRatio>=.65f&&AreaRatio<=1.45f;
 }
 internal static Result Measure(Vector3[] before,Vector3[] after,int[] indices){
   if(before.Length!=after.Length||indices.Length%3!=0)throw new ArgumentException("Topology mismatch");
   var seen=new HashSet<(int,int)>();var ratios=new List<float>();double originalArea=0,updatedArea=0;
   for(int i=0;i<indices.Length;i+=3){
     int a=indices[i],b=indices[i+1],c=indices[i+2];
     foreach(int v in new[]{a,b,c})if(v<0||v>=before.Length)throw new ArgumentException("Invalid triangle index");
     float oldArea=Vector3.Cross(before[b]-before[a],before[c]-before[a]).Length();
     float newArea=Vector3.Cross(after[b]-after[a],after[c]-after[a]).Length();
     if(!float.IsFinite(oldArea)||!float.IsFinite(newArea))throw new ArgumentException("Non-finite triangle area");
     originalArea+=oldArea;updatedArea+=newArea;
     for(int j=0;j<3;j++){
       int x=indices[i+j],y=indices[i+(j+1)%3];
       if(!seen.Add((Math.Min(x,y),Math.Max(x,y))))continue;
       float l=Vector3.Distance(before[x],before[y]),n=Vector3.Distance(after[x],after[y]);
       if(!float.IsFinite(l)||!float.IsFinite(n))throw new ArgumentException("Non-finite edge");
       if(l>.003f)ratios.Add(n/l);
     }
   }
   if(ratios.Count<30||originalArea<.0001)throw new ArgumentException("Insufficient garment shape evidence");
   ratios.Sort();
   return new Result(ratios.Count,ratios[ratios.Count/2],ratios[(int)((ratios.Count-1)*.95f)],(float)(updatedArea/originalArea));
 }
}
