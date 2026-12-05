using System.Diagnostics;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using UnityEngine;

public sealed partial class MenuPlugin {
 // Fixed memory, no file or network access during sampling. Capture only riding frames.
 static readonly float[] perfFrames=new float[4096],perfMod=new float[4096],perfMp=new float[4096],perfCloth=new float[4096];
 static int perfNext,perfCount,perfLastFrame=-1,perfPeerCount=-1,perfScene=-1;
 static float perfLastSample=-100;
 static bool perfPotato,perfConnected,perfNative;
 static string perfMap="";
 static Task<string>? perfTask;
 static void PerfSample(long start,long clothStart,long clothEnd,long mpStart,long end,bool focused){
  try{
   int frame=Time.frameCount;
   if(frame==perfLastFrame)return;perfLastFrame=frame;
   if(lastScene!=3||open||f3Open||placerArmed||!focused)return;
   bool connected;int peers;
   lock(mpLock){connected=mpConnectedHash!=null;peers=mpPeers.Length;}
   int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   float now=Time.realtimeSinceStartup,dt=Time.unscaledDeltaTime*1000f;
   bool native=WardrobeNativeEnabled();
   if(scene!=perfScene||connected!=perfConnected||peers!=perfPeerCount||potatoEnabled!=perfPotato||native!=perfNative||currentMap!=perfMap||now-perfLastSample>10){
    perfNext=perfCount=0;perfScene=scene;perfConnected=connected;perfPeerCount=peers;perfPotato=potatoEnabled;perfNative=native;perfMap=currentMap;
   }
   perfLastSample=now;
   if(!float.IsFinite(dt)||dt<=0||dt>10000)return;
   float ms=1000f/Stopwatch.Frequency;
   perfFrames[perfNext]=dt;perfMod[perfNext]=(end-start)*ms;perfMp[perfNext]=(end-mpStart)*ms;perfCloth[perfNext]=(clothEnd-clothStart)*ms;
   perfNext=(perfNext+1)%perfFrames.Length;perfCount=Math.Min(perfCount+1,perfFrames.Length);
  }catch(Exception){/* Diagnostics must never disable gameplay. */}
 }
 static void PerfRows(){
  Add("Send FPS & hardware report to Discord",PerfSubmit);
  Add("Report contents / privacy",()=>{message="Sends recent FPS/frame times, hardware, map ID, player count, graphics and plugin timing only. No logs, keys, names or files.";});
 }
 static string PerfText(string? s,int max=100){
  if(string.IsNullOrEmpty(s))return "Unknown";
  return new string(s.Where(c=>((c>='A'&&c<='Z')||(c>='a'&&c<='z')||(c>='0'&&c<='9'))||" ()+.,_-/[]".Contains(c)).Take(max).ToArray()).Trim() is string v&&v.Length>0?v:"Unknown";
 }
 static double PerfRound(double v)=>Math.Round(v,2);
 static void PerfSubmit(){
  if(perfTask!=null&&!perfTask.IsCompleted){message="Performance report already sending.";return;}
  if(perfCount<10||lastScene!=3||currentMap!=perfMap||UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle!=perfScene||Time.realtimeSinceStartup-perfLastSample>120){message="Ride with menus closed for at least 15 seconds, then try again.";return;}
  var frames=new List<float>();double sum=0,mod=0,mp=0,cloth=0;
  for(int i=0;i<perfCount&&sum<20000;i++){
   int n=(perfNext-1-i+perfFrames.Length)%perfFrames.Length;
   sum+=perfFrames[n];frames.Add(perfFrames[n]);mod+=perfMod[n];mp+=perfMp[n];cloth+=perfCloth[n];
  }
  if(sum<2000){message="Not enough riding samples. Ride for 15 seconds and retry.";return;}
  frames.Sort();int nframes=frames.Count;
  int worst=Math.Max(1,(int)Math.Ceiling(nframes*.01));
  string version="unknown",map="stock";
  try{using var v=JsonDocument.Parse(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_APP")!,"version.json")));version=v.RootElement.GetProperty("version").GetString()??"unknown";}catch{}
  try{using var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")!,"profile","loadout.json")));map=d.RootElement.GetProperty("map").GetProperty("id").GetString()??"stock";}catch{}
  if(!System.Text.RegularExpressions.Regex.IsMatch(map,@"^(stock|[1-9][0-9]{0,15})$"))map="unknown";
  long working;using(var proc=Process.GetCurrentProcess())working=proc.WorkingSet64/(1024*1024);
  var report=new{client=PerfText(version,32),map_id=map,cpu=PerfText(SystemInfo.processorType),gpu=PerfText(SystemInfo.graphicsDeviceName),ram_mb=SystemInfo.systemMemorySize,vram_mb=SystemInfo.graphicsMemorySize,width=Screen.width,height=Screen.height,working_mb=working,frames=nframes,seconds=PerfRound(sum/1000),fps=PerfRound(nframes*1000/sum),low1_fps=PerfRound(1000/frames.Skip(nframes-worst).Average()),p99_ms=PerfRound(frames[Math.Max(0,(int)Math.Ceiling(nframes*.99)-1)]),plugin_ms=PerfRound(mod/nframes),mp_ms=PerfRound(mp/nframes),wardrobe_ms=PerfRound(cloth/nframes),multiplayer=perfConnected,peers=perfPeerCount,potato=perfPotato,experimental_clothing=perfNative};
  message="Sending performance summary to Discord support...";
  perfTask=Task.Run(()=>PerfTransmit(report));
 }
 static async Task<string> PerfTransmit(object report){
  try{
   using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=deadline.Token;
   using var tcp=new TcpClient();await tcp.ConnectAsync(MpHost,47649,ct);
   using var ssl=new SslStream(tcp.GetStream(),false,(_,cert,_,errors)=>MpVerify(cert,errors,MpPin));
   await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=MpHost,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13},ct);
   await MpSend(ssl,new{type="performance-report",version=1,report},ct);
   using var response=await new MpReader(ssl).Read(ct);
   var type=response.RootElement.GetProperty("type").GetString();
   return type=="performance-report-ok"?"Performance report sent to Discord support.":type=="performance-report-rate"?"Report rate limited. Try again in a minute.":"Report not sent. Support reporting is unavailable.";
  }catch(Exception){return "Report not sent. Check your connection or contact support.";}
 }
 static void PerfPoll(){
  if(perfTask==null||!perfTask.IsCompleted)return;
  message=perfTask.Status==TaskStatus.RanToCompletion?perfTask.Result:"Report not sent.";
  perfTask=null;if(open&&tab==5)Refresh();
 }
}
