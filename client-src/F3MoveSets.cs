using System.Text.Json;
using UnityEngine;
public sealed partial class MenuPlugin {
 sealed class MoveSetInfo {public string name{get;set;}="";public string version{get;set;}="";public int sport{get;set;}=-1;public int pose_count{get;set;}public int grab_count{get;set;}public int custom_count{get;set;}public int external_count{get;set;}}
 sealed class MoveSetRow {public int id{get;set;}public string name{get;set;}="";public List<MoveSetInfo> sets{get;set;}=new();}
 sealed class MoveSetCatalog {public List<MoveSetRow> entries{get;set;}=new();}
 static List<MoveSetRow> f3MoveRows=new();
 static void F3LoadMoves(){try{var p=Path.Combine(Root,"movesets.json");if(!File.Exists(p))return;var fi=new FileInfo(p);if(fi.Length>512*1024)return;f3MoveRows=(JsonSerializer.Deserialize<MoveSetCatalog>(File.ReadAllText(p))?.entries??new()).Where(x=>x.id>0&&x.name!=null&&x.sets!=null).Take(100).ToList();}catch(Exception e){L.LogWarning("MOVESET_CATALOG "+e.GetType().Name);}}
 static void F3MoveHeader(){foreach(var key in new[]{"Previous preset","Next preset","New preset","Reset"}){var t=f3Panel!.transform.Find(key);if(t!=null)t.gameObject.SetActive(!f3Moves);}}
 static void F3PaintMoves(){for(int i=0;i<f3Categories.Length;i++)f3Categories[i].color=card;f3MovesButton!.color=accent;f3PresetLabel!.text="MOVESETS";f3Header!.text="COMMUNITY MOVESETS / DOWNLOAD & APPLY";int count=f3MoveRows.Count+2;f3Offset=Math.Clamp(f3Offset,0,Math.Max(0,count-12));f3Page!.text=$"{f3Offset+1}–{Math.Min(f3Offset+12,count)} of {count}";
  for(int i=0;i<12;i++){int n=f3Offset+i;f3Rows[i].gameObject.SetActive(n<count);f3Defaults[i].gameObject.SetActive(false);f3Resets[i].gameObject.SetActive(false);f3Tracks[i].gameObject.SetActive(false);f3Fills[i].gameObject.SetActive(false);f3Thumbs[i].gameObject.SetActive(false);if(n>=count)continue;f3Rows[i].color=card;
   if(n==0){f3Names[i].text="Refresh community MoveSets";f3Values[i].text="BROWSE";f3Values[i].color=uiSoft;continue;}
   if(n==1){f3Names[i].text="Restore default MoveSet";f3Values[i].text="RESET";f3Values[i].color=uiSoft;continue;}var item=f3MoveRows[n-2];f3Names[i].text=item.name+(item.sets.Count>0&&item.sets[0].sport>=0?(item.sets[0].sport==0?"  /  SKI":"  /  BOARD"):"");f3Values[i].text=item.sets.Count>0?(TweakEditable?(moveConfirmMid==item.id?"CONFIRM":"APPLY"):"SOLO ONLY"):"DOWNLOAD";f3Values[i].color=item.sets.Count>0?green:uiSoft;
  }
  f3Footer!.text=f3Notice+"\nActive: "+(moveActive==""?"DEFAULT":moveActive)+" | Experimental solo-only application.";
 }
 static void F3MoveClick(float x,float y){if(y>=656&&y<684){if(x>=260&&x<380)f3Offset-=12;else if(x>=858&&x<978)f3Offset+=12;F3Paint();return;}if(x<F3ListX||x>=978||y<F3ListY||y>=F3ListY+12*F3RowStep)return;
  int n=f3Offset+(int)((y-F3ListY)/F3RowStep);if(n==0){MoveCancelConfirm();F3Action(()=>StartStoreJob("moveset-browse",0));return;}if(n==1){F3Action(()=>{message=MoveSetRestore()?"Original moveset restored.":"Restore failed; restart game.";});return;}if(n-2>=f3MoveRows.Count||n<2)return;var item=f3MoveRows[n-2];if(moveConfirmMid!=item.id)MoveCancelConfirm();if(item.sets.Count==0){F3Action(()=>StartStoreJob("moveset-download",item.id));return;}if(!TweakEditable){f3Notice="Leave multiplayer first.";F3Paint();return;}if(storeProcess!=null&&!storeProcess.HasExited){f3Notice="Wait for current download.";F3Paint();return;}F3Action(()=>{var path=Path.Combine(Root,$"moveset-ready-{item.id}.json");if(File.Exists(path))File.Delete(path);StartStoreJob("moveset-prepare",item.id);if(storeProcess!=null&&!storeProcess.HasExited)movePending=item.id;});
 }
}
