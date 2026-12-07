using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class MenuPlugin {
 static EnvironmentManager? dayEnv;
 static bool dayEnabled=true, dayHold=false, dayFailed=false;
 static bool dayBaseFixed, dayBaseUpdate;
 static float dayBaseT, dayBaseSpeed, dayMultiplier=1f, dayNextLog;
 static float? dayPendingT;
 static void DayNightInstall(Harmony h){
  try{
   var update=AccessTools.Method(typeof(EnvironmentManager),"Update");
   if(update==null)throw new MissingMethodException("EnvironmentManager.Update");
   h.Patch(update,prefix:new HarmonyMethod(typeof(MenuPlugin),nameof(DayNightBefore)),postfix:new HarmonyMethod(typeof(MenuPlugin),nameof(DayNightAfter)));
   L.LogInfo("DAYNIGHT_NATIVE_PATCH_OK");
  }catch(Exception e){dayFailed=true;L.LogWarning("DAYNIGHT_INSTALL_FAILED "+e);}
 }
 static void DayNightRestore(){
  if(dayEnv==null)return;
  dayEnv.updateTime=dayBaseUpdate;dayEnv.fixedTime=dayBaseFixed;
  dayEnv.timeFlowSpeed=dayBaseSpeed;dayEnv.dayNightT=dayBaseT;
 }
 static void DayNightBefore(EnvironmentManager __instance){
  if(dayFailed)return;
  try{
   if(SceneManager.GetActiveScene().buildIndex!=3){
    if(dayEnv!=null){if(dayEnabled)DayNightRestore();dayEnv=null;}
    return;
   }
   if(__instance==null||!__instance.isActiveAndEnabled)return;
   if(EnvironmentManager.nyl!=null&&EnvironmentManager.nyl!=__instance)return;
   if(dayEnv!=__instance){
    dayEnv=__instance;dayBaseFixed=dayEnv.fixedTime;dayBaseUpdate=dayEnv.updateTime;
    dayBaseT=dayEnv.dayNightT;dayBaseSpeed=dayEnv.timeFlowSpeed;dayPendingT=null;
    if(!float.IsFinite(dayBaseT)||!float.IsFinite(dayBaseSpeed)){dayFailed=true;L.LogWarning("DAYNIGHT_INVALID_BASE");return;}
    dayNextLog=0;
    if(Environment.GetEnvironmentVariable("JIBBERS_NIGHT_TEST_PHASE")=="1"){dayPendingT=.82f;dayHold=true;}
    L.LogInfo($"DAYNIGHT_BASE fixed={dayBaseFixed} update={dayBaseUpdate} t={dayBaseT:R} speed={dayBaseSpeed:R} skyStates={dayEnv.skyStates?.Length ?? 0}");
   }
   if(!dayEnabled)return;
   dayEnv.fixedTime=false;dayEnv.updateTime=true;
   dayEnv.timeFlowSpeed=dayHold?0f:dayBaseSpeed*dayMultiplier;
   if(dayPendingT.HasValue){dayEnv.dayNightT=dayPendingT.Value;dayPendingT=null;}
  }catch(Exception e){DayNightFault(e);}
 }
 static void DayNightAfter(EnvironmentManager __instance){
  ImportedNightTick(__instance);
  if(dayFailed||dayEnv==null||dayEnv!=__instance||!dayEnabled)return;
  try{
   if(Time.realtimeSinceStartup<dayNextLog)return;
   dayNextLog=Time.realtimeSinceStartup+10f;
   L.LogInfo($"DAYNIGHT_SAMPLE t={dayEnv.dayNightT:R} speed={dayEnv.timeFlowSpeed:R} fixed={dayEnv.fixedTime} update={dayEnv.updateTime} hold={dayHold}");
   DayNightSkyDiagnostic();
   if(open&&tab==7&&!draggingScroll)Refresh();
  }catch(Exception e){DayNightFault(e);}
 }
 static string DayMat(Material? m){
  if(m==null)return "null";
  string s=$"{m.name}/{m.shader?.name}/{m.GetInstanceID()}";
  foreach(string k in new[]{"_DayNightBlend","_StarIntensity","_MoonEmission","_SunEmission"})if(m.HasProperty(k))s+=$" {k}={m.GetFloat(k):R}";
  foreach(string k in new[]{"_TopColor","_MiddleColor","_BottomColor","_SunDirection","_MoonDirection"})if(m.HasProperty(k))s+=$" {k}={m.GetVector(k)}";
  return s;
 }
 static void DayNightSkyDiagnostic(){
  try{
   if(dayEnv==null)return;
   var config=dayEnv.skyConfig;var states=dayEnv.stn;
   L.LogInfo($"DAYNIGHT_SKY config={config?.name} configStates={config?.skyStates?.Length??0} effective={states?.Length??0} ignoreMap={dayEnv.ignoreMap} night={dayEnv.nightStartT:R} twilight={dayEnv.twilightWidth:R} sti={EnvironmentManager.sti:R} stk={EnvironmentManager.stk:R} stl={EnvironmentManager.stl:R} stm={EnvironmentManager.stm:R}");
   L.LogInfo("DAYNIGHT_SKY_RENDER "+DayMat(RenderSettings.skybox));
   L.LogInfo("DAYNIGHT_SKY_STO "+DayMat(dayEnv.sto));
   L.LogInfo("DAYNIGHT_SKY_STP "+DayMat(dayEnv.stp));
  }catch(Exception ex){L.LogWarning("DAYNIGHT_SKY_DIAG "+ex.Message);}
 }
 static void DayNightFault(Exception e){
  dayFailed=true;
  try{if(dayEnabled)DayNightRestore();}catch{}
  L.LogWarning("DAYNIGHT_RUNTIME_FAILED "+e);
 }
 static void DayNightToggle(){
  if(dayFailed){message="Native environment unavailable; inspect log.";return;}
  if(dayEnabled){DayNightRestore();dayEnabled=false;dayHold=false;dayPendingT=null;message="Original map lighting restored.";}
  else{dayEnabled=true;dayHold=false;message="Native cycle enabled.";}
  L.LogInfo("DAYNIGHT_TOGGLE "+dayEnabled);
 }
 static void DayNightPause(){
  if(!dayEnabled||dayEnv==null||dayFailed){message="Enable native cycle first.";return;}
  dayHold=!dayHold;message=dayHold?"Native time paused.":"Native time resumed.";
  L.LogInfo("DAYNIGHT_HOLD "+dayHold);
 }
 static void DayNightStep(float delta){
  if(!dayEnabled||dayEnv==null||dayFailed){message="Native environment unavailable.";return;}
  float t=dayPendingT??dayEnv.dayNightT;
  if(!float.IsFinite(t)||t<0f||t>1f){message="Native phase outside verified normalized range; seek disabled.";return;}
  dayPendingT=Mathf.Repeat(t+delta,1f);dayHold=true;
  message=$"Native phase requested: {dayPendingT.Value:0.00} (paused).";
  L.LogInfo("DAYNIGHT_SEEK "+dayPendingT.Value);
 }
 static void DayNightRate(float factor){
  if(!dayEnabled||dayEnv==null||dayFailed){message="Native environment unavailable.";return;}
  if(dayBaseSpeed==0f){message="Map native time speed is zero; no rate inferred.";return;}
  dayMultiplier=Math.Clamp(dayMultiplier*factor,.25f,8f);
  message=$"Native time flow {dayMultiplier:0.##}x.";
  L.LogInfo("DAYNIGHT_RATE "+dayMultiplier);
 }
 static void DayNightRows(){
  string phase=dayEnv!=null&&!dayFailed?dayEnv.dayNightT.ToString("0.000"):"waiting";
  Add($"DAY / NIGHT   {(dayFailed?"UNAVAILABLE":dayEnabled?"ON":"MAP DEFAULT")}  |  {phase}",DayNightToggle);
  Add(dayHold?"RESUME / native time":"PAUSE / native time",DayNightPause);
  Add("TIME OF DAY / earlier",()=>DayNightStep(-.1f));
  Add("TIME OF DAY / later",()=>DayNightStep(.1f));
  Add($"DAY LENGTH / slower ({dayMultiplier:0.##}x)",()=>DayNightRate(.5f));
  Add($"DAY LENGTH / faster ({dayMultiplier:0.##}x)",()=>DayNightRate(2f));
 }
}
