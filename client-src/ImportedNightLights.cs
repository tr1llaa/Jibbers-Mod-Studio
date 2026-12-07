using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed partial class MenuPlugin {
 // The existing importer roots are deterministic; never enumerate native sun, UI, rider or stock map lights.
 sealed class ImportedLamp {
  public Light Light;
  public readonly bool Eligible;
  public readonly LightShadows Shadows;
  public ImportedLamp(Light light,bool eligible){Light=light;Eligible=eligible;Shadows=light.shadows;}
 }
 static readonly List<ImportedLamp> importedLamps=new();
 static int importedScene=int.MinValue;
 static float importedNext;
 static bool importedFault,importedNight;
 static int importedActive;
 static bool importedDiagnostic;
 static string ImportedNightStatus=>importedFault?"UNAVAILABLE":importedLamps.Count==0?"NO IMPORTED LIGHTS":importedNight?$"NIGHT / {importedActive} ACTIVE":"DAY / OFF";
 static bool ImportedAncestor(Transform t,string root){
  for(var p=t.parent;p!=null;p=p.parent)if(p.name==root)return true;
  return false;
 }
 static void ImportedOff(){
  foreach(var x in importedLamps)if(x.Light!=null)x.Light.enabled=false;
  importedActive=0;importedNight=false;
 }
 static void ImportedNightTick(EnvironmentManager env){
  if(importedFault)return;
  try{
   var scene=SceneManager.GetActiveScene();
   if(scene.buildIndex!=3){ImportedOff();importedLamps.Clear();importedScene=int.MinValue;return;}
   if(env==null||!env.isActiveAndEnabled||(EnvironmentManager.nyl!=null&&EnvironmentManager.nyl!=env))return;
   if(importedScene!=scene.handle){
    ImportedOff();importedLamps.Clear();
    importedScene=scene.handle;importedNext=0;importedDiagnostic=false;
    foreach(var l in Resources.FindObjectsOfTypeAll<Light>()){
     if(l==null||l.gameObject.scene.handle!=scene.handle)continue;
     string name=l.gameObject.name;
     bool custom=(name=="JMS night light"||name=="JMS unsupported light"||name=="map light")&&ImportedAncestor(l.transform,"Fractal Point lights");
     bool prefab=name.StartsWith("Builtin rail / ",StringComparison.Ordinal)&&ImportedAncestor(l.transform,"Fractal Point colliders");
     if(!custom&&!prefab)continue;
     // Older bundles have no way to distinguish invalid suppressed spotlights from
     // valid ones. Only restore legacy custom lights that were originally enabled.
     bool eligible=(prefab||name=="JMS night light"||(name=="map light"&&l.enabled))
       &&(l.type==LightType.Point||l.type==LightType.Spot)&&float.IsFinite(l.intensity)&&l.intensity>0&&float.IsFinite(l.range)&&l.range>0;
     importedLamps.Add(new ImportedLamp(l,eligible));l.enabled=false;
     if(eligible){l.intensity=Math.Min(l.intensity,120);l.range=Math.Min(l.range,80);}
    }
    L.LogInfo($"IMPORTED_NIGHT_DISCOVER total={importedLamps.Count} eligible={importedLamps.Count(x=>x.Eligible)}");
   }
   // Use the native sky material, not the optional custom skybox. Missing or invalid
   // state fails closed. Native logs establish blend=0/day, blend=1/night.
   var sky=env.sto;
   bool night=false;
   if(sky!=null&&sky.HasProperty("_DayNightBlend")&&sky.HasProperty("_SunDirection")){
    var sun=sky.GetVector("_SunDirection");
    night=JibbersGraphics.NightLampPolicy.IsNight(sky.GetFloat("_DayNightBlend"),sun.y,importedNight);
   }
   float now=Time.realtimeSinceStartup;
   if(night==importedNight&&now<importedNext)return;
   importedNext=now+.5f;
   bool changed=night!=importedNight;
   if(!night){ImportedOff();if(changed)L.LogInfo("IMPORTED_NIGHT_OFF");return;}
   importedNight=true;
   var cam=MpCamera()??Camera.main;
   var candidates=importedLamps.Where(x=>x.Eligible&&x.Light!=null&&x.Light.gameObject.activeInHierarchy);
   var selected=(cam==null?candidates:candidates.OrderBy(x=>Mathf.Max(0,Vector3.Distance(x.Light.transform.position,cam.transform.position)-x.Light.range)).ThenBy(x=>(x.Light.transform.position-cam.transform.position).sqrMagnitude)).Take(potatoEnabled?4:16).ToList();
   var ids=selected.Select(x=>x.Light.GetInstanceID()).ToHashSet();
   foreach(var x in importedLamps){
    if(x.Light==null)continue;
    bool on=ids.Contains(x.Light.GetInstanceID());
    if(x.Light.enabled!=on)x.Light.enabled=on;
    if(on){x.Light.shadows=potatoEnabled?LightShadows.None:x.Shadows;x.Light.renderMode=LightRenderMode.ForcePixel;}
   }
   importedActive=selected.Count(x=>x.Light!=null&&x.Light.isActiveAndEnabled);
   if(!importedDiagnostic||changed){
    importedDiagnostic=true;
    var urp=GraphicsSettings.currentRenderPipeline?.TryCast<UniversalRenderPipelineAsset>();
    L.LogInfo($"IMPORTED_NIGHT_RENDER camera={cam?.name} pos={cam?.transform.position} urp={urp?.name} mode={urp?.additionalLightsRenderingMode} max={urp?.maxAdditionalLightsCount} layers={urp?.supportsLightLayers} actual={importedActive}");
    foreach(var x in selected.Take(6)){
     var l=x.Light;L.LogInfo($"IMPORTED_NIGHT_LAMP {l.name} enabled={l.isActiveAndEnabled} type={l.type} intensity={l.intensity:R} range={l.range:R} unit={l.lightUnit} position={l.transform.position} forward={l.transform.forward} mask={l.cullingMask} renderLayer={l.renderingLayerMask} distance={(cam==null?-1:Vector3.Distance(l.transform.position,cam.transform.position)):F1}");
    }
   }
   if(changed)L.LogInfo($"IMPORTED_NIGHT_ON active={importedActive}");
  }catch(Exception e){
   importedFault=true;try{ImportedOff();}catch{}
   L.LogWarning("IMPORTED_NIGHT_FAILED "+e.GetBaseException().Message);
  }
 }
}
