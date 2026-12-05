using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static GameObject? studioActionRoot;
 static readonly Image[] studioActionCards=new Image[9];
 static readonly Text[] studioActionTitle=new Text[9],studioActionDetail=new Text[9],studioActionState=new Text[9];
 static Text? studioActionHeading,studioActionSummary;
 static bool StudioActionPage=>tab==5||tab==8||tab==4&&!UiMpDashboard;
 static void StudioActionCreate(){
  studioActionRoot=new GameObject("Action workspace");studioActionRoot.transform.SetParent(panel!.transform,false);var t=studioActionRoot.transform;
  studioActionHeading=UiTitle(t,"Section title","",22,96,950,30,22);
  studioActionSummary=Label(t,"Section description","",22,127,950,27,15,muted);
  for(int i=0;i<9;i++){
   var b=Box(t,"Action card",22+(i%3)*321,164+(i/3)*158,310,146,card);studioActionCards[i]=b;
   studioActionTitle[i]=UiTitle(b.transform,"Action title","",14,10,282,48,18);
   studioActionDetail[i]=Label(b.transform,"Description","",14,60,282,44,14,muted);
   studioActionState[i]=Label(b.transform,"Action state","",14,108,282,27,14,uiSoft);
  }
  studioActionRoot.SetActive(false);
 }
 static (string title,string detail,string state) StudioActionText(string raw,string status){
  string title=raw.Replace("  /  "," · ").Replace(" / "," · ");
  if(raw.StartsWith("OBJECT EDITOR / open"))return ("Open object editor","Free camera, placement tools and object catalogue.","Open editor");
  if(raw.StartsWith("OBJECT EDITOR / undo"))return ("Undo last object",raw.Split('/').Last().Trim(),"Undo");
  if(raw.StartsWith("Experimental live clothing models"))return ("Experimental live clothing","Opt in to geometry switching. Some models require a restart.",status);
  if(raw.StartsWith("Potato Mode"))return ("Potato Mode","Reduce graphics workload without changing physics.",status);
  if(raw.StartsWith("Graphics details"))return ("Graphics preset details","Inspect the performance preset and verification status.","View details");
  if(raw.StartsWith("RELOAD"))return ("Refresh local library","Reload installed content and the active loadout.","Refresh");
  if(raw.StartsWith("DIAGNOSTICS"))return ("Inspect gear bindings","Write active cosmetic binding diagnostics to the log.","Run diagnostic");
  if(raw.StartsWith("PREVIEW")||raw.StartsWith("HIDE"))return ("Rider model diagnostic","Show or hide the local diagnostic rider preview.",raw.StartsWith("HIDE")?"Hide preview":"Show preview");
  if(raw.StartsWith("DEV"))return ("Cloth diagnostic","Inspect independent cloth rendering in solo play.","Toggle preview");
  if(raw.StartsWith("TELEPORT"))return (raw.Split('/').Last().Trim(),"Move to this rider after confirming.", "Teleport");
  if(raw.StartsWith("BACK")||raw.StartsWith("Back"))return ("Back to dashboard","Return to your current session.","Back");
  if(raw.StartsWith("REFRESH"))return ("Refresh sessions","Fetch active mountains from the relay.","Refresh");
  if(raw=="No sessions listed")return ("No active sessions","Refresh to check for available mountains.","");
  if(raw.StartsWith("OTHER RIDERS"))return ("No other riders","Connected riders appear here when they spawn.","");
  if(tab==4&&mpBrowsingSessions)return (title,"Join this mountain using the matching map version.",status);
  return (title,"",status.Length>0?status:"Open");
 }
 static void StudioActionPaint(){
  bool show=StudioActionPage;studioActionRoot!.SetActive(show);
  if(!show)return;UiHideRows(false);scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);
  hybridSection!.gameObject.SetActive(false);
  studioActionHeading!.text=tab==5?"Runtime & maintenance":tab==8?"Build your mountain":mpBrowsingSessions?"Available sessions":"Riders in your session";
  studioActionSummary!.text=tab==5?"Graphics, local library and diagnostics":tab==8?"Place and undo objects in supported solo or shared sessions.":mpBrowsingSessions?"Choose a session. Custom maps may require a restart.":"Select a connected rider to teleport after confirmation.";
  for(int i=0;i<9;i++){
   int k=scroll+i;var b=studioActionCards[i];b.gameObject.SetActive(k<labels.Count);if(k>=labels.Count)continue;
   var a=StudioActionText(labels[k],statuses[k]);studioActionTitle[i].text=a.title;studioActionDetail[i].text=a.detail;studioActionState[i].text=a.state;studioActionState[i].color=a.state=="ON"?green:uiSoft;b.color=a.state.Length==0?uiPanel:k==index?new Color(.24f,.20f,.39f,1):card;
  }
 }
 static bool StudioActionClick(float x,float y){
  if(!StudioActionPage||x<22||x>=978||y<164||y>=638)return false;
  int c=(int)((x-22)/321),r=(int)((y-164)/158),k=scroll+r*3+c;
  if(c<3&&r<3&&(x-22)%321<310&&(y-164)%158<146&&k<labels.Count&&StudioActionText(labels[k],statuses[k]).state.Length>0){index=k;InvokeRow();}
  return true;
 }
}
