using UnityEngine;
using System.Text.Json;
public sealed partial class MenuPlugin {
 sealed class ModelFit {
   public float x{get;set;} public float y{get;set;} public float z{get;set;}
   public float pitch{get;set;} public float yaw{get;set;} public float roll{get;set;}
   public float scale{get;set;}=1;public int version{get;set;} public bool reverseFacing{get;set;}
 }
 static Dictionary<string,ModelFit>? modelFits,defaultModelFits;
 static string FitFile=>Path.Combine(Root,"model-fit.json");
 static Dictionary<string,ModelFit> ReadFitMap(string path){
   try{if(File.Exists(path)&&new FileInfo(path).Length<=1024*1024)return JsonSerializer.Deserialize<Dictionary<string,ModelFit>>(File.ReadAllText(path))??new();}catch{}
   return new(StringComparer.OrdinalIgnoreCase);
 }
 static bool HasManualFit(ModelFit f)=>f.version>0||Math.Abs(f.x)+Math.Abs(f.y)+Math.Abs(f.z)+Math.Abs(f.pitch)+Math.Abs(f.yaw)+Math.Abs(f.roll)+Math.Abs(f.scale-1)>0.00001f;
 static ModelFit GetRigidFit(RigidInstance r){
   modelFits??=ReadFitMap(FitFile);
   defaultModelFits??=ReadFitMap(Path.Combine(Path.GetDirectoryName(Bridge)!,"rigid-fit-defaults.json"));
   if(modelFits.TryGetValue(r.fitIdentity,out var exact)&&exact!=null)return exact;
   // Migrate actual legacy adjustments without changing the user's verified appearance.
   if(modelFits.TryGetValue(r.entry.parent,out var old)&&old!=null&&HasManualFit(old)&&(!defaultModelFits.Keys.Any(k=>k.StartsWith(r.entry.parent+"-",StringComparison.OrdinalIgnoreCase))||defaultModelFits.ContainsKey(r.fitIdentity))){
     modelFits[r.fitIdentity]=old;modelFits.Remove(r.entry.parent);return old;
   }
   if(defaultModelFits.TryGetValue(r.fitIdentity,out var shipped)&&shipped!=null){
     modelFits[r.fitIdentity]=new ModelFit{x=shipped.x,y=shipped.y,z=shipped.z,pitch=shipped.pitch,yaw=shipped.yaw,roll=shipped.roll,scale=shipped.scale,version=shipped.version,reverseFacing=shipped.reverseFacing};
     return modelFits[r.fitIdentity];
   }
   return modelFits[r.fitIdentity]=new ModelFit{version=2};
 }
 static float SafeFit(float x,float min,float max,float fallback=0)=>float.IsFinite(x)?Math.Clamp(x,min,max):fallback;
 static void ApplyRigidFit(RigidInstance r){
   var f=GetRigidFit(r);var t=r.root.transform;
   var legacy=f.version==0;
   t.localPosition=(legacy?Vector3.zero:r.autoPosition)+new Vector3(SafeFit(f.x,-.15f,.15f),SafeFit(f.y,-.15f,.15f),SafeFit(f.z,-.15f,.15f));
   t.localRotation=(legacy?Quaternion.Euler(0,180,0):r.autoRotation)*Quaternion.Euler(SafeFit(f.pitch,-180,180),SafeFit(f.yaw,-180,180),SafeFit(f.roll,-180,180));
   t.localScale=Vector3.one*SafeFit(f.scale,.75f,1.25f,1);
   if(r.entry.slot=="poles"&&r.poleAxisVerified&&f.reverseFacing){
     var axis=r.poleAxis;var pivot=r.polePivot;
     var delta=Quaternion.AngleAxis(180,axis);t.localPosition=pivot+delta*(t.localPosition-pivot);t.localRotation=delta*t.localRotation;
   }
 }
 static void SaveRigidFits(){
   try{
     var path=FitFile;var tmp=path+".tmp";
     File.WriteAllText(tmp,JsonSerializer.Serialize(modelFits));File.Move(tmp,path,true);
   }catch(Exception ex){message="Fit applied, but save failed: "+ex.Message;}
 }
 static void BuildRigidFitRows(string slot){gizmoSlot=slot;
   if(!rigidActive.TryGetValue(slot,out var r)||r.root==null){AddStatus("Equip a model before adjusting fit","",()=>{fittingModel=false;});return;}
   var f=GetRigidFit(r);
   void Change(Action change){change();ApplyRigidFit(r);SaveRigidFits();message="Fit updated for "+r.entry.name+" (shared by its variants).";}
   void Axis(string name,Func<float> get,Action<float> set,float step,float min,float max,string format){
     AddStatus(name+"  -",get().ToString(format),()=>Change(()=>set(Math.Clamp(get()-step,min,max))));
     AddStatus(name+"  +",get().ToString(format),()=>Change(()=>set(Math.Clamp(get()+step,min,max))));
   }
   if(r.entry.slot=="poles"&&r.poleAxisVerified)AddStatus("Flip pole around forearm",f.reverseFacing?"REVERSED":"AUTHORED",()=>Change(()=>f.reverseFacing=!f.reverseFacing));
   Axis("Sideways",()=>f.x,v=>f.x=v,.0025f,-.15f,.15f,"0.0000 m");
   Axis("Height",()=>f.y,v=>f.y=v,.0025f,-.15f,.15f,"0.0000 m");
   Axis("Depth",()=>f.z,v=>f.z=v,.0025f,-.15f,.15f,"0.0000 m");
   Axis("Pitch",()=>f.pitch,v=>f.pitch=v,1,-180,180,"0 deg");
   Axis("Yaw",()=>f.yaw,v=>f.yaw=v,1,-180,180,"0 deg");
   Axis("Roll",()=>f.roll,v=>f.roll=v,1,-180,180,"0 deg");
   Axis("Scale",()=>f.scale,v=>f.scale=v,.01f,.75f,1.25f,"0.00x");
   AddStatus("Reset to automatic fit","RESET",()=>Change(()=>{f.x=f.y=f.z=f.pitch=f.yaw=f.roll=0;f.scale=1;f.version=3;f.reverseFacing=r.entry.parent=="7a3d412f-6a33-4bd6-ba10-6e61fa26ffa3";}));
 }
}
