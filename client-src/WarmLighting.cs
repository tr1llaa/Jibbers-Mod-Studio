using BepInEx.Configuration;
using JibbersGraphics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed partial class MenuPlugin {
 static ConfigEntry<bool>? warmPreference;
 static ConfigEntry<float>? warmStrengthPreference;
 static bool warmEnabled, warmFault, warmReported;
 static float warmStrength=65f;
 static Light? warmSun;
 static readonly NativeValueOverlay<Color> warmDirect=new(WarmSame),warmFlat=new(WarmSame),warmSky=new(WarmSame),warmEquator=new(WarmSame),warmGround=new(WarmSame);
 static bool WarmSame(Color a,Color b)=>Mathf.Abs(a.r-b.r)<.00001f&&Mathf.Abs(a.g-b.g)<.00001f&&Mathf.Abs(a.b-b.b)<.00001f&&Mathf.Abs(a.a-b.a)<.00001f;
 static Color WarmTint(Color c,float amount,bool ambient){
  float t=Mathf.Clamp01(amount/100f)*(ambient?.55f:1f);
  return new Color(c.r*(1f+.045f*t),c.g*(1f-.035f*t),c.b*(1f-.23f*t),c.a);
 }
 static void WarmInit(ConfigFile config){
  warmPreference=config.Bind("Graphics","WarmLighting",false,"Local playtest-inspired native lighting tint.");
  warmStrengthPreference=config.Bind("Graphics","WarmLightingStrength",65f,"Warm lighting intensity from 0 to 100.");
  warmEnabled=warmPreference.Value;
  warmStrength=float.IsFinite(warmStrengthPreference.Value)?Mathf.Clamp(warmStrengthPreference.Value,0,100):65;
 }
 static void WarmRestoreDirect(){
  if(warmSun!=null)warmDirect.Restore(()=>warmSun.color,v=>warmSun.color=v);
  else warmDirect.Forget();
  warmSun=null;
 }
 static void WarmRestore(){
  WarmRestoreDirect();
  warmFlat.Restore(()=>RenderSettings.ambientLight,v=>RenderSettings.ambientLight=v);
  warmSky.Restore(()=>RenderSettings.ambientSkyColor,v=>RenderSettings.ambientSkyColor=v);
  warmEquator.Restore(()=>RenderSettings.ambientEquatorColor,v=>RenderSettings.ambientEquatorColor=v);
  warmGround.Restore(()=>RenderSettings.ambientGroundColor,v=>RenderSettings.ambientGroundColor=v);
 }
 static void WarmBeforeNative(EnvironmentManager env){
  if(!warmEnabled||warmFault||env==null||!env.isActiveAndEnabled)return;
  if(EnvironmentManager.nyl!=null&&EnvironmentManager.nyl!=env)return;
  try{WarmRestore();}catch(Exception e){WarmFail(e);}
 }
 static void WarmAfterNative(EnvironmentManager env){
  if(!warmEnabled||warmFault||env==null||!env.isActiveAndEnabled||SceneManager.GetActiveScene().buildIndex!=3)return;
  if(EnvironmentManager.nyl!=null&&EnvironmentManager.nyl!=env)return;
  try{
   Light? sun=env.oao;
   if(sun==null||sun.type!=LightType.Directional||!sun.isActiveAndEnabled)sun=RenderSettings.sun;
   if(sun==null||sun.type!=LightType.Directional||!sun.isActiveAndEnabled)return;
   if(warmSun!=sun){WarmRestoreDirect();warmSun=sun;}
   warmDirect.Apply(()=>sun.color,v=>sun.color=v,v=>WarmTint(v,warmStrength,false));
   var mode=RenderSettings.ambientMode;
   if(mode==AmbientMode.Flat)warmFlat.Apply(()=>RenderSettings.ambientLight,v=>RenderSettings.ambientLight=v,v=>WarmTint(v,warmStrength,true));
   else if(mode==AmbientMode.Trilight){
    warmSky.Apply(()=>RenderSettings.ambientSkyColor,v=>RenderSettings.ambientSkyColor=v,v=>WarmTint(v,warmStrength,true));
    warmEquator.Apply(()=>RenderSettings.ambientEquatorColor,v=>RenderSettings.ambientEquatorColor=v,v=>WarmTint(v,warmStrength,true));
    warmGround.Apply(()=>RenderSettings.ambientGroundColor,v=>RenderSettings.ambientGroundColor=v,v=>WarmTint(v,warmStrength,true));
   }
   if(!warmReported){warmReported=true;L.LogInfo($"WARM_LIGHTING_APPLIED light={sun.name} strength={warmStrength:F0} ambient={mode} color={sun.color}");}
  }catch(Exception e){WarmFail(e);}
 }
 static void WarmFail(Exception e){
  warmFault=true;
  try{WarmRestore();}catch(Exception restore){L.LogWarning("WARM_LIGHTING_RESTORE_FAILED "+restore.Message);}
  L.LogWarning("WARM_LIGHTING_FAILED "+e);
 }
 static void WarmTick(){
  if(!warmEnabled||warmFault)return;
  if(SceneManager.GetActiveScene().buildIndex==3)return;
  try{WarmRestore();warmReported=false;}catch(Exception e){WarmFail(e);}
 }
 static void WarmToggle(){
  if(warmFault){message="Warm lighting unavailable; inspect diagnostics.";return;}
  try{
   warmEnabled=!warmEnabled;warmReported=false;
   if(!warmEnabled)WarmRestore();
   if(warmPreference!=null)warmPreference.Value=warmEnabled;
   message=warmEnabled?"Playtest-inspired warm lighting enabled (local only).":"Original native lighting restored.";
   L.LogInfo("WARM_LIGHTING_TOGGLE "+warmEnabled);
  }catch(Exception e){WarmFail(e);message="Warm lighting failed; inspect diagnostics.";}
 }
 static void WarmSetStrength(float value){
  if(!float.IsFinite(value))return;
  warmStrength=Mathf.Clamp(Mathf.Round(value),0,100);warmReported=false;
  if(warmStrengthPreference!=null)warmStrengthPreference.Value=warmStrength;
  message=$"Warm lighting intensity: {warmStrength:F0}%.";
 }
 static void WarmRows(bool slider){
  Add("Warm lighting  /  "+(warmFault?"UNAVAILABLE":warmEnabled?"ON":"OFF"),WarmToggle);
  if(slider)HybridAddSlider("Warmth (%)",0,100,65,()=>warmStrength,WarmSetStrength,!warmFault);
  else Add("Warmth intensity  /  World settings",()=>Tab(7));
 }
}
