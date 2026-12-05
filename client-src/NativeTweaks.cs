using System.Reflection;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime.InteropTypes;

public sealed partial class MenuPlugin {
 // Independent editor for the live scalar configuration already used by Mod Studio.
 // Ranges are conservative Mod Studio ranges, NOT recovered native UI metadata.
 sealed record TweakField(string Group,string Name);
 sealed record TweakBinding(object Target,PropertyInfo Prop,IntPtr Pointer,object Baseline);
 static readonly Lazy<Dictionary<string,Type>> tweakTypes=new(()=>typeof(TweakMenu).Assembly.GetTypes().Where(t=>ParityGroups!.Any(g=>g.group==t.Name)).ToDictionary(t=>t.Name));
 static readonly Dictionary<TweakField,TweakBinding> tweakBindings=new();
 static readonly HashSet<TweakField> tweakChanged=new();
 static readonly Dictionary<int,TweakField> tweakRowsByIndex=new();
 static readonly List<Dictionary<TweakField,object>> tweakPresets=new();
 static int tweakPreset=0,tweakCategory=-1;
 static TweakField? tweakDrag;
 static readonly Image[] tweakTrack=new Image[9],tweakFill=new Image[9],tweakThumb=new Image[9];
 static readonly Text[] tweakValue=new Text[9];
 const float TweakX=460,TweakWidth=280;
 static bool TweakEditable=>lastScene==3&&(mpTask==null||mpTask.IsCompleted);
 static string TweakTitle(string s)=>System.Text.RegularExpressions.Regex.Replace(s,"(?<=[a-z0-9])([A-Z])"," $1").ToUpperInvariant();
 static string TweakGroupTitle(string s)=>TweakTitle(s.EndsWith("Tweak")?s[..^5]:s);
 static object? TweakGet(string group){
  try{if(!tweakTypes.Value.TryGetValue(group,out var t))return null;
   var o=TweakMenu.ffz(Il2CppInterop.Runtime.Il2CppType.From(t));if(o==null)return null;
   return typeof(Il2CppObjectBase).GetMethod("TryCast")!.MakeGenericMethod(t).Invoke(o,null);
  }catch(Exception ex){L.LogWarning("NT_BIND "+group+" "+ex.GetType().Name);return null;}
 }
 static TweakBinding? TweakBind(TweakField f,object? obj=null){
  try{obj??=TweakGet(f.Group);if(obj==null)return null;var ptr=((Il2CppObjectBase)obj).Pointer;
   if(tweakBindings.TryGetValue(f,out var old)&&old.Pointer==ptr)return old;
   tweakChanged.Remove(f);tweakBindings.Remove(f);
   var p=obj.GetType().GetProperty(f.Name,BindingFlags.Public|BindingFlags.Instance);
   if(p==null||!p.CanRead||!p.CanWrite||p.GetIndexParameters().Length!=0)return null;
   if(p.PropertyType!=typeof(float)&&p.PropertyType!=typeof(bool)&&!p.PropertyType.IsEnum)return null;
   var v=p.GetValue(obj);if(v==null||v is float x&&!float.IsFinite(x))return null;
   var b=new TweakBinding(obj,p,ptr,v);tweakBindings[f]=b;return b;
  }catch{return null;}
 }
 static bool TweakRead(TweakField f,out TweakBinding? b,out object? value){
  b=null;value=null;try{b=TweakBind(f);if(b==null)return false;value=b.Prop.GetValue(b.Target);return value!=null&&(value is not float n||float.IsFinite(n));}catch{return false;}
 }
 static (float lo,float hi) TweakRange(TweakField f,float baseline){
  if(f.Name.EndsWith("Dot",StringComparison.Ordinal))return (0,1);
  if(baseline<0)return (baseline*2,0);
  if(baseline==0){if(f.Name is "chargeDuration" or "jibPositionCorrection")return (0,1);return (0,0.5f);}
  return (baseline*.1f,baseline*2);
 }
 static bool TweakWrite(TweakField f,object value,bool restore=false){
  if(!restore&&!TweakEditable){message="Tuning is available during solo gameplay only.";return false;}
  try{var b=TweakBind(f);if(b==null||value.GetType()!=b.Prop.PropertyType)return false;
   if(value is float x){if(!float.IsFinite(x))return false;var range=TweakRange(f,(float)b.Baseline);if(!restore&&(x<range.lo||x>range.hi))return false;}
   if(b.Prop.PropertyType.IsEnum&&!Enum.IsDefined(b.Prop.PropertyType,value))return false;
   b.Prop.SetValue(b.Target,value);var actual=b.Prop.GetValue(b.Target);if(!Equals(actual,value))return false;
   if(Equals(value,b.Baseline))tweakChanged.Remove(f);else tweakChanged.Add(f);
   L.LogInfo($"NT_SET {f.Group}.{f.Name} {Convert.ToString(value,CultureInfo.InvariantCulture)}");return true;
  }catch(Exception ex){L.LogWarning("NT_WRITE_FAIL "+f.Group+"."+f.Name+" "+ex.GetType().Name);return false;}
 }
 static bool TweakRestoreAll(){
  int n=0;bool ok=true;foreach(var f in tweakChanged.ToArray()){
   var b=TweakBind(f);if(b==null){ok=false;continue;}if(!tweakChanged.Contains(f))continue;
   if(TweakWrite(f,b.Baseline,true))n++;else ok=false;
  }
  if(ok)tweakPreset=0;L.LogInfo($"NT_RESTORE {n} ok={ok}");return ok;
 }
 static void TweakRestore(){message=TweakRestoreAll()?"Native tweak values restored to session defaults.":"Some values could not be restored; restart before multiplayer.";}
 static void TweakCycle(TweakField f,int delta){
  if(!TweakEditable){message="Tuning is available during solo gameplay only.";return;}
  if(!TweakRead(f,out var b,out var v)||b==null||v==null){message="Tweak unavailable.";return;}
  object next=v;
  if(v is bool toggle)next=!toggle;
  else if(v is float x){var r=TweakRange(f,(float)b.Baseline);next=Math.Clamp(x+delta*(r.hi-r.lo)/100,r.lo,r.hi);}
  else if(v.GetType().IsEnum){var vals=Enum.GetValues(v.GetType());int i=Array.IndexOf(vals,v);next=vals.GetValue((i+delta+vals.Length)%vals.Length)!;}
  if(TweakWrite(f,next)){message=TweakTitle(f.Name)+": "+Convert.ToString(next,CultureInfo.InvariantCulture)+" (session only).";tweakPreset=-1;}
 }
 static Dictionary<TweakField,object> TweakSnapshot(){
  var map=new Dictionary<TweakField,object>();foreach(var g in ParityGroups){var obj=TweakGet(g.group);if(obj==null)continue;foreach(var name in g.fields){var f=new TweakField(g.group,name);var b=TweakBind(f,obj);if(b==null)continue;try{var v=b.Prop.GetValue(b.Target);if(v!=null&&(v is not float n||float.IsFinite(n)))map[f]=v;}catch{}}}return map;
 }
 static void TweakNewPreset(){if(!TweakEditable){message="Solo only.";return;}if(tweakPresets.Count>=20){message="20 session presets maximum.";return;}var values=TweakSnapshot();if(values.Count!=ParityGroups.Sum(g=>g.fields.Length)){message="Preset not saved: some fields unavailable.";return;}tweakPresets.Add(values);tweakPreset=tweakPresets.Count;message="Saved session preset "+tweakPreset+".";}
 static void TweakSelectPreset(int delta){
  if(!TweakEditable){message="Solo only.";return;}int i=((Math.Max(0,tweakPreset)+delta)%(tweakPresets.Count+1)+tweakPresets.Count+1)%(tweakPresets.Count+1);
  var before=TweakSnapshot();int oldPreset=tweakPreset;bool ok=TweakRestoreAll();if(ok&&i>0){foreach(var kv in tweakPresets[i-1])if(!TweakWrite(kv.Key,kv.Value)){ok=false;break;}}
  if(!ok){bool recovered=true;foreach(var kv in before)recovered&=TweakWrite(kv.Key,kv.Value,true);tweakPreset=recovered?oldPreset:-1;message=recovered?"Preset rejected; previous values restored.":"Preset restore failed; restart game.";return;}
  tweakPreset=i;message=i==0?"Default session tuning restored.":"Loaded session preset "+i+".";
 }
 static void CreateTweakSliders(){for(int i=0;i<9;i++){var t=rowbg[i].transform;tweakTrack[i]=Box(t,"Tweak track",TweakX,19,TweakWidth,8,new Color(.12f,.14f,.20f,1));tweakFill[i]=Box(t,"Tweak fill",TweakX,19,TweakWidth,8,accent);tweakThumb[i]=Box(t,"Tweak thumb",TweakX,12,14,22,white);tweakValue[i]=Label(t,"Tweak value","",748,0,164,46,16,white,TextAnchor.MiddleRight);}}
 static void TweakRows(){
  tweakRowsByIndex.Clear();
  if(tweakCategory<0){
   string preset=tweakPreset<0?"CUSTOM":tweakPreset==0?"DEFAULT":"PRESET "+tweakPreset;
   Add("PRESET  /  < previous   "+preset+"",()=>TweakSelectPreset(-1));Add("PRESET  /  next >",()=>TweakSelectPreset(1));Add("NEW  /  save current session preset",TweakNewPreset);Add("RESET  /  native tweak values",TweakRestore);
   for(int i=0;i<ParityGroups.Length;i++){int n=i;var g=ParityGroups[i];Add(TweakGroupTitle(g.group)+"  /  "+g.fields.Length+" controls  >",()=>{tweakCategory=n;index=scroll=0;});}
  }else{
   var g=ParityGroups[tweakCategory];Add("< BACK  /  all physics categories",()=>{tweakCategory=-1;index=scroll=0;});
   Add(TweakGroupTitle(g.group)+"  /  "+g.fields.Length+" controls",()=>{message="Drag sliders or click enum/toggle values. Ranges are Mod Studio experimental limits.";});
   foreach(var name in g.fields){var f=new TweakField(g.group,name);tweakRowsByIndex[labels.Count]=f;Add(TweakTitle(name),()=>TweakCycle(f,1));}
  }
 }
 static void PaintTweakSliders(){if(tweakTrack[0]==null)return;for(int i=0;i<9;i++){
   TweakField? f=null;bool row=tab==2&&tweakRowsByIndex.TryGetValue(scroll+i,out f);tweakTrack[i].gameObject.SetActive(false);tweakFill[i].gameObject.SetActive(false);tweakThumb[i].gameObject.SetActive(false);tweakValue[i].gameObject.SetActive(row);if(!row)continue;
   if(!TweakRead(f!,out var b,out var v)||b==null||v==null){tweakValue[i].text="UNAVAILABLE";continue;}
   tweakValue[i].color=TweakEditable?white:muted;
   if(v is float x){var r=TweakRange(f!,(float)b.Baseline);float t=Mathf.Clamp01((x-r.lo)/(r.hi-r.lo));tweakTrack[i].gameObject.SetActive(true);tweakFill[i].gameObject.SetActive(true);tweakThumb[i].gameObject.SetActive(true);Position(tweakFill[i].rectTransform,TweakX,19,Math.Max(1,t*TweakWidth),8);Position(tweakThumb[i].rectTransform,TweakX+t*TweakWidth-7,12,14,22);tweakValue[i].text=x.ToString("0.######",CultureInfo.InvariantCulture);}
   else tweakValue[i].text="<  "+(v is bool on?(on?"ON":"OFF"):v.ToString())+"  >";
  }}
 static bool TweakClick(float x,float y){if(tab!=2||y<156||y>=156+9*51||x<22+TweakX-10||x>=950)return false;int r=(int)((y-156)/51);if(!tweakRowsByIndex.TryGetValue(scroll+r,out var f))return false;
  if(!TweakEditable){message="Disconnect from multiplayer first.";PaintRows();return true;}if(!TweakRead(f,out var b,out var v)||b==null||v==null)return true;
  if(v is float){if(x<=22+TweakX+TweakWidth+10){tweakDrag=f;TweakDragAt(x);}}else{TweakCycle(f,x<22+830?-1:1);PaintRows();}return true;
 }
 static void TweakDragAt(float x){if(tweakDrag==null||!TweakRead(tweakDrag,out var b,out var v)||b==null||v is not float current)return;var r=TweakRange(tweakDrag,(float)b.Baseline);float next=Mathf.Lerp(r.lo,r.hi,Mathf.Clamp01((x-22-TweakX)/TweakWidth));next=Math.Clamp(next,r.lo,r.hi);if(Math.Abs(next-current)<(r.hi-r.lo)/500)return;if(TweakWrite(tweakDrag,next)){tweakPreset=-1;message=TweakTitle(tweakDrag.Name)+": "+next.ToString("0.######",CultureInfo.InvariantCulture);PaintRows();}}
 static bool TweakDragTick(IntPtr wnd){if(tweakDrag==null)return false;if(!open||tab!=2||!TweakEditable||(GetAsyncKeyState(1)&0x8000)==0){tweakDrag=null;return false;}if(MenuPoint(wnd,out float x,out _))TweakDragAt(x);return true;}
}
