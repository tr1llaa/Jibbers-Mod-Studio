using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
public sealed partial class MenuPlugin {
 // Run the native navigation action during menu initialization, before its first rendered frame.
 static bool directDone;
 static HashSet<int> directHandled=new();
 static void DirectStartInstall(Harmony h){
   if(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_DIRECT_START")!="1")return;
   try{
     h.Patch(AccessTools.Method(typeof(StartupMenu),"Start"),postfix:new HarmonyMethod(typeof(MenuPlugin),nameof(DirectStartWelcome)));
     h.Patch(AccessTools.Method(typeof(MainMenu),"Start"),postfix:new HarmonyMethod(typeof(MenuPlugin),nameof(DirectStartMain)));
     L.LogInfo("DIRECT_START_NATIVE_ARMED");
   }catch(Exception ex){directDone=true;L.LogWarning("DIRECT_START_UNAVAILABLE "+ex.GetType().Name);}
 }
 static void DirectStartWelcome()=>DirectStartNative(0,"Essentials/MainCanvas/IntroMenu/Content/Disclaimer/OkButton","StartupMenu");
 static void DirectStartMain()=>DirectStartNative(2,"UI/MainMenu/Content/VList/PlayButton","MainMenu");
 static void DirectStartNative(int scene,string path,string owner){
   if(directDone||SceneManager.GetActiveScene().buildIndex!=scene||!directHandled.Add(scene))return;
   if(scene==2)directDone=true; // Never auto-start again after a return to the main menu.
   try{
     var go=GameObject.Find(path);var button=go==null?null:go.GetComponent<global::Button>();
     if(button==null)throw new InvalidOperationException("Native navigation button not found");
     var matches=new List<Il2CppSystem.Action<global::Button>>();
     foreach(var candidate in new[]{button.ozj,button.ozk,button.ozl}){
       if(candidate==null)continue;
       var calls=candidate.GetInvocationList();
       if(calls==null||calls.Length!=1)continue;
       var method=calls[0].Method;var declaring=method?.DeclaringType;
       string name=declaring?.Name??"";string parent=declaring?.DeclaringType?.Name??"";
       L.LogInfo($"DIRECT_START_ACTION {scene} {name}/{parent} {method?.Name}");
       if(name==owner||parent==owner)matches.Add(candidate);
     }
     if(matches.Count!=1)throw new InvalidOperationException("Native navigation action not uniquely identified");
     L.LogInfo("DIRECT_START_NATIVE_TRANSITION "+scene);
     matches[0].Invoke(button); // No pointer event, no polling, no artificial wait, no scene forcing.
   }catch(Exception ex){L.LogWarning("DIRECT_START_MANUAL_FALLBACK "+scene+" "+ex.GetType().Name+" "+ex.Message);}
 }
}
