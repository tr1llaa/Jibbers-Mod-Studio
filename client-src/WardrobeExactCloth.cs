using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 sealed class WardrobeClothSurface {
   public Mesh mesh=null!;public Il2CppStructArray<Vector3> vertices=null!;
   public int offset,count,layer;
 }
 static List<WardrobeClothSurface> wardrobeSurfaces=new();
 static ClothManager? wardrobeClothManager;
 static Il2CppStructArray<ClothParticle>? wardrobeParticles;
 static int wardrobeSamples;
 static double wardrobeReadMs;
 static void WardrobeBuildCloth(GameObject candidate,Transform hips){
   var m=LocalCloth()??throw new InvalidOperationException("Cloth not ready");
   var b=m.llg;if(b==null||b.stride!=48||b.count<10||b.count>24000||m.ljx==null||m.lka==null||m.ljx.Count!=m.lka.Count)throw new InvalidOperationException("Cloth layout unavailable");
   var shader=Shader.Find("Universal Render Pipeline/Lit")??throw new InvalidOperationException("Preview shader unavailable");
   var surfaces=new List<WardrobeClothSurface>();int offset=0;
   var meshes=mpOwnedMeshes[candidate.GetInstanceID()];var materials=mpOwnedMaterials[candidate.GetInstanceID()];
   for(int i=0;i<m.ljx.Count;i++){
     var item=m.ljx[i];var native=m.lka[i];int n=item.lpd.Length;
     if(n<10||n>12000||offset+n>b.count||item.lpk.Length!=n||item.lpm.Length%3!=0||item.lpm.Length>72000)throw new InvalidOperationException("Invalid preview cloth topology");
     var mesh=new Mesh();meshes.Add(mesh);mesh.name="Live local cloth "+item.lpb.lpy;mesh.MarkDynamic();
     var verts=new Il2CppStructArray<Vector3>(n);var uv=new Il2CppStructArray<Vector2>(n);var indices=new Il2CppStructArray<int>(item.lpm.Length);
     for(int j=0;j<n;j++)uv[j]=item.lpk[j];
     for(int j=0;j<indices.Length;j++){int v=item.lpm[j];if(v<0||v>=n)throw new InvalidOperationException("Invalid preview cloth index");indices[j]=v;}
     mesh.vertices=verts;mesh.uv=uv;mesh.triangles=indices;
     var mat=new Material(shader);materials.Add(mat);mat.name="Wardrobe cloth matte";
     foreach(var prop in new[]{"_BaseMap","_MainTex","_NormalMap","_BumpMap"})if(native.HasProperty(prop)&&mat.HasProperty(prop))mat.SetTexture(prop,native.GetTexture(prop));
     if(native.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",native.GetColor("_BaseColor"));
     // Native cloth values are not PBR metalness; choose restrained fabric lighting.
     mat.SetFloat("_Metallic",0);mat.SetFloat("_Smoothness",.12f);mat.SetFloat("_Cull",0);
     if(mat.GetTexture("_BumpMap")!=null){mat.EnableKeyword("_NORMALMAP");mat.SetFloat("_BumpScale",.5f);}
     var child=new GameObject("Exact local garment "+item.lpb.lpy);child.transform.SetParent(candidate.transform,false);
     child.AddComponent<MeshFilter>().sharedMesh=mesh;var r=child.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
     r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
     surfaces.Add(new WardrobeClothSurface{mesh=mesh,vertices=verts,offset=offset,count=n,layer=item.lpb.lpy});offset+=n;
   }
   if(offset!=b.count)throw new InvalidOperationException("Preview buffer count mismatch");
   var particles=new Il2CppStructArray<ClothParticle>(b.count);
   WardrobeReadCloth(hips,m,particles,surfaces);
   wardrobeSurfaces=surfaces;wardrobeParticles=particles;wardrobeClothManager=m;
   L.LogInfo($"WARDROBE_EXACT_CLOTH_READY pieces={surfaces.Count} vertices={offset}");
 }
 static void WardrobeReadCloth(Transform hips,ClothManager m,Il2CppStructArray<ClothParticle> particles,List<WardrobeClothSurface> surfaces){
   var timer=System.Diagnostics.Stopwatch.StartNew();var b=m.llg;
   if(b==null||b.count!=particles.Length||b.stride!=48)throw new InvalidOperationException("Preview cloth changed");
   b.GetData(new Il2CppSystem.Array(particles.Pointer));
   Vector3 average=Vector3.zero;for(int i=0;i<particles.Length;i++)average+=particles[i].pos;average/=particles.Length;
   if((average-hips.position).sqrMagnitude>16)throw new InvalidOperationException("Preview world-space cloth not ready");
   var inv=Quaternion.Inverse(hips.rotation);
   foreach(var s in surfaces){
     for(int i=0;i<s.count;i++){var v=inv*(particles[s.offset+i].pos-hips.position);if(!MpFinite(v,3))throw new InvalidOperationException("Invalid local cloth vertex");s.vertices[i]=v;}
     s.mesh.vertices=s.vertices;s.mesh.RecalculateNormals();s.mesh.RecalculateBounds();
   }
   wardrobeSamples++;wardrobeReadMs+=timer.Elapsed.TotalMilliseconds;
   if(wardrobeSamples%120==0)L.LogInfo($"WARDROBE_CLOTH_READ avgMs={wardrobeReadMs/wardrobeSamples:F2} samples={wardrobeSamples}");
 }
 static void WardrobeUpdateCloth(Transform hips){
   if(wardrobeParticles==null||wardrobeClothManager==null)return;
   WardrobeReadCloth(hips,wardrobeClothManager,wardrobeParticles,wardrobeSurfaces);
 }
 static void WardrobeClearCloth(){wardrobeSurfaces.Clear();wardrobeParticles=null;wardrobeClothManager=null;}
}
