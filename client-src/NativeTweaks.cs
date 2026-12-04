// Native Tweak Menu (F4) enablement for the demo build.
// Verified in this build: the TweakMenu canvas singleton exists and is active from
// boot but has ZERO children; the game's own F4 handler never populates it (demo
// edition gate). This partial probes the section registry, force-calls the menu's
// own parameterless UI-build methods until content appears, then toggles the
// content panels so F4 behaves like the native hotkey.
using System.Reflection;
using System.Text;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 static bool tweakProbed=false;
 static TweakMenu? TweakInstance(){
  try{if(TweakMenu.oyk!=null)return TweakMenu.oyk;}catch{}
  var all=Resources.FindObjectsOfTypeAll<TweakMenu>();return all.Count>0?all[0]:null;
 }
 static void TweakTick(){
  try{
   if(!tweakProbed){tweakProbed=true;TweakProbe();}
   if(!tweakFieldProbed){TweakFieldProbe();}
   if(!tweakValueProbed){TweakValueProbe();}
   var wnd=GetForegroundWindow();GetWindowThreadProcessId(wnd,out uint pid);
   if(pid!=(uint)Environment.ProcessId)return;
   if(Press(0x73)){L.LogInfo("NT_F4");TweakForce();}
  }catch(Exception e){L.LogError("NT_TICK_FAIL "+e);}
 }
 // Find which live character components hold the native tweak values. The demo
 // loads zero Tweak assets, so the PHYSICS tab must bind the real fields.
 static bool tweakFieldProbed=false;
 static void TweakFieldProbe(){
  tweakFieldProbed=true;
  try{
   var lines=new List<string>();
   var roots=new List<Transform>();
   foreach(var t in Resources.FindObjectsOfTypeAll<Transform>()){
    if(t==null||t.gameObject==null)continue;
    var n=t.gameObject.name;
    if(n.StartsWith("SkiCharacter",StringComparison.Ordinal)||n.StartsWith("SnowboardCharacter",StringComparison.Ordinal))roots.Add(t);
   }
   lines.Add("characters="+roots.Count+" names="+(roots.Count>0?string.Join("|",roots.ConvertAll(x=>x.gameObject.name)):"-"));
   var seen=new HashSet<int>();
   foreach(var root in roots){
    if(root==null)continue;
    foreach(var t in root.GetComponentsInChildren<Transform>(true)){
     foreach(var comp in t.gameObject.GetComponents<Component>()){
      if(comp==null)continue;
      var ct=comp.GetType();
      if(ct.FullName==null||ct.FullName.StartsWith("System.",StringComparison.Ordinal))continue;
      var detail=new List<string>();
      foreach(var f in ct.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)){
       var ft=f.FieldType;
       if(ft!=typeof(float)&&ft!=typeof(int)&&ft!=typeof(bool))continue;
       try{detail.Add(f.Name+"="+f.GetValue(comp));}catch{}
      }
      foreach(var p in ct.GetProperties(BindingFlags.Public|BindingFlags.Instance)){
       var pt=p.PropertyType;
       if(pt!=typeof(float)&&pt!=typeof(int)&&pt!=typeof(bool))continue;
       if(p.GetIndexParameters().Length>0)continue;
       try{detail.Add(p.Name+"="+p.GetValue(comp));}catch{}
      }
      if(detail.Count>0)lines.Add(t.gameObject.name+" :: "+ct.Name+" ["+detail.Count+"] "+string.Join(" ",detail));
     }
    }
   }
   var path=Path.Combine(Root,"tweak-probe.txt");
   File.WriteAllLines(path,lines);
   L.LogInfo("NT_FIELDPROBE chars="+roots.Count+" rows="+lines.Count+" -> "+path);
  }catch(Exception e){L.LogError("NT_FIELDPROBE_FAIL "+e);}
 }
 // ffz(Type) = the game's own get-or-create for a tweak object. If it returns live
 // instances with the REAL field names (stiffness, damping, ...), the PHYSICS tab
 // can bind them exactly like the native menu would.
 static bool tweakValueProbed=false;
 static void TweakValueProbe(){
  tweakValueProbed=true;
  try{
   var lines=new List<string>();
   try{
    var oyn=TweakMenu.oyn;
    if(oyn!=null)foreach(var kv in oyn){var n="-";try{n=kv.Key.Name;}catch{}lines.Add("REG "+n+" entries="+kv.Value.Count);}
   }catch(Exception e){lines.Add("oyn-throw "+e.Message);}
   var tryCast=typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("TryCast")!;
   var asm=typeof(TweakMenu).Assembly;
   foreach(var t in asm.GetTypes()){
    if(t.IsAbstract||t.IsInterface||t.Name.StartsWith("<",StringComparison.Ordinal))continue;
    if(!t.Name.EndsWith("Tweak",StringComparison.Ordinal))continue;
    Il2CppSystem.Object? o=null;
    try{o=TweakMenu.ffz(Il2CppInterop.Runtime.Il2CppType.From(t));}catch(Exception e){lines.Add(t.Name+" FFZ-THROW "+e.Message);continue;}
    if(o==null){lines.Add(t.Name+" = null");continue;}
    var parts=new List<string>();
    try{
     var typed=tryCast.MakeGenericMethod(t).Invoke(o,null);
     if(typed==null)lines.Add(t.Name+" = cast-null");
     else foreach(var p in t.GetProperties(BindingFlags.Public|BindingFlags.Instance)){
      var pt=p.PropertyType;
      if(p.GetIndexParameters().Length>0||pt.Name.StartsWith("Il2Cpp",StringComparison.Ordinal)||pt==typeof(string))continue;
      try{parts.Add(p.Name+"="+Convert.ToString(p.GetValue(typed),System.Globalization.CultureInfo.InvariantCulture));}catch{}
     }
     lines.Add(t.Name+" :: "+string.Join(" ",parts));
    }catch(Exception e){lines.Add(t.Name+" CAST-THROW "+e.Message);}
   }
   var path=Path.Combine(Root,"tweak-values.txt");
   File.WriteAllLines(path,lines);
   L.LogInfo("NT_VALUEPROBE rows="+lines.Count+" -> "+path);
  }catch(Exception e){L.LogError("NT_VALUEPROBE_FAIL "+e);}
 }
 static void TweakProbe(){
  try{
    var m=TweakInstance();if(m==null){L.LogWarning("NT_PROBE no TweakMenu instance");return;}
   int oyl=0,oym=0;try{oyl=TweakMenu.oyl?.Length??0;}catch{}try{oym=TweakMenu.oym?.Length??0;}catch{}
   L.LogInfo("NT_PROBE instance="+m.name+" children="+m.transform.childCount+" active="+m.gameObject.activeInHierarchy+" registry oyl="+oyl+" oym="+oym);
  }catch(Exception e){L.LogError("NT_PROBE_FAIL "+e);}
 }
 static void TweakForce(){
  var m=TweakInstance();if(m==null){message="Native tweak menu not found in this build.";return;}
  if(m.transform.childCount==0){
   foreach(var name in new[]{"fgc","mjq","jvx","ffm","ffo"}){
    try{
     var mi=typeof(TweakMenu).GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
     if(mi==null)continue;
     L.LogInfo("NT_BUILD try "+name);
     mi.Invoke(m,null);
     L.LogInfo("NT_BUILD "+name+" -> children="+m.transform.childCount);
     if(m.transform.childCount>0)break;
    }catch(Exception ex){L.LogError("NT_BUILD_FAIL "+name+" "+(ex.InnerException??ex));}
   }
   if(m.transform.childCount==0)try{
    var mi=typeof(TweakMenu).GetMethod("fgb",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
    if(mi!=null){L.LogInfo("NT_BUILD try static fgb");mi.Invoke(null,null);L.LogInfo("NT_BUILD fgb -> children="+m.transform.childCount);}
   }catch(Exception ex){L.LogError("NT_BUILD_FAIL fgb "+(ex.InnerException??ex));}
  }
  int n=m.transform.childCount;
  if(n==0){message="Native tweak menu is empty in this build (no sections registered).";L.LogWarning("NT_EMPTY");return;}
  var sb=new StringBuilder();
  for(int i=0;i<m.transform.childCount;i++){var t=m.transform.GetChild(i);t.gameObject.SetActive(!t.gameObject.activeSelf);sb.Append(t.name).Append(t.gameObject.activeSelf?"->on ":"->off ");}
  m.gameObject.SetActive(true);
  message="Native tweak menu (F4): "+n+" panel(s) toggled.";
  L.LogInfo("NT_TOGGLE "+sb.ToString());
 }
 // --- PHYSICS-tab bindings to the game's live tweak objects ---
 // ffz(Type) get-or-creates the same instances the native menu edits; the demo
 // loads no Tweak assets, so these objects ARE the live physics configuration.
 static Dictionary<string,float> tweakOrig=new();
 static readonly string[,] TweakDefs={
  {"GeneralTweak","gravity","GRAVITY TWEAK"},{"GeneralTweak","airDrag","AIR DRAG"},
  {"SkiTweak","stiffness","SKI STIFFNESS"},{"SkiTweak","damping","SKI DAMPING"},{"SkiTweak","baseFriction","SKI FRICTION"},{"SkiTweak","maxPressure","SKI PRESSURE"},
  {"SteeringTweak","turnSpeed","TURN SPEED"},{"SteeringTweak","strength","STEER STRENGTH"},{"SteeringTweak","brakeStrength","BRAKE"},{"SteeringTweak","accelerationStrength","ACCELERATION"},
  {"RagdollTweak","strength","RAGDOLL STRENGTH"},{"RagdollTweak","dampRatio","RAGDOLL DAMPING"},
  {"StabilizerTweak","upwardStrength","STABILIZER UP"},{"StabilizerTweak","forwardStrength","STABILIZER FWD"},
  {"PowderTweak","bodyDrag","POWDER BODY DRAG"},{"PowderTweak","skiDrag","POWDER SKI DRAG"},
  {"JibTweak","magnetStrength","RAIL MAGNET"},{"JibTweak","centerStrength","RAIL CENTER"},{"JibTweak","uprightStrength","RAIL UPRIGHT"},
  {"JumpTweak","strengthMin","JUMP MIN"},{"JumpTweak","strengthMax","JUMP MAX"},
  {"StraightAirTweak","spinDamping","AIR SPIN DAMP"},{"StraightAirTweak","uprightStrength","AIR UPRIGHT"},
  {"LandingAssistantTweak","strength","LANDING ASSIST"},
  {"AfterbangTweak","partInfluence","AFTERBANG"},
  {"OnFootTweak","maxSpeed","ON-FOOT SPEED"},
 };
 static object? TweakGet(string group){
  try{
   var t=typeof(TweakMenu).Assembly.GetTypes().FirstOrDefault(x=>x.Name==group&&!x.IsAbstract&&!x.IsInterface);
   if(t==null)return null;
   var o=TweakMenu.ffz(Il2CppInterop.Runtime.Il2CppType.From(t));if(o==null)return null;
   return typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).GetMethod("TryCast")!.MakeGenericMethod(t).Invoke(o,null);
  }catch(Exception ex){L.LogError("NT_BIND "+group+" "+ex.Message);return null;}
 }
 static PropertyInfo? TweakProp(object tw,string prop){
  return tw.GetType().GetProperty(prop,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
 }
 static float TweakRead(object tw,string prop){return (float)TweakProp(tw,prop)!.GetValue(tw)!;}
 static string TKey(string group,string prop){
  var tw=TweakGet(group);if(tw==null)return "";
  return group+":"+prop+":"+((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)tw).Pointer;
 }
 static void TweakAdjust(string group,string prop,float mult){
  try{
   var tw=TweakGet(group);if(tw==null){message=group+" unavailable in this build.";return;}
   var key=TKey(group,prop);if(key=="")return;
   if(!tweakOrig.ContainsKey(key))tweakOrig[key]=TweakRead(tw,prop);
   var v=Math.Clamp(TweakRead(tw,prop)*mult,0f,1000000f);
   TweakProp(tw,prop)!.SetValue(tw,v);
   message=$"{group}.{prop}: {tweakOrig[key]:0.###} -> {v:0.###}  (session only).";
   L.LogInfo("NT_SET "+group+"."+prop+" "+v.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture));
  }catch(Exception e){message="Tweak failed: "+e.Message;L.LogError("NT_ADJ "+group+"."+prop+" "+e);}
 }
 static void TweakToggle(string group,string prop){
  try{
   var tw=TweakGet(group);if(tw==null){message=group+" unavailable in this build.";return;}
   var p=TweakProp(tw,prop)!;var cur=(bool)p.GetValue(tw)!;
   p.SetValue(tw,!cur);
   message=$"{group}.{prop}: {(!cur)}  (session only).";
   L.LogInfo("NT_SET "+group+"."+prop+" "+(!cur));
  }catch(Exception e){message="Tweak failed: "+e.Message;L.LogError("NT_TOG "+group+"."+prop+" "+e);}
 }
 static void TweakRestore(){
  int n=0;
  foreach(var kv in tweakOrig.ToArray()){
   var parts=kv.Key.Split(':');
   var tw=TweakGet(parts[0]);if(tw==null)continue;
   var ptr=((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)tw).Pointer;
   if(!kv.Key.EndsWith(":"+ptr,StringComparison.Ordinal)){tweakOrig.Remove(kv.Key);continue;}
   try{TweakProp(tw,parts[1])!.SetValue(tw,kv.Value);n++;}catch{}
  }
  tweakOrig.Clear();
  message=n>0?"Native tweak values restored to defaults.":"Native tweak values are already default.";
  L.LogInfo("NT_RESTORE "+n);
 }
 static void TweakRows(){
  for(int i=0;i<TweakDefs.GetLength(0);i++){
   string g=TweakDefs[i,0],pr=TweakDefs[i,1],label=TweakDefs[i,2];
   var tw=TweakGet(g);if(tw==null)continue;
   try{
    var cur=TweakRead(tw,pr);
    float vf=cur;
    Add($"{label}  {vf:0.###}    [-]",()=>TweakAdjust(g,pr,0.9f));
    Add($"{label}  {vf:0.###}    [+]",()=>TweakAdjust(g,pr,1.1f));
   }catch{}
  }
  Add("TOGGLE  /  landing assistant",()=>TweakToggle("LandingAssistantTweak","assist"));
  Add("TOGGLE  /  takeoff stabilizer",()=>TweakToggle("TakeoffStabilizerTweak","enabled"));
  Add("TOGGLE  /  butter spin",()=>TweakToggle("SteeringTweak","butterSpin"));
  Add("RESET  /  native tweak values",TweakRestore);
 }
}
