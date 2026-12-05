using BepInEx.Configuration;
using JibbersGraphics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public sealed partial class MenuPlugin {
 static ConfigEntry<bool>? potatoPreference;
 static readonly GraphicsOverrides potatoOverrides=new();
 static readonly HashSet<string> potatoWarnings=new(),potatoApplied=new();
 static float potatoNext;
 static int potatoScene=int.MinValue;
 static bool potatoEnabled, potatoPendingRestore;
 static string PotatoState => potatoPendingRestore?"RESTORE PENDING":!potatoEnabled?"OFF":potatoWarnings.Count>0?"ON / PARTIAL":potatoApplied.Count>0?"ON":"APPLYING";
 static void PotatoInit(ConfigFile config){
  potatoPreference=config.Bind("Graphics","PotatoMode",false,"Local low-end graphics preset; restores prior settings when disabled.");
  potatoEnabled=potatoPreference.Value;
 }
 static void PotatoWarn(string key,Exception e){
  if(potatoWarnings.Add(key))L.LogWarning("POTATO_UNAVAILABLE "+key+" "+e.GetBaseException().Message);
 }
 static void PotatoSet<T>(string key,Func<bool> alive,Func<T> read,Action<T> write,Func<T,T> limit){
  try{
   potatoOverrides.Apply(key,alive,read,write,limit);
   if(potatoApplied.Add(key))L.LogInfo("POTATO_APPLIED "+key+"="+read());
   potatoWarnings.Remove(key);
  }catch(Exception e){PotatoWarn(key,e);}
 }
 static void PotatoApply(){
  potatoOverrides.Prune();
  // Never raise an already lower graphics setting.
  PotatoSet("lodBias",()=>true,()=>QualitySettings.lodBias,v=>QualitySettings.lodBias=v,v=>Math.Min(v,.45f));
  PotatoSet("textureMipLimit",()=>true,()=>QualitySettings.globalTextureMipmapLimit,v=>QualitySettings.globalTextureMipmapLimit=v,v=>Math.Max(v,1));
  PotatoSet("anisotropic",()=>true,()=>QualitySettings.anisotropicFiltering,v=>QualitySettings.anisotropicFiltering=v,v=>AnisotropicFiltering.Disable);
  PotatoSet("reflectionProbes",()=>true,()=>QualitySettings.realtimeReflectionProbes,v=>QualitySettings.realtimeReflectionProbes=v,v=>false);
  var pipeline=GraphicsSettings.currentRenderPipeline;
  if(pipeline==null){
   PotatoSet("builtinShadows",()=>true,()=>QualitySettings.shadows,v=>QualitySettings.shadows=v,v=>UnityEngine.ShadowQuality.Disable);
   PotatoSet("builtinMSAA",()=>true,()=>QualitySettings.antiAliasing,v=>QualitySettings.antiAliasing=v,v=>0);
   return;
  }
  var urp=pipeline.TryCast<UniversalRenderPipelineAsset>();
  if(urp==null){PotatoWarn("pipeline",new NotSupportedException("Not a URP asset"));return;}
  potatoWarnings.Remove("pipeline");
  string prefix="urp/"+urp.GetInstanceID()+"/";
  PotatoSet(prefix+"renderScale",()=>urp!=null,()=>urp.renderScale,v=>urp.renderScale=v,v=>Math.Min(v,.5f));
  PotatoSet(prefix+"shadowDistance",()=>urp!=null,()=>urp.shadowDistance,v=>urp.shadowDistance=v,v=>0f);
  PotatoSet(prefix+"msaa",()=>urp!=null,()=>urp.msaaSampleCount,v=>urp.msaaSampleCount=v,v=>1);
  foreach(var camera in Camera.allCameras){
   if(camera==null)continue;
   var data=camera.GetComponent<UniversalAdditionalCameraData>();
   if(data==null)continue;
   string c="camera/"+data.GetInstanceID()+"/";
   PotatoSet(c+"shadows",()=>data!=null,()=>data.renderShadows,v=>data.renderShadows=v,v=>false);
   PotatoSet(c+"postProcessing",()=>data!=null,()=>data.renderPostProcessing,v=>data.renderPostProcessing=v,v=>false);
   PotatoSet(c+"antialiasing",()=>data!=null,()=>data.antialiasing,v=>data.antialiasing=v,v=>AntialiasingMode.None);
  }
 }
 static void PotatoRestore(){
  potatoOverrides.Restore(PotatoWarn);
  potatoPendingRestore=potatoOverrides.Count>0;
  if(!potatoPendingRestore){potatoApplied.Clear();potatoWarnings.Clear();L.LogInfo("POTATO_RESTORED");}
 }
 static readonly bool potatoBenchmark=Environment.GetEnvironmentVariable("JIBBERS_POTATO_BENCHMARK")=="1";
 static float potatoSampleStart=-1;
 static int potatoSampleFrame, potatoSampleScene;
 static bool potatoSampleMode;
 static void PotatoBenchmarkTick(){
  if(!potatoBenchmark)return;
  float now=Time.realtimeSinceStartup;
  int scene=SceneManager.GetActiveScene().buildIndex, frame=Time.frameCount;
  if(open||f3Open||scene!=3){potatoSampleStart=-1;return;}
  if(potatoSampleStart<0||potatoSampleScene!=scene||potatoSampleMode!=potatoEnabled){
   potatoSampleStart=now;potatoSampleFrame=frame;potatoSampleScene=scene;potatoSampleMode=potatoEnabled;return;
  }
  if(now-potatoSampleStart<10)return;
  L.LogInfo($"POTATO_BENCHMARK mode={potatoEnabled} fps={(frame-potatoSampleFrame)/(now-potatoSampleStart):F2} seconds={now-potatoSampleStart:F2}");
  potatoSampleStart=now;potatoSampleFrame=frame;
 }
 static void PotatoTick(){
  try{PotatoBenchmarkTick();}catch(Exception e){PotatoWarn("benchmark",e);}
  if(!potatoEnabled&&!potatoPendingRestore)return;
  try{
   int scene=SceneManager.GetActiveScene().handle;
   float now=Time.realtimeSinceStartup;
   if(scene==potatoScene&&now<potatoNext)return;
   potatoScene=scene;potatoNext=now+2f;
   if(potatoEnabled)PotatoApply();else PotatoRestore();
  }catch(Exception e){PotatoWarn("tick",e);}
 }
 static void PotatoToggle(){
  if(potatoPendingRestore){PotatoRestore();message=potatoPendingRestore?"Some graphics settings could not be restored; retry.":"Original graphics restored.";return;}
  potatoEnabled=!potatoEnabled;
  potatoWarnings.Clear();
  try{if(potatoPreference!=null)potatoPreference.Value=potatoEnabled;}catch(Exception e){PotatoWarn("preference",e);}
  potatoNext=0;potatoScene=int.MinValue;
  if(potatoEnabled){PotatoTick();message="Potato Mode enabled. Local graphics only; click again to restore.";}
  else{PotatoRestore();message=potatoPendingRestore?"Restoration incomplete; retry.":"Potato Mode off. Original graphics restored.";}
  L.LogInfo("POTATO_TOGGLE "+PotatoState);
 }
 static void PotatoRows(){
  AddStatus("Potato Mode  /  ultra-low graphics",PotatoState,PotatoToggle);
  Add("Graphics details  /  performance preset",()=>{
   message="50% render scale, no shadows or post FX, lower textures and LOD. Terrain and physics unchanged. "+potatoApplied.Count+" settings verified; "+potatoWarnings.Count+" warnings.";
  });
 }
}
