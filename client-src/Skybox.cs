using UnityEngine;
using UnityEngine.SceneManagement;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 static readonly string[] skyNames={"Map default","Purple Galaxy","Blue Nebula","Milky Way","Crimson Cosmos","Deep Space","Aurora Night","Real Star Map (NASA)"};
 static int skyChoice=0;
 static bool skyReady,skyFailed,skyPage;
 static float skyRotation=0,skyBrightness=1;
 static GameObject? skyDome;
 static Mesh? skyMesh;
 static Material? skyMat;
 static Texture2D? skyTex;
 static int skyScene=-1;
 static string skyCustom="";
 static string SkyConfigPath=>Path.Combine(Root,"skybox.json");
 static string SkyCustomFolder=>Path.Combine(Root,"skyboxes");
 sealed class SkyPrefs {public int Choice{get;set;} public float Rotation{get;set;} public float Brightness{get;set;}=1; public string Custom{get;set;}="";}
 static void SkyRead(){
  if(skyReady)return;skyReady=true;
  try{
   Directory.CreateDirectory(SkyCustomFolder);
   if(!File.Exists(SkyConfigPath))return;
   var p=System.Text.Json.JsonSerializer.Deserialize<SkyPrefs>(File.ReadAllText(SkyConfigPath));
   if(p==null)return;
   skyChoice=p.Choice==7&&!string.IsNullOrEmpty(p.Custom)?skyNames.Length:Math.Clamp(p.Choice,0,skyNames.Length);
   skyRotation=float.IsFinite(p.Rotation)?Mathf.Repeat(p.Rotation,360):0;
   skyBrightness=float.IsFinite(p.Brightness)?Math.Clamp(p.Brightness,.25f,1.5f):1;
   skyCustom=Path.GetFileName(p.Custom??"");
  }catch(Exception e){L.LogWarning("SKY_PREFS_READ "+e.Message);}
 }
 static void SkySave(){
  try{Directory.CreateDirectory(Root);string tmp=SkyConfigPath+".tmp";
   File.WriteAllText(tmp,System.Text.Json.JsonSerializer.Serialize(new SkyPrefs{Choice=skyChoice,Rotation=skyRotation,Brightness=skyBrightness,Custom=skyCustom}));
   File.Move(tmp,SkyConfigPath,true);
  }catch(Exception e){L.LogWarning("SKY_PREFS_WRITE "+e.Message);}
 }
 static void SkyClear(){
  if(skyDome!=null){skyDome.SetActive(false);Object.Destroy(skyDome);}
  if(skyMesh!=null)Object.Destroy(skyMesh);
  if(skyMat!=null)Object.Destroy(skyMat);
  if(skyTex!=null)Object.Destroy(skyTex);
  skyDome=null;skyMesh=null;skyMat=null;skyTex=null;skyScene=-1;
 }
 static byte[] SkyBytes(){
  if(skyChoice==skyNames.Length){
   if(string.IsNullOrEmpty(skyCustom)||skyCustom!=Path.GetFileName(skyCustom))throw new InvalidDataException("Invalid custom sky filename");
   var path=Path.Combine(SkyCustomFolder,skyCustom);
   var info=new FileInfo(path);
   if(!info.Exists||info.Length<24||info.Length>12*1024*1024)throw new InvalidDataException("Custom sky PNG missing or exceeds 12 MB");
   var data=File.ReadAllBytes(path);
   if(!data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||!data.AsSpan(12,4).SequenceEqual(new byte[]{73,72,68,82}))throw new InvalidDataException("Custom sky must be PNG");
   int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16,4)),h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20,4));
   if(w<256||w>4096||h<128||w!=h*2)throw new InvalidDataException("Use a 2:1 panorama PNG, 256–4096 pixels wide");
   return data;
  }
  using var s=typeof(MenuPlugin).Assembly.GetManifestResourceStream($"JibbersSky.{skyChoice}.jpg")??throw new InvalidDataException("Preset missing");
  using var m=new MemoryStream();s.CopyTo(m);return m.ToArray();
 }
 static Mesh SkySphere(){
  const int nx=96,ny=48;
  var v=new Il2CppStructArray<Vector3>((nx+1)*(ny+1));var uv=new Il2CppStructArray<Vector2>(v.Length);
  var t=new Il2CppStructArray<int>(nx*ny*6);int k=0;
  for(int y=0;y<=ny;y++){float a=Mathf.PI*y/ny;float r=Mathf.Sin(a);
   for(int x=0;x<=nx;x++){float b=2*Mathf.PI*x/nx;int i=y*(nx+1)+x;
    v[i]=new Vector3(r*Mathf.Cos(b),Mathf.Cos(a),r*Mathf.Sin(b));uv[i]=new Vector2((float)x/nx,1f-(float)y/ny);
    if(y<ny&&x<nx){int j=i+nx+1;t[k++]=i;t[k++]=j;t[k++]=i+1;t[k++]=i+1;t[k++]=j;t[k++]=j+1;}
   }
  }
  var mesh=new Mesh();mesh.name="JMS Panorama";mesh.vertices=v;mesh.uv=uv;mesh.triangles=t;mesh.RecalculateBounds();return mesh;
 }
 static void SkyCreate(Camera cam,int scene){
  var shader=Shader.Find("Universal Render Pipeline/Unlit");
  if(shader==null||!shader.isSupported)throw new InvalidOperationException("Unlit shader unavailable");
  skyTex=new Texture2D(2,2,TextureFormat.RGB24,true);
  if(!ImageConversion.LoadImage(skyTex,new Il2CppStructArray<byte>(SkyBytes()),true))throw new InvalidDataException("Sky image decode failed");
  if(skyTex.width>4096||skyTex.width!=2*skyTex.height)throw new InvalidDataException("Invalid panorama dimensions");
  skyTex.wrapModeU=TextureWrapMode.Repeat;skyTex.wrapModeV=TextureWrapMode.Clamp;skyTex.filterMode=FilterMode.Bilinear;
  skyMat=new Material(shader);skyMat.name="JMS Custom Sky";skyMat.SetTexture("_BaseMap",skyTex);
  skyMat.SetFloat("_Cull",0);skyMat.SetFloat("_ZWrite",1);skyMat.renderQueue=2499;
  skyDome=new GameObject("JMS Visual Sky");skyDome.SetActive(false);
  skyMesh=SkySphere();skyDome.AddComponent<MeshFilter>().sharedMesh=skyMesh;
  var renderer=skyDome.AddComponent<MeshRenderer>();renderer.sharedMaterial=skyMat;
  renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
  renderer.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;renderer.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
  skyScene=scene;SkyPosition(cam);skyDome.SetActive(true);
  L.LogInfo($"SKY_APPLIED choice={skyChoice} camera={cam.name} far={cam.farClipPlane} size={skyTex.width}x{skyTex.height} shader={shader.name}");
 }
 static void SkyPosition(Camera cam){
  if(skyDome==null||skyMat==null)return;
  if(!float.IsFinite(cam.farClipPlane)||cam.farClipPlane<=cam.nearClipPlane*2){skyDome.SetActive(false);return;}
  int layer=0;while(layer<32&&(cam.cullingMask&(1<<layer))==0)layer++;
  if(layer==32){skyDome.SetActive(false);return;}
  skyDome.layer=layer;
  var tr=skyDome.transform;tr.position=cam.transform.position;tr.rotation=Quaternion.Euler(0,skyRotation,0);tr.localScale=Vector3.one*(cam.farClipPlane*.97f);
  skyMat.SetColor("_BaseColor",new Color(skyBrightness,skyBrightness,skyBrightness,1));
  if(!skyDome.activeSelf)skyDome.SetActive(true);
 }
 static void SkyTick(){
  SkyRead();
  if(skyChoice==0||skyFailed){if(skyDome!=null)SkyClear();return;}
  try{
   int scene=SceneManager.GetActiveScene().buildIndex;
   if(scene!=3){if(skyDome!=null)SkyClear();return;}
   var cam=MpCamera();if(cam==null||!cam.isActiveAndEnabled){if(skyDome!=null)skyDome.SetActive(false);return;}
   if(skyDome==null||skyScene!=scene){SkyClear();SkyCreate(cam,scene);}else SkyPosition(cam);
  }catch(Exception e){SkyClear();skyFailed=true;message="Sky unavailable; original map restored.";L.LogWarning("SKY_FAILED "+e);}
 }
 static void SkySelect(int choice,string custom=""){
  SkyClear();skyFailed=false;skyChoice=choice;skyCustom=custom;SkySave();SkyTick();
  if(!skyFailed)message=choice==0?"Original map sky restored.":"Sky selected: "+(choice==skyNames.Length?custom:skyNames[choice]);
  L.LogInfo("SKY_SELECT "+choice);
 }
 static void SkyRows(){
  Add("BACK / physics",()=>{skyPage=false;index=scroll=0;});
  SkyRead();
  Add("SKYBOX / "+(skyFailed?"UNAVAILABLE":skyChoice==skyNames.Length?skyCustom:skyNames[skyChoice]),()=>SkySelect(0));
  for(int i=0;i<skyNames.Length;i++){int n=i;Add((skyChoice==n?"ACTIVE / ":"SKY / ")+skyNames[n],()=>SkySelect(n));}
  Add($"SKY ROTATION / {skyRotation:0}° [-]",()=>{skyRotation=Mathf.Repeat(skyRotation-30,360);SkySave();});
  Add($"SKY ROTATION / {skyRotation:0}° [+]",()=>{skyRotation=Mathf.Repeat(skyRotation+30,360);SkySave();});
  Add($"SKY BRIGHTNESS / {skyBrightness:0.00}x [-]",()=>{skyBrightness=Math.Max(.25f,skyBrightness-.1f);SkySave();});
  Add($"SKY BRIGHTNESS / {skyBrightness:0.00}x [+]",()=>{skyBrightness=Math.Min(1.5f,skyBrightness+.1f);SkySave();});
  Add("SKY CREDIT / NASA star map",()=>{message="NASA/Goddard Space Flight Center Scientific Visualization Studio (Deep Star Maps, 2012).";});
  Add("CUSTOM SKY / refresh PNG panoramas",()=>{message="Place 2:1 PNGs (up to 4096px) in work/ingame-menu/skyboxes.";});
  try{foreach(var path in Directory.EnumerateFiles(SkyCustomFolder,"*.png").OrderBy(x=>x).Take(40)){string n=Path.GetFileName(path);Add((skyChoice==skyNames.Length&&skyCustom==n?"ACTIVE / ":"CUSTOM / ")+n,()=>SkySelect(skyNames.Length,n));}}catch(Exception e){L.LogWarning("SKY_LIST "+e.Message);}
 }
}
