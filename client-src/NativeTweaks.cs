using System.Reflection;

public sealed partial class MenuPlugin {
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
